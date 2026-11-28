using System.ComponentModel.DataAnnotations;
using Bookia.Api.Extensions;
using Bookia.Application.Common.Models;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Api.Controllers;

[ApiController]
[Authorize(Policy = SecurityExtensions.AdminPolicyName)]
[Route("api/v1/admin/returns")]
[Produces("application/json")]
[Tags("Admin returns")]
public sealed class AdminReturnsController : AdminAuditControllerBase
{
    private readonly BookiaDbContext _dbContext;

    public AdminReturnsController(BookiaDbContext dbContext) : base(dbContext) =>
        _dbContext = dbContext;

    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<AdminReturnListItem>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminReturnListItem>>>> Get(
        [FromQuery] string? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            throw new DomainValidationException("page", "Page must be positive and page size must be between 1 and 100.", "Validation.InvalidPagination");
        }

        var returns = _dbContext.Returns.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<ReturnStatus>(status, true, out var returnStatus) || !Enum.IsDefined(returnStatus))
            {
                throw new DomainValidationException("status", "The return status is invalid.", "Returns.StatusInvalid");
            }

            returns = returns.Where(item => item.Status == returnStatus);
        }

        int total = await returns.CountAsync(cancellationToken);
        var items = await returns.OrderByDescending(item => item.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(item => new AdminReturnListItem(
                item.Id, item.OrderId, item.UserId, item.Status.ToString(), item.Reason, item.CreatedAtUtc))
            .ToListAsync(cancellationToken);
        return Ok(ApiResponse<PagedResult<AdminReturnListItem>>.Ok(
            PagedResult<AdminReturnListItem>.Create(items, page, pageSize, total),
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPut("{returnId:guid}/decision")]
    [ProducesResponseType(typeof(ApiResponse<AdminReturnDecisionResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<AdminReturnDecisionResponse>>> Decide(
        Guid returnId,
        AdminReturnDecisionRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ReturnStatus>(request.Decision, true, out var decision) ||
            decision is not (ReturnStatus.Approved or ReturnStatus.Rejected) ||
            request.Reason?.Length > 1000)
        {
            throw new DomainValidationException(
                "decision",
                "The decision must be Approved or Rejected and the reason cannot exceed 1000 characters.",
                "Returns.DecisionInvalid");
        }

        var returnRequest = await _dbContext.Returns.SingleOrDefaultAsync(
            item => item.Id == returnId,
            cancellationToken) ?? throw new NotFoundException("Return", returnId);
        if (returnRequest.Status != ReturnStatus.Requested)
        {
            throw new ConflictException("Returns.AlreadyDecided", "Only requested returns can be decided.");
        }

        var before = new { Status = returnRequest.Status.ToString() };
        Guid actorId = GetActorUserId();
        returnRequest.Status = decision;
        returnRequest.InspectionOutcome = request.Reason?.Trim();
        if (decision == ReturnStatus.Approved)
        {
            var returnItems = await _dbContext.ReturnItems
                .Where(item => item.ReturnId == returnRequest.Id)
                .Join(
                    _dbContext.OrderItems,
                    returnItem => returnItem.OrderItemId,
                    orderItem => orderItem.Id,
                    (returnItem, orderItem) => new
                    {
                        orderItem.BookVariantId,
                        orderItem.ProductTypeSnapshot,
                        returnItem.Quantity
                    })
                .ToListAsync(cancellationToken);
            var physicalItems = returnItems.Where(item =>
                item.BookVariantId.HasValue &&
                Enum.TryParse<ProductType>(item.ProductTypeSnapshot, true, out var productType) &&
                productType is ProductType.Physical or ProductType.PhysicalAndDigital).ToArray();
            if (physicalItems.Length > 0 &&
                (!request.RestockWarehouseId.HasValue ||
                 !await _dbContext.Warehouses.AnyAsync(
                     warehouse => warehouse.Id == request.RestockWarehouseId.Value && warehouse.IsActive,
                     cancellationToken)))
            {
                throw new DomainValidationException(
                    "restockWarehouseId",
                    "An active warehouse is required when approving a return with physical items.",
                    "Returns.RestockWarehouseRequired");
            }

            Guid restockWarehouseId = request.RestockWarehouseId.GetValueOrDefault();
            foreach (var item in physicalItems)
            {
                var inventory = await _dbContext.Inventories.SingleOrDefaultAsync(
                    row => row.BookVariantId == item.BookVariantId &&
                           row.WarehouseId == restockWarehouseId,
                    cancellationToken);
                if (inventory is null)
                {
                    inventory = new Inventory
                    {
                        BookVariantId = item.BookVariantId.GetValueOrDefault(),
                        WarehouseId = restockWarehouseId,
                        QuantityOnHand = item.Quantity
                    };
                    _dbContext.Inventories.Add(inventory);
                }
                else
                {
                    inventory.QuantityOnHand = checked(inventory.QuantityOnHand + item.Quantity);
                }

                _dbContext.InventoryTransactions.Add(new InventoryTransaction
                {
                    BookVariantId = item.BookVariantId.GetValueOrDefault(),
                    WarehouseId = restockWarehouseId,
                    Type = InventoryTransactionType.Return,
                    QuantityDelta = item.Quantity,
                    ReferenceType = "Return",
                    ReferenceId = returnRequest.Id,
                    Note = "Inventory restocked after return approval.",
                    ActorId = actorId.ToString(),
                    OccurredAtUtc = DateTimeOffset.UtcNow
                });
            }
        }

        _dbContext.Notifications.Add(new Notification
        {
            UserId = returnRequest.UserId,
            Type = NotificationType.OrderUpdate,
            Title = decision == ReturnStatus.Approved ? "Return approved" : "Return rejected",
            Message = $"Your return request for order {returnRequest.OrderId} was {decision.ToString().ToLowerInvariant()}.",
            ReferenceType = "Return",
            ReferenceId = returnRequest.Id
        });
        AddAudit(
            actorId,
            $"Return.{decision}",
            nameof(@Return),
            returnRequest.Id.ToString(),
            before,
            new { Status = decision.ToString(), Reason = request.Reason, request.RestockWarehouseId });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Ok(ApiResponse<AdminReturnDecisionResponse>.Ok(
            new AdminReturnDecisionResponse(returnRequest.Id, returnRequest.OrderId, decision.ToString()),
            "Return decision recorded.",
            HttpContext.TraceIdentifier));
    }
}

public sealed record AdminReturnDecisionRequest(
    [Required, MaxLength(40)] string Decision,
    [MaxLength(1000)] string? Reason,
    Guid? RestockWarehouseId);

public sealed record AdminReturnDecisionResponse(Guid ReturnId, Guid OrderId, string Status);

public sealed record AdminReturnListItem(
    Guid ReturnId,
    Guid OrderId,
    Guid UserId,
    string Status,
    string Reason,
    DateTimeOffset CreatedAtUtc);

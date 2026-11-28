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
[Route("api/v1/admin/inventory")]
[Produces("application/json")]
[Tags("Admin inventory")]
public sealed class AdminInventoryController : AdminAuditControllerBase
{
    private readonly BookiaDbContext _dbContext;

    public AdminInventoryController(BookiaDbContext dbContext) : base(dbContext) =>
        _dbContext = dbContext;

    [HttpPost("adjust")]
    [ProducesResponseType(typeof(ApiResponse<AdminInventoryAdjustmentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<AdminInventoryAdjustmentResponse>>> Adjust(
        AdminInventoryAdjustmentRequest request,
        CancellationToken cancellationToken)
    {
        if (request.InventoryId == Guid.Empty ||
            request.QuantityDelta == 0 ||
            string.IsNullOrWhiteSpace(request.Reason) ||
            request.Reason.Length > 1000)
        {
            throw new DomainValidationException(
                "request",
                "An inventory item, non-zero quantity delta, and reason of at most 1000 characters are required.",
                "Inventory.AdjustmentInvalid");
        }

        byte[] expectedVersion;
        try
        {
            expectedVersion = Convert.FromBase64String(request.RowVersion);
        }
        catch (FormatException)
        {
            throw new DomainValidationException(
                "rowVersion",
                "A valid base64 row version is required.",
                "Inventory.RowVersionInvalid");
        }

        var inventory = await _dbContext.Inventories.SingleOrDefaultAsync(
            item => item.Id == request.InventoryId,
            cancellationToken) ?? throw new NotFoundException("Inventory", request.InventoryId);

        if (!inventory.RowVersion.AsSpan().SequenceEqual(expectedVersion))
        {
            throw new ConflictException(
                "Inventory.ConcurrencyConflict",
                "Inventory has changed. Reload the current quantity and try again.");
        }

        if ((request.QuantityDelta > 0 && inventory.QuantityOnHand > int.MaxValue - request.QuantityDelta) ||
            (request.QuantityDelta < 0 && inventory.QuantityOnHand < int.MinValue - request.QuantityDelta))
        {
            throw new DomainValidationException("quantityDelta", "The resulting inventory quantity is out of range.", "Inventory.QuantityOutOfRange");
        }

        int newQuantity = inventory.QuantityOnHand + request.QuantityDelta;
        if (newQuantity < inventory.QuantityReserved)
        {
            throw new ConflictException(
                "Inventory.QuantityReserved",
                "Available stock cannot be reduced below the quantity already reserved.");
        }

        Guid actorId = GetActorUserId();
        var before = new
        {
            inventory.QuantityOnHand,
            inventory.QuantityReserved,
            RowVersion = Convert.ToBase64String(inventory.RowVersion)
        };
        inventory.QuantityOnHand = newQuantity;
        _dbContext.InventoryTransactions.Add(new InventoryTransaction
        {
            BookVariantId = inventory.BookVariantId,
            WarehouseId = inventory.WarehouseId,
            Type = InventoryTransactionType.ManualAdjustment,
            QuantityDelta = request.QuantityDelta,
            ReferenceType = "AdminAdjustment",
            ReferenceId = inventory.Id,
            Note = request.Reason.Trim(),
            ActorId = actorId.ToString(),
            OccurredAtUtc = DateTimeOffset.UtcNow
        });
        AddAudit(
            actorId,
            "Inventory.Adjust",
            nameof(Inventory),
            inventory.Id.ToString(),
            before,
            new { inventory.QuantityOnHand, inventory.QuantityReserved, Reason = request.Reason.Trim() });

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException(
                "Inventory.ConcurrencyConflict",
                "Inventory has changed. Reload the current quantity and try again.");
        }

        return Ok(ApiResponse<AdminInventoryAdjustmentResponse>.Ok(
            new AdminInventoryAdjustmentResponse(
                inventory.Id,
                inventory.QuantityOnHand,
                inventory.QuantityReserved,
                Convert.ToBase64String(inventory.RowVersion)),
            "Inventory adjusted.",
            HttpContext.TraceIdentifier));
    }
}

public sealed record AdminInventoryAdjustmentRequest(
    Guid InventoryId,
    int QuantityDelta,
    [Required, MaxLength(1000)] string Reason,
    [Required] string RowVersion);

public sealed record AdminInventoryAdjustmentResponse(
    Guid InventoryId,
    int QuantityOnHand,
    int QuantityReserved,
    string RowVersion);

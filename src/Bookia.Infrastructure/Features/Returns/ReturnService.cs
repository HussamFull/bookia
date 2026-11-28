using System.Data;
using Bookia.Application.Abstractions.Time;
using Bookia.Application.Common.Models;
using Bookia.Application.Configuration;
using Bookia.Application.Features.Returns;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bookia.Infrastructure.Features.Returns;

public sealed class ReturnService(
    BookiaDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    IOptions<ReturnsOptions> options) : IReturnService
{
    public async Task<ReturnResponse> CreateAsync(
        Guid userId,
        Guid orderId,
        CreateReturnRequest request,
        CancellationToken cancellationToken)
    {
        ValidateRequest(request);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        return await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);
            var order = await dbContext.Orders.SingleOrDefaultAsync(
                item => item.Id == orderId && item.UserId == userId,
                cancellationToken)
                ?? throw new NotFoundException("Order", orderId);
            if (order.Status is not (OrderStatus.Delivered or OrderStatus.ReturnRequested))
            {
                throw new ConflictException(
                    "Returns.OrderNotDelivered",
                    "Returns can only be requested for delivered orders.");
            }

            var deliveryTime = await dbContext.Shipments.AsNoTracking()
                .Where(item => item.OrderId == orderId && item.Status == ShipmentStatus.Delivered)
                .Select(item => item.DeliveredAtUtc)
                .MaxAsync(cancellationToken);
            DateTimeOffset deliveredAtUtc = deliveryTime ?? order.UpdatedAtUtc ?? order.CreatedAtUtc;
            if (dateTimeProvider.UtcNow > deliveredAtUtc.AddDays(options.Value.ReturnWindowDays))
            {
                throw new ConflictException(
                    "Returns.WindowExpired",
                    "The return period for this order has expired.");
            }

            var requestedItemIds = request.Items.Select(item => item.OrderItemId).ToArray();
            var orderItems = await dbContext.OrderItems
                .Where(item => item.OrderId == orderId && requestedItemIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, cancellationToken);
            if (orderItems.Count != requestedItemIds.Length)
            {
                throw new DomainValidationException(
                    "items",
                    "Every returned item must belong to this order.",
                    "Returns.ItemNotInOrder");
            }

            var activeReturnIds = await dbContext.Returns
                .Where(item => item.OrderId == orderId && item.Status != ReturnStatus.Rejected)
                .Select(item => item.Id)
                .ToListAsync(cancellationToken);
            var previouslyRequested = await dbContext.ReturnItems.AsNoTracking()
                .Where(item => activeReturnIds.Contains(item.ReturnId))
                .GroupBy(item => item.OrderItemId)
                .Select(group => new { OrderItemId = group.Key, Quantity = group.Sum(item => item.Quantity) })
                .ToDictionaryAsync(item => item.OrderItemId, item => item.Quantity, cancellationToken);

            foreach (var requested in request.Items)
            {
                var orderItem = orderItems[requested.OrderItemId];
                int previouslyReturned = previouslyRequested.GetValueOrDefault(requested.OrderItemId);
                if (requested.Quantity > orderItem.Quantity - previouslyReturned)
                {
                    throw new DomainValidationException(
                        "items",
                        "The requested quantity exceeds the quantity still eligible for return.",
                        "Returns.QuantityExceeded");
                }
            }

            var returnRequest = new @Return
            {
                OrderId = orderId,
                UserId = userId,
                Status = ReturnStatus.Requested,
                Reason = request.Reason.Trim()
            };
            dbContext.Returns.Add(returnRequest);
            dbContext.ReturnItems.AddRange(request.Items.Select(item => new ReturnItem
            {
                ReturnId = returnRequest.Id,
                OrderItemId = item.OrderItemId,
                Quantity = item.Quantity
            }));

            OrderStatus oldStatus = order.Status;
            order.Status = OrderStatus.ReturnRequested;
            dbContext.OrderStatusHistories.Add(new OrderStatusHistory
            {
                OrderId = order.Id,
                OldStatus = oldStatus,
                NewStatus = order.Status,
                ChangedBy = userId.ToString(),
                Reason = "Customer return request submitted.",
                ChangedAtUtc = dateTimeProvider.UtcNow
            });
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ToResponse(returnRequest, request.Items);
        });
    }

    public async Task<PagedResult<ReturnResponse>> GetAsync(
        Guid userId,
        ReturnQuery query,
        CancellationToken cancellationToken)
    {
        ValidatePagination(query.Page, query.PageSize);
        var returns = dbContext.Returns.AsNoTracking().Where(item => item.UserId == userId);
        int totalCount = await returns.CountAsync(cancellationToken);
        var rows = await returns
            .OrderByDescending(item => item.CreatedAtUtc)
            .ThenByDescending(item => item.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(item => new
            {
                item.Id,
                item.OrderId,
                item.Status,
                item.Reason,
                item.CreatedAtUtc
            })
            .ToListAsync(cancellationToken);
        var returnIds = rows.Select(item => item.Id).ToArray();
        var items = await dbContext.ReturnItems.AsNoTracking()
            .Where(item => returnIds.Contains(item.ReturnId))
            .Select(item => new { item.ReturnId, item.OrderItemId, item.Quantity })
            .ToListAsync(cancellationToken);
        var responses = rows.Select(item => new ReturnResponse(
            item.Id,
            item.OrderId,
            item.Status.ToString(),
            item.Reason,
            items.Where(returnItem => returnItem.ReturnId == item.Id)
                .Select(returnItem => new ReturnItemResponse(returnItem.OrderItemId, returnItem.Quantity))
                .ToArray(),
            item.CreatedAtUtc)).ToArray();
        return PagedResult<ReturnResponse>.Create(responses, query.Page, query.PageSize, totalCount);
    }

    private static void ValidateRequest(CreateReturnRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Reason) ||
            request.Items.Count == 0 ||
            request.Items.Any(item => item.OrderItemId == Guid.Empty || item.Quantity < 1) ||
            request.Items.Select(item => item.OrderItemId).Distinct().Count() != request.Items.Count)
        {
            throw new DomainValidationException(
                "items",
                "A return requires a reason and unique order items with positive quantities.",
                "Returns.RequestInvalid");
        }
    }

    private static void ValidatePagination(int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            throw new DomainValidationException(
                "page",
                "Page must be positive and page size must be between 1 and 100.",
                "Validation.InvalidPagination");
        }
    }

    private static ReturnResponse ToResponse(
        @Return item,
        IReadOnlyList<CreateReturnItemRequest> requestedItems) =>
        new(
            item.Id,
            item.OrderId,
            item.Status.ToString(),
            item.Reason,
            requestedItems.Select(request => new ReturnItemResponse(request.OrderItemId, request.Quantity)).ToArray(),
            item.CreatedAtUtc);
}

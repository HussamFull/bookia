using System.Data;
using Bookia.Application.Common.Models;
using Bookia.Application.Abstractions.Time;
using Bookia.Application.Features.Checkout;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Infrastructure.Features.Checkout;

public sealed class OrderService(
    BookiaDbContext dbContext,
    CheckoutService checkoutService,
    IDateTimeProvider dateTimeProvider) : IOrderService
{
    public async Task<PagedResult<OrderSummaryResponse>> GetOrdersAsync(
        Guid userId,
        OrderQuery query,
        CancellationToken cancellationToken)
    {
        OrderStatus? status = null;
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            if (!Enum.TryParse(query.Status, ignoreCase: true, out OrderStatus parsed) ||
                !Enum.IsDefined(parsed))
            {
                throw new DomainValidationException(
                    "status",
                    "The requested order status is not valid.",
                    "Orders.StatusInvalid");
            }

            status = parsed;
        }

        var orders = dbContext.Orders.AsNoTracking().Where(order => order.UserId == userId);
        if (status.HasValue)
        {
            orders = orders.Where(order => order.Status == status.Value);
        }

        int totalCount = await orders.CountAsync(cancellationToken);
        var entries = await orders
            .OrderByDescending(order => order.CreatedAtUtc)
            .ThenByDescending(order => order.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(order => new OrderSummaryResponse(
                order.Id,
                order.OrderNumber,
                order.Status.ToString(),
                order.CurrencyCode,
                order.Subtotal,
                order.DiscountTotal,
                order.ShippingTotal,
                order.TaxTotal,
                order.GrandTotal,
                order.CreatedAtUtc))
            .ToListAsync(cancellationToken);
        return PagedResult<OrderSummaryResponse>.Create(
            entries,
            query.Page,
            query.PageSize,
            totalCount);
    }

    public async Task<OrderDetailsResponse> GetOrderAsync(
        Guid userId,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var order = await dbContext.Orders.AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.Id == orderId && item.UserId == userId,
                cancellationToken)
            ?? throw new NotFoundException("Order", orderId);
        return await checkoutService.GetDetailsAsync(order, cancellationToken);
    }

    public async Task<OrderDetailsResponse> CancelAsync(
        Guid userId,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var strategy = dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);
            var order = await dbContext.Orders.SingleOrDefaultAsync(
                item => item.Id == orderId && item.UserId == userId,
                cancellationToken)
                ?? throw new NotFoundException("Order", orderId);
            if (order.Status is not (OrderStatus.Pending or OrderStatus.Confirmed))
            {
                throw new ConflictException(
                    "Orders.CancellationNotAllowed",
                    "This order can no longer be cancelled.");
            }

            var reservations = await dbContext.InventoryTransactions
                .Where(item => item.ReferenceType == "Order" &&
                    item.ReferenceId == order.Id &&
                    item.Type == InventoryTransactionType.Reservation)
                .ToListAsync(cancellationToken);
            var variantIds = reservations.Select(item => item.BookVariantId).Distinct().ToArray();
            var warehouseIds = reservations.Select(item => item.WarehouseId).Distinct().ToArray();
            var inventory = await dbContext.Inventories
                .Where(item => variantIds.Contains(item.BookVariantId) &&
                    warehouseIds.Contains(item.WarehouseId))
                .ToListAsync(cancellationToken);

            foreach (var reservation in reservations)
            {
                var row = inventory.SingleOrDefault(item =>
                    item.BookVariantId == reservation.BookVariantId &&
                    item.WarehouseId == reservation.WarehouseId)
                    ?? throw new ConflictException(
                        "Orders.ReservationMissing",
                        "A reserved inventory record is missing; the order cannot be safely cancelled.");
                int releaseQuantity = -reservation.QuantityDelta;
                if (releaseQuantity <= 0 || row.QuantityReserved < releaseQuantity)
                {
                    throw new ConflictException(
                        "Orders.ReservationInvalid",
                        "The reserved inventory quantity is inconsistent; the order cannot be safely cancelled.");
                }

                row.QuantityReserved -= releaseQuantity;
                dbContext.InventoryTransactions.Add(new InventoryTransaction
                {
                    BookVariantId = reservation.BookVariantId,
                    WarehouseId = reservation.WarehouseId,
                    Type = InventoryTransactionType.ReservationRelease,
                    QuantityDelta = releaseQuantity,
                    ReferenceType = "Order",
                    ReferenceId = order.Id,
                    Note = $"Reservation released for cancelled order {order.OrderNumber}.",
                    ActorId = userId.ToString(),
                    OccurredAtUtc = dateTimeProvider.UtcNow
                });
            }

            OrderStatus oldStatus = order.Status;
            order.Status = OrderStatus.Cancelled;
            dbContext.OrderStatusHistories.Add(new OrderStatusHistory
            {
                OrderId = order.Id,
                OldStatus = oldStatus,
                NewStatus = OrderStatus.Cancelled,
                ChangedBy = userId.ToString(),
                Reason = "Cancelled by customer.",
                ChangedAtUtc = dateTimeProvider.UtcNow
            });
            dbContext.Notifications.Add(new Notification
            {
                UserId = userId,
                Type = NotificationType.OrderUpdate,
                Title = "Order cancelled",
                Message = $"Your order {order.OrderNumber} has been cancelled.",
                ReferenceType = "Order",
                ReferenceId = order.Id
            });

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new ConflictException(
                    "Orders.InventoryConcurrencyConflict",
                    "Inventory changed while cancelling the order. Refresh and try again.");
            }

            var response = await checkoutService.GetDetailsAsync(order, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return response;
        });
    }
}

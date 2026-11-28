using System.Data;
using Bookia.Application.Abstractions.Time;
using Bookia.Application.Configuration;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bookia.Infrastructure.BackgroundJobs;

public sealed class ExpiredInventoryReservationsCleanupJob(
    BookiaDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    IOptions<PaymentOptions> options,
    ILogger<ExpiredInventoryReservationsCleanupJob> logger)
{
    public async Task<int> ExecuteAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset cutoff = dateTimeProvider.UtcNow.AddMinutes(-options.Value.InventoryReservationMinutes);
        var expiredOrderIds = await dbContext.Orders.AsNoTracking()
            .Where(order => order.Status == OrderStatus.Pending &&
                order.CreatedAtUtc <= cutoff &&
                !dbContext.Payments.Any(payment =>
                    payment.OrderId == order.Id && payment.Status == PaymentStatus.Captured))
            .OrderBy(order => order.CreatedAtUtc)
            .Select(order => order.Id)
            .Take(100)
            .ToListAsync(cancellationToken);

        int releasedCount = 0;
        foreach (Guid orderId in expiredOrderIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var strategy = dbContext.Database.CreateExecutionStrategy();
            bool released = await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);
                var order = await dbContext.Orders.SingleOrDefaultAsync(
                    item => item.Id == orderId &&
                        item.Status == OrderStatus.Pending &&
                        item.CreatedAtUtc <= cutoff &&
                        !dbContext.Payments.Any(payment =>
                            payment.OrderId == item.Id && payment.Status == PaymentStatus.Captured),
                    cancellationToken);
                if (order is null)
                {
                    await transaction.CommitAsync(cancellationToken);
                    return false;
                }

                var reservations = await dbContext.InventoryTransactions
                    .Where(item => item.ReferenceType == "Order" &&
                        item.ReferenceId == order.Id &&
                        item.Type == InventoryTransactionType.Reservation)
                    .ToListAsync(cancellationToken);
                var inventory = await dbContext.Inventories
                    .Where(item => reservations.Select(reservation => reservation.BookVariantId)
                        .Contains(item.BookVariantId) &&
                        reservations.Select(reservation => reservation.WarehouseId)
                            .Contains(item.WarehouseId))
                    .ToListAsync(cancellationToken);

                foreach (var reservation in reservations)
                {
                    int releaseQuantity = -reservation.QuantityDelta;
                    var row = inventory.SingleOrDefault(item =>
                        item.BookVariantId == reservation.BookVariantId &&
                        item.WarehouseId == reservation.WarehouseId)
                        ?? throw new ConflictException(
                            "Inventory.ReservationMissing",
                            "An expired order reservation has no inventory record.");
                    if (releaseQuantity <= 0 || row.QuantityReserved < releaseQuantity)
                    {
                        throw new ConflictException(
                            "Inventory.ReservationInvalid",
                            "An expired order reservation is inconsistent with reserved stock.");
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
                        Note = $"Expired reservation released for order {order.OrderNumber}.",
                        ActorId = "system:reservation-cleanup",
                        OccurredAtUtc = dateTimeProvider.UtcNow
                    });
                }

                foreach (var payment in await dbContext.Payments
                             .Where(item => item.OrderId == order.Id &&
                                 (item.Status == PaymentStatus.Pending ||
                                  item.Status == PaymentStatus.Authorized))
                             .ToListAsync(cancellationToken))
                {
                    payment.Status = PaymentStatus.Expired;
                }

                order.Status = OrderStatus.Failed;
                dbContext.OrderStatusHistories.Add(new OrderStatusHistory
                {
                    OrderId = order.Id,
                    OldStatus = OrderStatus.Pending,
                    NewStatus = OrderStatus.Failed,
                    ChangedBy = "system:reservation-cleanup",
                    Reason = "Payment reservation expired.",
                    ChangedAtUtc = dateTimeProvider.UtcNow
                });
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return true;
            });

            if (released)
            {
                releasedCount++;
            }
        }

        if (releasedCount > 0)
        {
            logger.LogInformation("Released inventory reservations for {OrderCount} expired orders.", releasedCount);
        }

        return releasedCount;
    }
}

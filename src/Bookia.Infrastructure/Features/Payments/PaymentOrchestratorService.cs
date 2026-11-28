using System.Data;
using System.Text.Json;
using Bookia.Application.Abstractions.Payments;
using Bookia.Application.Abstractions.Time;
using Bookia.Application.Features.Payments;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Infrastructure.Features.Payments;

public sealed class PaymentOrchestratorService(
    BookiaDbContext dbContext,
    IEnumerable<IPaymentGatewayAdapter> gatewayAdapters,
    IDateTimeProvider dateTimeProvider,
    IHttpContextAccessor httpContextAccessor) : IPaymentOrchestratorService
{
    private const int MaximumWebhookBytes = 65_536;
    private static readonly JsonSerializerOptions WebhookJsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<PaymentInitiationResult> InitiateAsync(
        Guid userId,
        InitiatePaymentRequest request,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        string key = ValidateIdempotencyKey(idempotencyKey);
        if (request.OrderId == Guid.Empty || !Enum.IsDefined(request.MethodType))
        {
            throw new DomainValidationException(
                "orderId",
                "A valid order and payment method are required.",
                "Payments.InvalidRequest");
        }

        var strategy = dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);
            var order = await dbContext.Orders.SingleOrDefaultAsync(
                item => item.Id == request.OrderId && item.UserId == userId,
                cancellationToken)
                ?? throw new NotFoundException("Order", request.OrderId);

            var existing = await dbContext.Payments.SingleOrDefaultAsync(
                payment => payment.OrderId == order.Id && payment.IdempotencyKey == key,
                cancellationToken);
            if (existing is not null)
            {
                if (existing.MethodType != request.MethodType)
                {
                    throw new ConflictException(
                        "Payments.IdempotencyConflict",
                        "The Idempotency-Key was already used with a different payment method.");
                }

                var existingAdapter = GetAdapter(existing.Provider);
                var replay = MapInitiation(existing, existingAdapter);
                await transaction.CommitAsync(cancellationToken);
                return new PaymentInitiationResult(replay, WasCreated: false);
            }

            if (order.Status != OrderStatus.Pending || order.GrandTotal <= 0m)
            {
                throw new ConflictException(
                    "Payments.OrderNotPayable",
                    "Only a pending order with a positive total can be paid.");
            }

            bool hasOpenAttempt = await dbContext.Payments.AnyAsync(
                payment => payment.OrderId == order.Id &&
                    (payment.Status == PaymentStatus.Pending ||
                     payment.Status == PaymentStatus.Authorized),
                cancellationToken);
            if (hasOpenAttempt)
            {
                throw new ConflictException(
                    "Payments.AttemptAlreadyOpen",
                    "This order already has a pending payment attempt.");
            }

            var adapter = gatewayAdapters.FirstOrDefault(item => item.CanInitiate(request.MethodType))
                ?? throw new BusinessRuleViolationException(
                    "Payments.MethodUnavailable",
                    "The selected payment method is not enabled for this environment.");

            var payment = new Payment
            {
                OrderId = order.Id,
                Provider = adapter.ProviderName,
                MethodType = request.MethodType,
                Amount = order.GrandTotal,
                CurrencyCode = order.CurrencyCode,
                Status = PaymentStatus.Pending,
                IdempotencyKey = key
            };
            GatewayInitiationResult initiation = await adapter.InitiateAsync(
                payment.Id,
                payment.MethodType,
                payment.Amount,
                payment.CurrencyCode,
                cancellationToken);
            payment.ProviderReferenceId = initiation.ProviderReferenceId;
            dbContext.Payments.Add(payment);

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
            {
                await transaction.RollbackAsync(cancellationToken);
                dbContext.ChangeTracker.Clear();
                var replayedPayment = await dbContext.Payments.SingleOrDefaultAsync(
                    item => item.OrderId == order.Id && item.IdempotencyKey == key,
                    cancellationToken);
                if (replayedPayment is null)
                {
                    throw;
                }

                return new PaymentInitiationResult(
                    MapInitiation(replayedPayment, GetAdapter(replayedPayment.Provider)),
                    WasCreated: false);
            }

            return new PaymentInitiationResult(
                new PaymentResponse(
                    payment.Id,
                    payment.OrderId,
                    payment.Provider,
                    payment.MethodType.ToString(),
                    payment.Amount,
                    payment.CurrencyCode,
                    payment.Status.ToString(),
                    payment.ProviderReferenceId,
                    initiation.CheckoutUrl,
                    initiation.Instructions,
                    payment.CreatedAtUtc),
                WasCreated: true);
        });
    }

    public async Task<IReadOnlyList<PaymentDetailsResponse>> GetOrderPaymentsAsync(
        Guid userId,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        bool ownsOrder = await dbContext.Orders.AsNoTracking()
            .AnyAsync(order => order.Id == orderId && order.UserId == userId, cancellationToken);
        if (!ownsOrder)
        {
            throw new NotFoundException("Order", orderId);
        }

        var payments = await dbContext.Payments.AsNoTracking()
            .Where(payment => payment.OrderId == orderId)
            .OrderByDescending(payment => payment.CreatedAtUtc)
            .ToListAsync(cancellationToken);
        Guid[] paymentIds = payments.Select(payment => payment.Id).ToArray();
        var transactions = await dbContext.PaymentTransactions.AsNoTracking()
            .Where(item => paymentIds.Contains(item.PaymentId))
            .OrderBy(item => item.OccurredAtUtc)
            .ToListAsync(cancellationToken);

        return payments.Select(payment => new PaymentDetailsResponse(
            payment.Id,
            payment.OrderId,
            payment.Provider,
            payment.MethodType.ToString(),
            payment.Amount,
            payment.CurrencyCode,
            payment.Status.ToString(),
            payment.ProviderReferenceId,
            transactions.Where(item => item.PaymentId == payment.Id)
                .Select(item => new PaymentTransactionResponse(
                    item.Id,
                    item.Type.ToString(),
                    item.Amount,
                    item.CurrencyCode,
                    item.Status.ToString(),
                    item.ProviderEventId,
                    item.OccurredAtUtc))
                .ToArray()))
            .ToArray();
    }

    public async Task<PaymentWebhookResponse> ProcessWebhookAsync(
        string provider,
        ReadOnlyMemory<byte> body,
        string? signature,
        CancellationToken cancellationToken)
    {
        if (body.IsEmpty || body.Length > MaximumWebhookBytes)
        {
            throw new DomainValidationException(
                "body",
                "The webhook payload is empty or exceeds the supported size.",
                "Payments.WebhookPayloadInvalid");
        }

        var adapter = gatewayAdapters.FirstOrDefault(
            item => item.ProviderName.Equals(provider, StringComparison.OrdinalIgnoreCase));
        if (adapter is null || !adapter.SupportsWebhooks ||
            !adapter.VerifyWebhookSignature(body.Span, signature))
        {
            throw new UnauthorizedException(
                "Payments.WebhookSignatureInvalid",
                "The provider webhook signature is invalid.");
        }

        PaymentWebhookEvent webhookEvent;
        try
        {
            webhookEvent = JsonSerializer.Deserialize<PaymentWebhookEvent>(body.Span, WebhookJsonOptions)
                ?? throw new JsonException("The webhook payload is empty.");
        }
        catch (JsonException)
        {
            throw new DomainValidationException(
                "body",
                "The provider webhook payload is malformed.",
                "Payments.WebhookPayloadInvalid");
        }

        if (string.IsNullOrWhiteSpace(webhookEvent.EventId) ||
            webhookEvent.EventId.Length > 180 ||
            string.IsNullOrWhiteSpace(webhookEvent.PaymentReferenceId) ||
            webhookEvent.PaymentReferenceId.Length > 200 ||
            webhookEvent.Amount <= 0m ||
            string.IsNullOrWhiteSpace(webhookEvent.CurrencyCode) ||
            webhookEvent.CurrencyCode.Length != 3 ||
            webhookEvent.OccurredAtUtc == default ||
            !(string.Equals(webhookEvent.Status, "Succeeded", StringComparison.OrdinalIgnoreCase) ||
              string.Equals(webhookEvent.Status, "Failed", StringComparison.OrdinalIgnoreCase)))
        {
            throw new DomainValidationException(
                "body",
                "The provider webhook payload contains invalid event data.",
                "Payments.WebhookPayloadInvalid");
        }

        string providerEventId = $"{adapter.ProviderName}:{webhookEvent.EventId}";
        var strategy = dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);

            if (await dbContext.PaymentTransactions.AnyAsync(
                    item => item.ProviderEventId == providerEventId,
                    cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return new PaymentWebhookResponse(Processed: false, Duplicate: true);
            }

            var payment = await dbContext.Payments.SingleOrDefaultAsync(
                item => item.Provider == adapter.ProviderName &&
                    item.ProviderReferenceId == webhookEvent.PaymentReferenceId,
                cancellationToken)
                ?? throw new NotFoundException("Payment", webhookEvent.PaymentReferenceId);
            if (payment.Amount != webhookEvent.Amount ||
                !payment.CurrencyCode.Equals(webhookEvent.CurrencyCode, StringComparison.OrdinalIgnoreCase))
            {
                throw new ConflictException(
                    "Payments.WebhookAmountMismatch",
                    "The verified provider event does not match the stored payment amount and currency.");
            }

            var order = await dbContext.Orders.SingleAsync(
                item => item.Id == payment.OrderId,
                cancellationToken);
            bool succeeded = string.Equals(
                webhookEvent.Status,
                "Succeeded",
                StringComparison.OrdinalIgnoreCase);
            if (succeeded && payment.Status is PaymentStatus.Cancelled or PaymentStatus.Expired)
            {
                throw new ConflictException(
                    "Payments.PaymentAttemptClosed",
                    "A closed payment attempt cannot be marked successful.");
            }

            bool mayCapture = succeeded &&
                payment.Status is PaymentStatus.Pending or PaymentStatus.Authorized or PaymentStatus.Failed;
            if (mayCapture)
            {
                if (order.Status != OrderStatus.Pending)
                {
                    throw new ConflictException(
                        "Payments.OrderNotPayable",
                        "The order is no longer awaiting payment.");
                }

                await CommitInventoryReservationsAsync(order, cancellationToken);
                await GrantDigitalEntitlementsAsync(order, cancellationToken);
                payment.Status = PaymentStatus.Captured;
                order.Status = OrderStatus.Confirmed;
                dbContext.OrderStatusHistories.Add(new OrderStatusHistory
                {
                    OrderId = order.Id,
                    OldStatus = OrderStatus.Pending,
                    NewStatus = OrderStatus.Confirmed,
                    ChangedBy = $"payment-webhook:{adapter.ProviderName}",
                    Reason = "Payment confirmed by a verified provider webhook.",
                    ChangedAtUtc = dateTimeProvider.UtcNow
                });
                dbContext.Notifications.Add(new Notification
                {
                    UserId = order.UserId,
                    Type = NotificationType.OrderUpdate,
                    Title = "Payment confirmed",
                    Message = $"Payment for order {order.OrderNumber} has been confirmed.",
                    ReferenceType = "Order",
                    ReferenceId = order.Id
                });
            }
            else if (!succeeded &&
                payment.Status is PaymentStatus.Pending or PaymentStatus.Authorized)
            {
                payment.Status = PaymentStatus.Failed;
            }

            dbContext.PaymentTransactions.Add(new PaymentTransaction
            {
                PaymentId = payment.Id,
                ProviderEventId = providerEventId,
                Type = mayCapture ? PaymentTransactionType.Capture : PaymentTransactionType.Notification,
                Amount = webhookEvent.Amount,
                CurrencyCode = payment.CurrencyCode,
                Status = payment.Status,
                SafeEventReference = $"status={webhookEvent.Status}",
                OccurredAtUtc = webhookEvent.OccurredAtUtc.ToUniversalTime()
            });

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new ConflictException(
                    "Payments.InventoryConcurrencyConflict",
                    "Inventory changed while confirming payment. The provider may retry this event.");
            }
            catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
            {
                await transaction.RollbackAsync(cancellationToken);
                dbContext.ChangeTracker.Clear();
                if (await dbContext.PaymentTransactions.AnyAsync(
                        item => item.ProviderEventId == providerEventId,
                        cancellationToken))
                {
                    return new PaymentWebhookResponse(Processed: false, Duplicate: true);
                }

                throw;
            }

            return new PaymentWebhookResponse(Processed: true, Duplicate: false);
        });
    }

    public async Task<RefundInitiationResult> CreateRefundAsync(
        Guid administratorId,
        Guid paymentId,
        CreateRefundRequest request,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        string key = ValidateIdempotencyKey(idempotencyKey);
        if (request.Amount <= 0m || request.Amount > 9999999999999999m || paymentId == Guid.Empty)
        {
            throw new DomainValidationException(
                "amount",
                "A positive refund amount and valid payment are required.",
                "Payments.RefundInvalid");
        }

        var strategy = dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);
            var payment = await dbContext.Payments.SingleOrDefaultAsync(
                item => item.Id == paymentId,
                cancellationToken)
                ?? throw new NotFoundException("Payment", paymentId);

            var existing = await dbContext.Refunds.SingleOrDefaultAsync(
                item => item.PaymentId == payment.Id && item.IdempotencyKey == key,
                cancellationToken);
            if (existing is not null)
            {
                if (existing.Amount != request.Amount ||
                    !string.Equals(existing.Reason, request.Reason?.Trim(), StringComparison.Ordinal))
                {
                    throw new ConflictException(
                        "Payments.IdempotencyConflict",
                        "The Idempotency-Key was already used with a different refund request.");
                }

                await transaction.CommitAsync(cancellationToken);
                return new RefundInitiationResult(MapRefund(existing), WasCreated: false);
            }

            if (payment.Status is not (PaymentStatus.Captured or PaymentStatus.PartiallyRefunded))
            {
                throw new ConflictException(
                    "Payments.RefundNotAvailable",
                    "Only a captured payment can be refunded.");
            }

            decimal alreadyRefunded = await dbContext.Refunds
                .Where(item => item.PaymentId == payment.Id && item.Status != RefundStatus.Failed)
                .SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
            if (request.Amount > payment.Amount - alreadyRefunded)
            {
                throw new BusinessRuleViolationException(
                    "Payments.RefundExceedsCapturedAmount",
                    "The refund amount exceeds the remaining refundable balance.");
            }

            var adapter = gatewayAdapters.FirstOrDefault(
                item => item.ProviderName.Equals(payment.Provider, StringComparison.OrdinalIgnoreCase))
                ?? throw new BusinessRuleViolationException(
                    "Payments.ProviderUnavailable",
                    "The payment provider is not available to process this refund.");
            GatewayRefundResult providerResult = await adapter.RefundAsync(
                payment.ProviderReferenceId,
                request.Amount,
                payment.CurrencyCode,
                key,
                cancellationToken);
            var refund = new Refund
            {
                PaymentId = payment.Id,
                OrderId = payment.OrderId,
                IdempotencyKey = key,
                Amount = request.Amount,
                CurrencyCode = payment.CurrencyCode,
                Reason = request.Reason?.Trim(),
                ProviderRefundReference = providerResult.ProviderRefundReference,
                Status = providerResult.Status
            };
            refund.MarkCreated(dateTimeProvider.UtcNow, administratorId.ToString());
            dbContext.Refunds.Add(refund);
            var order = await dbContext.Orders.SingleAsync(
                item => item.Id == payment.OrderId,
                cancellationToken);
            PaymentStatus oldPaymentStatus = payment.Status;
            OrderStatus oldOrderStatus = order.Status;
            if (refund.Status == RefundStatus.Completed)
            {
                decimal totalRefunded = alreadyRefunded + refund.Amount;
                payment.Status = totalRefunded >= payment.Amount
                    ? PaymentStatus.Refunded
                    : PaymentStatus.PartiallyRefunded;
                order.Status = totalRefunded >= payment.Amount
                    ? OrderStatus.Refunded
                    : OrderStatus.PartiallyRefunded;
                dbContext.Notifications.Add(new Notification
                {
                    UserId = order.UserId,
                    Type = NotificationType.PaymentUpdate,
                    Title = "Refund processed",
                    Message = $"A refund of {refund.Amount} {refund.CurrencyCode} was processed for order {order.OrderNumber}.",
                    ReferenceType = "Refund",
                    ReferenceId = refund.Id
                });
            }

            var httpContext = httpContextAccessor.HttpContext;
            dbContext.AuditLogs.Add(new AuditLog
            {
                ActorId = administratorId.ToString(),
                ActorUserId = administratorId,
                Action = "Payment.RefundCreated",
                EntityType = nameof(Refund),
                EntityId = refund.Id.ToString(),
                BeforeJson = JsonSerializer.Serialize(new
                {
                    PaymentStatus = oldPaymentStatus.ToString(),
                    OrderStatus = oldOrderStatus.ToString(),
                    AlreadyRefunded = alreadyRefunded
                }),
                AfterJson = JsonSerializer.Serialize(new
                {
                    refund.Amount,
                    refund.CurrencyCode,
                    Status = refund.Status.ToString(),
                    PaymentStatus = payment.Status.ToString(),
                    OrderStatus = order.Status.ToString()
                }),
                IpAddress = httpContext?.Connection.RemoteIpAddress?.ToString(),
                CorrelationId = httpContext?.TraceIdentifier,
                RedactedChangeSummary = $"Refund created for payment {payment.Id}.",
                OccurredAtUtc = dateTimeProvider.UtcNow
            });
            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
            {
                await transaction.RollbackAsync(cancellationToken);
                dbContext.ChangeTracker.Clear();
                var replayedRefund = await dbContext.Refunds.SingleOrDefaultAsync(
                    item => item.PaymentId == paymentId && item.IdempotencyKey == key,
                    cancellationToken);
                if (replayedRefund is null)
                {
                    throw;
                }

                return new RefundInitiationResult(MapRefund(replayedRefund), WasCreated: false);
            }

            return new RefundInitiationResult(MapRefund(refund), WasCreated: true);
        });
    }

    private async Task CommitInventoryReservationsAsync(Order order, CancellationToken cancellationToken)
    {
        var orderItems = await dbContext.OrderItems
            .Where(item => item.OrderId == order.Id)
            .ToListAsync(cancellationToken);
        var physicalQuantities = orderItems
            .Where(item => Enum.TryParse(item.ProductTypeSnapshot, ignoreCase: true, out ProductType productType) &&
                productType is ProductType.Physical or ProductType.PhysicalAndDigital)
            .GroupBy(item => item.BookVariantId)
            .Where(group => group.Key.HasValue)
            .ToDictionary(group => group.Key!.Value, group => group.Sum(item => item.Quantity));

        var reservations = await dbContext.InventoryTransactions
            .Where(item => item.ReferenceType == "Order" &&
                item.ReferenceId == order.Id &&
                item.Type == InventoryTransactionType.Reservation)
            .ToListAsync(cancellationToken);
        var reservedQuantities = reservations
            .GroupBy(item => item.BookVariantId)
            .ToDictionary(group => group.Key, group => group.Sum(item => -item.QuantityDelta));
        if (physicalQuantities.Count != reservedQuantities.Count ||
            physicalQuantities.Any(item =>
                !reservedQuantities.TryGetValue(item.Key, out int reserved) || reserved != item.Value))
        {
            throw new ConflictException(
                "Payments.ReservationMismatch",
                "The order inventory reservation is missing or inconsistent.");
        }

        foreach (var reservation in reservations)
        {
            int quantity = -reservation.QuantityDelta;
            var inventory = await dbContext.Inventories.SingleOrDefaultAsync(
                item => item.BookVariantId == reservation.BookVariantId &&
                    item.WarehouseId == reservation.WarehouseId,
                cancellationToken)
                ?? throw new ConflictException(
                    "Payments.ReservationMissing",
                    "A reserved inventory record is missing.");
            if (quantity <= 0 || inventory.QuantityOnHand < quantity ||
                inventory.QuantityReserved < quantity)
            {
                throw new ConflictException(
                    "Payments.ReservationInvalid",
                    "The reserved inventory quantity is no longer available.");
            }

            inventory.QuantityOnHand -= quantity;
            inventory.QuantityReserved -= quantity;
            dbContext.InventoryTransactions.Add(new InventoryTransaction
            {
                BookVariantId = reservation.BookVariantId,
                WarehouseId = reservation.WarehouseId,
                Type = InventoryTransactionType.Sale,
                QuantityDelta = -quantity,
                ReferenceType = "Order",
                ReferenceId = order.Id,
                Note = $"Inventory reservation committed for order {order.OrderNumber}.",
                ActorId = "PaymentWebhook",
                OccurredAtUtc = dateTimeProvider.UtcNow
            });
        }
    }

    private async Task GrantDigitalEntitlementsAsync(Order order, CancellationToken cancellationToken)
    {
        var items = await dbContext.OrderItems
            .Where(item => item.OrderId == order.Id && item.BookVariantId.HasValue)
            .ToListAsync(cancellationToken);
        foreach (var item in items)
        {
            if (!Enum.TryParse(item.ProductTypeSnapshot, ignoreCase: true, out ProductType productType) ||
                productType is not (ProductType.Digital or ProductType.PhysicalAndDigital))
            {
                continue;
            }

            Guid variantId = item.BookVariantId!.Value;
            bool exists = await dbContext.DigitalEntitlements.AnyAsync(
                entitlement => entitlement.UserId == order.UserId &&
                    entitlement.OrderItemId == item.Id &&
                    entitlement.BookVariantId == variantId,
                cancellationToken);
            if (exists)
            {
                continue;
            }

            dbContext.DigitalEntitlements.Add(new DigitalEntitlement
            {
                UserId = order.UserId,
                OrderItemId = item.Id,
                BookVariantId = variantId,
                GrantedAtUtc = dateTimeProvider.UtcNow,
                Status = EntitlementStatus.Active
            });
        }
    }

    private PaymentResponse MapInitiation(Payment payment, IPaymentGatewayAdapter adapter)
    {
        GatewayInitiationResult initiation = adapter.GetInitiationResult(
            payment.ProviderReferenceId,
            payment.MethodType);
        return new PaymentResponse(
            payment.Id,
            payment.OrderId,
            payment.Provider,
            payment.MethodType.ToString(),
            payment.Amount,
            payment.CurrencyCode,
            payment.Status.ToString(),
            payment.ProviderReferenceId,
            initiation.CheckoutUrl,
            initiation.Instructions,
            payment.CreatedAtUtc);
    }

    private static RefundResponse MapRefund(Refund refund) =>
        new(
            refund.Id,
            refund.PaymentId,
            refund.OrderId,
            refund.Amount,
            refund.CurrencyCode,
            refund.Status.ToString(),
            refund.ProviderRefundReference,
            refund.CreatedAtUtc);

    private IPaymentGatewayAdapter GetAdapter(string provider) =>
        gatewayAdapters.FirstOrDefault(
            item => item.ProviderName.Equals(provider, StringComparison.OrdinalIgnoreCase))
        ?? throw new BusinessRuleViolationException(
            "Payments.ProviderUnavailable",
            "The payment provider is not available in this environment.");

    private static string ValidateIdempotencyKey(string? idempotencyKey)
    {
        string key = idempotencyKey?.Trim() ?? string.Empty;
        if (key.Length is 0 or > 128)
        {
            throw new DomainValidationException(
                "idempotencyKey",
                "A non-empty Idempotency-Key of at most 128 characters is required.",
                "Payments.IdempotencyKeyRequired");
        }

        return key;
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException sqlException &&
        sqlException.Errors.Cast<SqlError>().Any(error => error.Number is 2601 or 2627);
}

namespace Bookia.Application.Features.Payments;

/// <summary>Coordinates payment initiation, verified webhooks, payment history, and refunds.</summary>
public interface IPaymentOrchestratorService
{
    Task<PaymentInitiationResult> InitiateAsync(
        Guid userId,
        InitiatePaymentRequest request,
        string? idempotencyKey,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<PaymentDetailsResponse>> GetOrderPaymentsAsync(
        Guid userId,
        Guid orderId,
        CancellationToken cancellationToken);

    Task<PaymentWebhookResponse> ProcessWebhookAsync(
        string provider,
        ReadOnlyMemory<byte> body,
        string? signature,
        CancellationToken cancellationToken);

    Task<RefundInitiationResult> CreateRefundAsync(
        Guid administratorId,
        Guid paymentId,
        CreateRefundRequest request,
        string? idempotencyKey,
        CancellationToken cancellationToken);
}

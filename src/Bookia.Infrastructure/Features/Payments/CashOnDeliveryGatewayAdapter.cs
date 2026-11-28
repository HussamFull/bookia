using Bookia.Application.Abstractions.Payments;
using Bookia.Application.Configuration;
using Bookia.Domain.Enums;
using Microsoft.Extensions.Options;

namespace Bookia.Infrastructure.Features.Payments;

public sealed class CashOnDeliveryGatewayAdapter(IOptions<PaymentOptions> options) : IPaymentGatewayAdapter
{
    public string ProviderName => "cod";

    public bool CanInitiate(PaymentMethodType methodType) =>
        options.Value.EnableCod && methodType == PaymentMethodType.CashOnDelivery;

    public Task<GatewayInitiationResult> InitiateAsync(
        Guid paymentId,
        PaymentMethodType methodType,
        decimal amount,
        string currencyCode,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(GetInitiationResult(paymentId.ToString("N"), methodType));
    }

    public GatewayInitiationResult GetInitiationResult(string? providerReferenceId, PaymentMethodType methodType) =>
        new(providerReferenceId, null, "Pay the courier when your order is delivered.");

    public bool SupportsWebhooks => false;

    public bool VerifyWebhookSignature(ReadOnlySpan<byte> payload, string? signature) => false;

    public Task<GatewayRefundResult> RefundAsync(
        string? providerReferenceId,
        decimal amount,
        string currencyCode,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new GatewayRefundResult(null, RefundStatus.Pending));
    }
}

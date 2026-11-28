using Bookia.Application.Abstractions.Payments;
using Bookia.Application.Configuration;
using Bookia.Domain.Enums;
using Microsoft.Extensions.Options;

namespace Bookia.Infrastructure.Features.Payments;

public sealed class BankTransferGatewayAdapter(IOptions<PaymentOptions> options) : IPaymentGatewayAdapter
{
    public string ProviderName => "bank-transfer";

    public bool CanInitiate(PaymentMethodType methodType) =>
        options.Value.EnableBankTransfer &&
        !string.IsNullOrWhiteSpace(options.Value.BankTransferInstructions) &&
        methodType == PaymentMethodType.BankTransfer;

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

    public GatewayInitiationResult GetInitiationResult(string? providerReferenceId, PaymentMethodType methodType)
    {
        return new GatewayInitiationResult(
            providerReferenceId,
            null,
            options.Value.BankTransferInstructions);
    }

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

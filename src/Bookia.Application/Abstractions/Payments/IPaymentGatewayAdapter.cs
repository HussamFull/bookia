using Bookia.Domain.Enums;

namespace Bookia.Application.Abstractions.Payments;

/// <summary>Creates provider sessions and validates provider webhooks.</summary>
public interface IPaymentGatewayAdapter
{
    /// <summary>The stable provider identifier used by persisted payments and webhook routes.</summary>
    string ProviderName { get; }

    /// <summary>Indicates whether this adapter can initiate the selected payment method.</summary>
    bool CanInitiate(PaymentMethodType methodType);

    /// <summary>Starts a payment session without accepting payment credentials from Bookia.</summary>
    Task<GatewayInitiationResult> InitiateAsync(
        Guid paymentId,
        PaymentMethodType methodType,
        decimal amount,
        string currencyCode,
        CancellationToken cancellationToken);

    /// <summary>Reconstructs safe client instructions when an idempotent request is replayed.</summary>
    GatewayInitiationResult GetInitiationResult(string? providerReferenceId, PaymentMethodType methodType);

    /// <summary>Indicates whether this provider accepts signed webhooks.</summary>
    bool SupportsWebhooks { get; }

    /// <summary>Verifies a signature over the exact raw webhook bytes.</summary>
    bool VerifyWebhookSignature(ReadOnlySpan<byte> payload, string? signature);

    /// <summary>Requests a provider or manual refund and returns its current processing state.</summary>
    Task<GatewayRefundResult> RefundAsync(
        string? providerReferenceId,
        decimal amount,
        string currencyCode,
        string idempotencyKey,
        CancellationToken cancellationToken);
}

/// <summary>Safe initiation details returned to the customer.</summary>
public sealed record GatewayInitiationResult(
    string? ProviderReferenceId,
    string? CheckoutUrl,
    string? Instructions);

/// <summary>Provider or manual refund processing result.</summary>
public sealed record GatewayRefundResult(
    string? ProviderRefundReference,
    Bookia.Domain.Enums.RefundStatus Status);

using System.Security.Cryptography;
using System.Text;
using Bookia.Application.Abstractions.Payments;
using Bookia.Application.Configuration;
using Bookia.Domain.Enums;
using Microsoft.Extensions.Options;

namespace Bookia.Infrastructure.Features.Payments;

public sealed class DevelopmentPaymentGatewayAdapter(IOptions<PaymentOptions> options) : IPaymentGatewayAdapter
{
    public string ProviderName => "development";

    public bool CanInitiate(PaymentMethodType methodType) =>
        options.Value.EnableDevelopmentProvider &&
        methodType is PaymentMethodType.BankCard or PaymentMethodType.PayPal or PaymentMethodType.DigitalWallet;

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
        string? checkoutUrl = string.IsNullOrWhiteSpace(providerReferenceId)
            ? null
            : $"https://checkout.bookia.invalid/session/{Uri.EscapeDataString(providerReferenceId)}";
        return new GatewayInitiationResult(
            providerReferenceId,
            checkoutUrl,
            "Development-only checkout session. No real payment will be collected.");
    }

    public bool SupportsWebhooks => options.Value.EnableDevelopmentProvider;

    public bool VerifyWebhookSignature(ReadOnlySpan<byte> payload, string? signature)
    {
        if (!SupportsWebhooks ||
            string.IsNullOrWhiteSpace(signature) ||
            !options.Value.WebhookSecrets.TryGetValue(ProviderName, out string? secret) ||
            string.IsNullOrWhiteSpace(secret) ||
            secret.Length < 32)
        {
            return false;
        }

        string supplied = signature.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase)
            ? signature["sha256=".Length..]
            : signature;
        if (supplied.Length != 64)
        {
            return false;
        }

        byte[] expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), payload);
        byte[] actual;
        try
        {
            actual = Convert.FromHexString(supplied);
        }
        catch (FormatException)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    public Task<GatewayRefundResult> RefundAsync(
        string? providerReferenceId,
        decimal amount,
        string currencyCode,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string reference = $"dev-refund-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(idempotencyKey)))[..24].ToLowerInvariant()}";
        return Task.FromResult(new GatewayRefundResult(reference, RefundStatus.Pending));
    }
}

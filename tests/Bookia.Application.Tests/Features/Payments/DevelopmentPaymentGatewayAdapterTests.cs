using System.Security.Cryptography;
using System.Text;
using Bookia.Application.Configuration;
using Bookia.Domain.Enums;
using Bookia.Infrastructure.Features.Payments;
using Microsoft.Extensions.Options;

namespace Bookia.Application.Tests.Features.Payments;

public sealed class DevelopmentPaymentGatewayAdapterTests
{
    [Fact]
    public void WebhookSignature_UsesExactBodyAndConstantTimeComparableHmac()
    {
        const string secret = "unit-test-webhook-secret-long-enough-32";
        byte[] body = Encoding.UTF8.GetBytes("{\"eventId\":\"evt-1\"}");
        byte[] hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body);
        string signature = $"sha256={Convert.ToHexString(hash).ToLowerInvariant()}";
        var adapter = CreateAdapter(enabled: true, secret);

        Assert.True(adapter.VerifyWebhookSignature(body, signature));
        Assert.False(adapter.VerifyWebhookSignature(
            Encoding.UTF8.GetBytes("{\"eventId\":\"evt-2\"}"),
            signature));
        Assert.False(adapter.VerifyWebhookSignature(body, "sha256=not-hex"));
    }

    [Fact]
    public void DevelopmentCheckout_IsDisabledUnlessExplicitlyEnabled()
    {
        var adapter = CreateAdapter(enabled: false, "unit-test-webhook-secret-long-enough-32");

        Assert.False(adapter.CanInitiate(PaymentMethodType.BankCard));
        Assert.False(adapter.SupportsWebhooks);
        Assert.False(adapter.VerifyWebhookSignature([], "sha256=0000000000000000000000000000000000000000000000000000000000000000"));
    }

    [Fact]
    public void WebhookSignature_RejectsShortConfiguredSecrets()
    {
        var adapter = CreateAdapter(enabled: true, "short");

        Assert.False(adapter.VerifyWebhookSignature(
            Encoding.UTF8.GetBytes("payload"),
            "sha256=0000000000000000000000000000000000000000000000000000000000000000"));
    }

    private static DevelopmentPaymentGatewayAdapter CreateAdapter(bool enabled, string secret) =>
        new(Options.Create(new PaymentOptions
        {
            EnableDevelopmentProvider = enabled,
            WebhookSecrets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["development"] = secret
            }
        }));
}

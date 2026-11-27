using Serilog.Core;
using Serilog.Events;

namespace Bookia.Api.Logging;

/// <summary>
/// Redacts sensitive fields (passwords, tokens, secrets, OTPs, payment credentials) from structured logs.
/// </summary>
public sealed class SensitiveDataRedactingEnricher : ILogEventEnricher
{
    private static readonly string[] SensitiveKeywords =
    [
        "password",
        "secret",
        "token",
        "otp",
        "signingkey",
        "authorization",
        "apikey",
        "cardnumber",
        "cvv",
        "connectionstring"
    ];

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        var keys = logEvent.Properties.Keys.ToList();
        foreach (string key in keys)
        {
            if (IsSensitiveKey(key))
            {
                logEvent.AddOrUpdateProperty(propertyFactory.CreateProperty(key, "***REDACTED***"));
            }
        }
    }

    private static bool IsSensitiveKey(string key) =>
        SensitiveKeywords.Any(keyword => key.Contains(keyword, StringComparison.OrdinalIgnoreCase));
}

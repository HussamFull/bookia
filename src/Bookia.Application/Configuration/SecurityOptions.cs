namespace Bookia.Application.Configuration;

/// <summary>
/// CORS allow-list configuration for browser-based clients (e.g. Flutter Web or Admin Portal).
/// </summary>
public sealed class CorsOptions
{
    public const string SectionName = "Cors";

    public string[] AllowedOrigins { get; init; } = [];
}

/// <summary>
/// API rate limiting configuration.
/// </summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public int PermitLimit { get; init; } = 120;

    public int WindowSeconds { get; init; } = 60;

    public int AuthPermitLimit { get; init; } = 15;

    public int AuthWindowSeconds { get; init; } = 60;
}

using System.ComponentModel.DataAnnotations;

namespace Bookia.Application.Configuration;

/// <summary>
/// SQL Server database connection and resiliency settings.
/// </summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    [Range(5, 300)]
    public int CommandTimeoutSeconds { get; init; } = 30;

    [Range(0, 10)]
    public int MaxRetryCount { get; init; } = 3;

    [Range(1, 60)]
    public int MaxRetryDelaySeconds { get; init; } = 10;

    public bool EnableSensitiveDataLogging { get; init; }
}

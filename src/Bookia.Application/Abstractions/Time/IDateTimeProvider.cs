namespace Bookia.Application.Abstractions.Time;

/// <summary>
/// Provides the current UTC timestamp for deterministic testing and auditing.
/// </summary>
public interface IDateTimeProvider
{
    /// <summary>
    /// Gets the current UTC date and time.
    /// </summary>
    DateTimeOffset UtcNow { get; }
}

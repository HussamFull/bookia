namespace Bookia.Domain.Common;

/// <summary>
/// Represents a domain event raised by an entity or aggregate root.
/// </summary>
public interface IDomainEvent
{
    /// <summary>
    /// Gets the unique identifier of the domain event.
    /// </summary>
    Guid EventId { get; }

    /// <summary>
    /// Gets the UTC timestamp when the domain event occurred.
    /// </summary>
    DateTimeOffset OccurredAtUtc { get; }
}

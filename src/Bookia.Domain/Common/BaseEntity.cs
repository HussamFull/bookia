namespace Bookia.Domain.Common;

/// <summary>
/// Base type for all persisted domain entities using version-7 GUID identifiers.
/// </summary>
public abstract class BaseEntity
{
    private readonly List<IDomainEvent> _domainEvents = [];

    /// <summary>
    /// Initializes a new entity with a time-ordered <see cref="Guid"/>.
    /// </summary>
    protected BaseEntity() => Id = Guid.CreateVersion7();

    /// <summary>
    /// Initializes an entity with an explicit identifier (used for seeding or reconstitution).
    /// </summary>
    protected BaseEntity(Guid id)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Entity identifier cannot be empty.", nameof(id));
        }

        Id = id;
    }

    /// <summary>
    /// Gets the unique identifier of the entity.
    /// </summary>
    public Guid Id { get; protected set; }

    /// <summary>
    /// Gets the domain events queued on this entity.
    /// </summary>
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    /// <summary>
    /// Queues a domain event to be dispatched after persistence.
    /// </summary>
    protected void AddDomainEvent(IDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        _domainEvents.Add(domainEvent);
    }

    /// <summary>
    /// Clears all queued domain events.
    /// </summary>
    public void ClearDomainEvents() => _domainEvents.Clear();
}

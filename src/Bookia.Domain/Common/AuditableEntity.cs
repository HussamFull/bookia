namespace Bookia.Domain.Common;

/// <summary>
/// Base entity with UTC creation and modification audit metadata.
/// </summary>
public abstract class AuditableEntity : BaseEntity
{
    protected AuditableEntity()
    {
    }

    protected AuditableEntity(Guid id) : base(id)
    {
    }

    /// <summary>
    /// Gets the UTC timestamp when this entity was created.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; protected set; }

    /// <summary>
    /// Gets the UTC timestamp when this entity was last updated.
    /// </summary>
    public DateTimeOffset? UpdatedAtUtc { get; protected set; }

    /// <summary>
    /// Gets the identifier of the actor that created this entity.
    /// </summary>
    public string? CreatedBy { get; protected set; }

    /// <summary>
    /// Gets the identifier of the actor that last updated this entity.
    /// </summary>
    public string? UpdatedBy { get; protected set; }

    /// <summary>
    /// Sets creation audit timestamps in UTC.
    /// </summary>
    public void MarkCreated(DateTimeOffset utcNow, string? actor = null)
    {
        CreatedAtUtc = utcNow.ToUniversalTime();
        CreatedBy = actor;
    }

    /// <summary>
    /// Sets modification audit timestamps in UTC.
    /// </summary>
    public void MarkUpdated(DateTimeOffset utcNow, string? actor = null)
    {
        UpdatedAtUtc = utcNow.ToUniversalTime();
        UpdatedBy = actor;
    }
}

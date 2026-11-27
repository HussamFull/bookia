using Bookia.Domain.Common;

namespace Bookia.Domain.Tests.Common;

public sealed class BaseEntityTests
{
    private sealed record TestDomainEvent(Guid EventId, DateTimeOffset OccurredAtUtc) : IDomainEvent;

    private sealed class TestAuditableEntity : AuditableEntity
    {
        public TestAuditableEntity()
        {
        }

        public TestAuditableEntity(Guid id) : base(id)
        {
        }

        public void Raise(IDomainEvent domainEvent) => AddDomainEvent(domainEvent);
    }

    [Fact]
    public void NewEntity_GeneratesNonEmptyVersion7Guid()
    {
        var entity = new TestAuditableEntity();

        Assert.NotEqual(Guid.Empty, entity.Id);
        Assert.Equal(7, entity.Id.Version);
    }

    [Fact]
    public void ExplicitEmptyGuid_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new TestAuditableEntity(Guid.Empty));
    }

    [Fact]
    public void AuditableTimestamps_AreNormalizedToUtc()
    {
        var entity = new TestAuditableEntity();
        var localCreated = new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.FromHours(2));
        var localUpdated = new DateTimeOffset(2026, 11, 27, 13, 0, 0, TimeSpan.FromHours(2));

        entity.MarkCreated(localCreated, "admin-1");
        entity.MarkUpdated(localUpdated, "admin-2");

        Assert.Equal(TimeSpan.Zero, entity.CreatedAtUtc.Offset);
        Assert.Equal(new DateTimeOffset(2026, 11, 27, 10, 0, 0, TimeSpan.Zero), entity.CreatedAtUtc);
        Assert.Equal("admin-1", entity.CreatedBy);
        Assert.Equal(new DateTimeOffset(2026, 11, 27, 11, 0, 0, TimeSpan.Zero), entity.UpdatedAtUtc);
        Assert.Equal("admin-2", entity.UpdatedBy);
    }

    [Fact]
    public void DomainEvents_CanBeQueuedAndCleared()
    {
        var entity = new TestAuditableEntity();
        var evt = new TestDomainEvent(Guid.NewGuid(), DateTimeOffset.UtcNow);

        entity.Raise(evt);

        Assert.Single(entity.DomainEvents);

        entity.ClearDomainEvents();

        Assert.Empty(entity.DomainEvents);
    }
}

using Bookia.Application.Abstractions.Time;
using Bookia.Domain.Common;
using Bookia.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Bookia.Infrastructure.Persistence.Interceptors;

public sealed class AuditableEntityInterceptor(IDateTimeProvider dateTimeProvider) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        UpdateAuditFields(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        UpdateAuditFields(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void UpdateAuditFields(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var now = dateTimeProvider.UtcNow.ToUniversalTime();
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity is AuditableEntity entity)
                {
                    entity.MarkCreated(now);
                }
                else if (entry.Entity is ApplicationUser)
                {
                    entry.Property(nameof(ApplicationUser.CreatedAtUtc)).CurrentValue = now;
                }
            }
            else if (entry.State == EntityState.Modified)
            {
                if (entry.Entity is AuditableEntity entity)
                {
                    entity.MarkUpdated(now);
                }
                else if (entry.Entity is ApplicationUser)
                {
                    entry.Property(nameof(ApplicationUser.UpdatedAtUtc)).CurrentValue = now;
                }
            }
        }
    }
}

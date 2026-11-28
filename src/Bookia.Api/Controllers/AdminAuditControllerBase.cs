using System.Security.Claims;
using System.Text.Json;
using Bookia.Domain.Entities;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;

namespace Bookia.Api.Controllers;

public abstract class AdminAuditControllerBase(BookiaDbContext dbContext) : ControllerBase
{
    private static readonly JsonSerializerOptions AuditJsonOptions = new(JsonSerializerDefaults.Web);

    protected Guid GetActorUserId()
    {
        string? value = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out Guid userId)
            ? userId
            : throw new UnauthorizedException("Auth.InvalidAccessToken");
    }

    protected void AddAudit(
        Guid actorUserId,
        string action,
        string entityType,
        string entityId,
        object? before,
        object? after)
    {
        dbContext.AuditLogs.Add(new AuditLog
        {
            ActorId = actorUserId.ToString(),
            ActorUserId = actorUserId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            BeforeJson = before is null ? null : JsonSerializer.Serialize(before, AuditJsonOptions),
            AfterJson = after is null ? null : JsonSerializer.Serialize(after, AuditJsonOptions),
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            CorrelationId = HttpContext.TraceIdentifier,
            RedactedChangeSummary = $"{action} {entityType} {entityId}",
            OccurredAtUtc = DateTimeOffset.UtcNow
        });
    }
}

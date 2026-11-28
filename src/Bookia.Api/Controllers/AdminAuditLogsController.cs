using Bookia.Api.Extensions;
using Bookia.Application.Common.Models;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Api.Controllers;

[ApiController]
[Authorize(Policy = SecurityExtensions.SuperAdminPolicyName)]
[Route("api/v1/admin/audit-logs")]
[Produces("application/json")]
[Tags("Admin audit logs")]
public sealed class AdminAuditLogsController(BookiaDbContext dbContext) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<AdminAuditLogResponse>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminAuditLogResponse>>>> Get(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? actorUserId = null,
        [FromQuery] string? action = null,
        [FromQuery] string? entityType = null,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            throw new Bookia.Domain.Exceptions.DomainValidationException(
                "page",
                "Page must be positive and page size must be between 1 and 100.",
                "Validation.InvalidPagination");
        }

        var logs = dbContext.AuditLogs.AsNoTracking();
        if (actorUserId.HasValue)
        {
            logs = logs.Where(log => log.ActorUserId == actorUserId.Value);
        }

        if (!string.IsNullOrWhiteSpace(action))
        {
            logs = logs.Where(log => log.Action == action);
        }

        if (!string.IsNullOrWhiteSpace(entityType))
        {
            logs = logs.Where(log => log.EntityType == entityType);
        }

        int total = await logs.CountAsync(cancellationToken);
        var items = await logs.OrderByDescending(log => log.OccurredAtUtc)
            .ThenByDescending(log => log.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(log => new AdminAuditLogResponse(
                log.Id,
                log.ActorUserId,
                log.Action,
                log.EntityType,
                log.EntityId,
                log.BeforeJson,
                log.AfterJson,
                log.IpAddress,
                log.CorrelationId,
                log.OccurredAtUtc))
            .ToListAsync(cancellationToken);

        return Ok(ApiResponse<PagedResult<AdminAuditLogResponse>>.Ok(
            PagedResult<AdminAuditLogResponse>.Create(items, page, pageSize, total),
            traceId: HttpContext.TraceIdentifier));
    }
}

public sealed record AdminAuditLogResponse(
    Guid Id,
    Guid? ActorUserId,
    string Action,
    string EntityType,
    string EntityId,
    string? BeforeJson,
    string? AfterJson,
    string? IpAddress,
    string? CorrelationId,
    DateTimeOffset OccurredAtUtc);

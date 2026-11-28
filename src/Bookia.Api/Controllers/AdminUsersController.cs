using System.ComponentModel.DataAnnotations;
using Bookia.Api.Extensions;
using Bookia.Application.Common.Models;
using Bookia.Domain.Entities;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Api.Controllers;

[ApiController]
[Authorize(Policy = SecurityExtensions.AdminPolicyName)]
[Route("api/v1/admin/users")]
[Produces("application/json")]
[Tags("Admin users")]
public sealed class AdminUsersController : AdminAuditControllerBase
{
    private readonly BookiaDbContext _dbContext;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole<Guid>> _roleManager;

    public AdminUsersController(
        BookiaDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole<Guid>> roleManager) : base(dbContext)
    {
        _dbContext = dbContext;
        _userManager = userManager;
        _roleManager = roleManager;
    }

    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<AdminUserResponse>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminUserResponse>>>> Get(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        CancellationToken cancellationToken = default)
    {
        ValidatePage(page, pageSize);
        if (search?.Length > 200)
        {
            throw new DomainValidationException("search", "Search cannot exceed 200 characters.", "Users.SearchInvalid");
        }

        var users = _dbContext.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            string term = search.Trim();
            users = users.Where(user =>
                user.Email!.Contains(term) || user.FullName.Contains(term));
        }

        int total = await users.CountAsync(cancellationToken);
        var rows = await users.OrderByDescending(user => user.CreatedAtUtc)
            .ThenBy(user => user.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(user => new
            {
                user.Id,
                user.Email,
                user.FullName,
                user.IsActive,
                user.CreatedAtUtc
            })
            .ToListAsync(cancellationToken);
        var items = new List<AdminUserResponse>(rows.Count);
        foreach (var user in rows)
        {
            items.Add(new AdminUserResponse(
                user.Id,
                user.Email ?? string.Empty,
                user.FullName,
                user.IsActive,
                (await _userManager.GetRolesAsync(new ApplicationUser { Id = user.Id })).ToArray(),
                user.CreatedAtUtc));
        }

        return Ok(ApiResponse<PagedResult<AdminUserResponse>>.Ok(
            PagedResult<AdminUserResponse>.Create(items, page, pageSize, total),
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ApiResponse<AdminUserResponse>>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var user = await _dbContext.Users.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("User", id);
        var roles = await _userManager.GetRolesAsync(new ApplicationUser { Id = user.Id });
        return Ok(ApiResponse<AdminUserResponse>.Ok(
            new AdminUserResponse(user.Id, user.Email ?? string.Empty, user.FullName, user.IsActive, roles.ToArray(), user.CreatedAtUtc),
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPut("{id:guid}/status")]
    [ProducesResponseType(typeof(ApiResponse<AdminUserResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<AdminUserResponse>>> UpdateStatus(
        Guid id,
        AdminUpdateUserStatusRequest request,
        CancellationToken cancellationToken)
    {
        var user = await _dbContext.Users.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("User", id);
        Guid actorId = GetActorUserId();
        if (actorId == user.Id && !request.IsActive)
        {
            throw new ConflictException("Users.CannotDisableSelf", "You cannot disable your own account.");
        }

        var roles = await _userManager.GetRolesAsync(user);
        if (roles.Contains("SuperAdmin", StringComparer.Ordinal) &&
            !User.IsInRole("SuperAdmin"))
        {
            throw new ForbiddenException("Users.SuperAdminProtected", "Only a SuperAdmin can change another SuperAdmin account.");
        }

        bool before = user.IsActive;
        user.IsActive = request.IsActive;
        AddAudit(actorId, "User.StatusChanged", nameof(ApplicationUser), user.Id.ToString(),
            new { IsActive = before }, new { IsActive = user.IsActive });
        _dbContext.Entry(user).Property(item => item.IsActive).IsModified = true;
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Ok(ApiResponse<AdminUserResponse>.Ok(
            new AdminUserResponse(
                user.Id,
                user.Email ?? string.Empty,
                user.FullName,
                user.IsActive,
                roles.ToArray(),
                user.CreatedAtUtc),
            "User status updated.",
            HttpContext.TraceIdentifier));
    }

    [HttpPut("{id:guid}/roles")]
    [Authorize(Policy = SecurityExtensions.SuperAdminPolicyName)]
    [ProducesResponseType(typeof(ApiResponse<AdminUserResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<AdminUserResponse>>> UpdateRoles(
        Guid id,
        AdminUpdateUserRolesRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Roles is null ||
            request.Roles.Count == 0 ||
            request.Roles.Count > 10 ||
            request.Roles.Distinct(StringComparer.Ordinal).Count() != request.Roles.Count)
        {
            throw new DomainValidationException("roles", "Provide a non-empty list of unique roles.", "Users.RolesInvalid");
        }

        var user = await _userManager.FindByIdAsync(id.ToString())
            ?? throw new NotFoundException("User", id);
        var requestedRoles = request.Roles.Select(role => role.Trim()).ToArray();
        foreach (string role in requestedRoles)
        {
            if (!await _roleManager.RoleExistsAsync(role))
            {
                throw new DomainValidationException("roles", $"Role '{role}' does not exist.", "Users.RoleNotFound");
            }
        }

        var oldRoles = await _userManager.GetRolesAsync(user);
        Guid actorId = GetActorUserId();
        AddAudit(actorId, "User.RolesChanged", nameof(ApplicationUser), user.Id.ToString(),
            new { Roles = oldRoles.Order(StringComparer.Ordinal).ToArray() },
            new { Roles = requestedRoles.Order(StringComparer.Ordinal).ToArray() });

        var rolesToRemove = oldRoles.Except(requestedRoles, StringComparer.Ordinal).ToArray();
        var rolesToAdd = requestedRoles.Except(oldRoles, StringComparer.Ordinal).ToArray();
        if (rolesToRemove.Length > 0)
        {
            var result = await _userManager.RemoveFromRolesAsync(user, rolesToRemove);
            EnsureIdentitySuccess(result);
        }

        if (rolesToAdd.Length > 0)
        {
            var result = await _userManager.AddToRolesAsync(user, rolesToAdd);
            EnsureIdentitySuccess(result);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        var updatedRoles = await _userManager.GetRolesAsync(user);
        return Ok(ApiResponse<AdminUserResponse>.Ok(
            new AdminUserResponse(user.Id, user.Email ?? string.Empty, user.FullName, user.IsActive, updatedRoles.ToArray(), user.CreatedAtUtc),
            "User roles updated.",
            HttpContext.TraceIdentifier));
    }

    private static void EnsureIdentitySuccess(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new ConflictException(
                "Users.RoleUpdateFailed",
                string.Join("; ", result.Errors.Select(error => $"{error.Code}: {error.Description}")));
        }
    }

    private static void ValidatePage(int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            throw new DomainValidationException("page", "Page must be positive and page size must be between 1 and 100.", "Validation.InvalidPagination");
        }
    }
}

public sealed record AdminUserResponse(
    Guid Id,
    string Email,
    string FullName,
    bool IsActive,
    IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAtUtc);

public sealed record AdminUpdateUserStatusRequest(bool IsActive);

public sealed record AdminUpdateUserRolesRequest([Required, MinLength(1), MaxLength(10)] IReadOnlyList<string> Roles);

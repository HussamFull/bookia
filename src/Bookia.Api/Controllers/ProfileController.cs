using System.Security.Claims;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Profile;
using Bookia.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookia.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/profile")]
[Produces("application/json")]
[Tags("Profile")]
public sealed class ProfileController(IProfileService profileService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<UserProfileResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<UserProfileResponse>>> Get(CancellationToken cancellationToken)
    {
        var profile = await profileService.GetProfileAsync(GetAuthenticatedUserId(), cancellationToken);
        return Ok(ApiResponse<UserProfileResponse>.Ok(profile, traceId: HttpContext.TraceIdentifier));
    }

    [HttpPut]
    [ProducesResponseType(typeof(ApiResponse<UserProfileResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<UserProfileResponse>>> Update(
        UpdateProfileRequest request,
        CancellationToken cancellationToken)
    {
        var profile = await profileService.UpdateProfileAsync(
            GetAuthenticatedUserId(),
            request,
            cancellationToken);
        return Ok(ApiResponse<UserProfileResponse>.Ok(profile, "Profile updated.", HttpContext.TraceIdentifier));
    }

    [HttpPut("password")]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<object?>>> ChangePassword(
        ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        await profileService.ChangePasswordAsync(
            GetAuthenticatedUserId(),
            request,
            cancellationToken);
        return Ok(ApiResponse.Ok(
            "Password changed. Other refresh-token sessions have been revoked.",
            HttpContext.TraceIdentifier));
    }

    [HttpPost("avatar")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(ApiResponse<AvatarUploadResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<AvatarUploadResponse>>> UploadAvatar(
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (file is null)
        {
            return BadRequest(ApiResponse<AvatarUploadResponse>.Fail(
                "A file is required.",
                [new ErrorDetail("Validation.Required", "file", "A file is required.")],
                HttpContext.TraceIdentifier));
        }

        await using var content = file.OpenReadStream();
        var result = await profileService.UploadAvatarAsync(
            GetAuthenticatedUserId(),
            content,
            file.ContentType,
            file.Length,
            cancellationToken);
        return Ok(ApiResponse<AvatarUploadResponse>.Ok(
            result,
            "Profile avatar updated.",
            HttpContext.TraceIdentifier));
    }

    private Guid GetAuthenticatedUserId()
    {
        var subject = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(subject, out var userId))
        {
            return userId;
        }

        throw new UnauthorizedException("Auth.InvalidAccessToken");
    }
}

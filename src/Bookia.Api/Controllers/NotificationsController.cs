using System.Security.Claims;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Notifications;
using Bookia.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookia.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/notifications")]
[Produces("application/json")]
[Tags("Notifications")]
public sealed class NotificationsController(INotificationService notificationService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<NotificationListResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<NotificationListResponse>>> Get(
        [FromQuery] NotificationQuery query,
        CancellationToken cancellationToken)
    {
        var result = await notificationService.GetAsync(GetUserId(), query, cancellationToken);
        return Ok(ApiResponse<NotificationListResponse>.Ok(result, traceId: HttpContext.TraceIdentifier));
    }

    [HttpPut("{id:guid}/read")]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<object?>>> MarkRead(Guid id, CancellationToken cancellationToken)
    {
        if (!await notificationService.MarkReadAsync(GetUserId(), id, cancellationToken))
        {
            return NotFound(ApiResponse.Fail(
                "The notification was not found.",
                [new ErrorDetail("Notifications.NotFound", "id", "The notification was not found.")],
                HttpContext.TraceIdentifier));
        }

        return Ok(ApiResponse.Ok("Notification marked as read.", HttpContext.TraceIdentifier));
    }

    [HttpPut("read-all")]
    [ProducesResponseType(typeof(ApiResponse<MarkNotificationsReadResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<MarkNotificationsReadResponse>>> MarkAllRead(
        CancellationToken cancellationToken)
    {
        int updatedCount = await notificationService.MarkAllReadAsync(GetUserId(), cancellationToken);
        return Ok(ApiResponse<MarkNotificationsReadResponse>.Ok(
            new MarkNotificationsReadResponse(updatedCount),
            "Notifications marked as read.",
            HttpContext.TraceIdentifier));
    }

    [HttpGet("preferences")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<NotificationPreferenceResponse>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<NotificationPreferenceResponse>>>> GetPreferences(
        CancellationToken cancellationToken)
    {
        var preferences = await notificationService.GetPreferencesAsync(GetUserId(), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<NotificationPreferenceResponse>>.Ok(
            preferences,
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPut("preferences")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<NotificationPreferenceResponse>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<NotificationPreferenceResponse>>>> UpdatePreferences(
        UpdateNotificationPreferencesRequest request,
        CancellationToken cancellationToken)
    {
        var preferences = await notificationService.UpdatePreferencesAsync(
            GetUserId(),
            request,
            cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<NotificationPreferenceResponse>>.Ok(
            preferences,
            "Notification preferences updated.",
            HttpContext.TraceIdentifier));
    }

    private Guid GetUserId()
    {
        var subject = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(subject, out var userId)
            ? userId
            : throw new UnauthorizedException("Auth.InvalidAccessToken");
    }
}

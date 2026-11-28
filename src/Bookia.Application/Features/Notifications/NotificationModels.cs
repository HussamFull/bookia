using System.ComponentModel.DataAnnotations;
using Bookia.Domain.Enums;

namespace Bookia.Application.Features.Notifications;

/// <summary>Notification displayed to its recipient.</summary>
public sealed record NotificationResponse(
    Guid Id,
    string Type,
    string Title,
    string Message,
    string? ImageKey,
    string? ReferenceType,
    Guid? ReferenceId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ReadAtUtc);

/// <summary>Paginated notifications and their unread count.</summary>
public sealed record NotificationListResponse(
    IReadOnlyList<NotificationResponse> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    int UnreadCount);

/// <summary>One notification channel preference.</summary>
public sealed record NotificationPreferenceResponse(
    NotificationChannel Channel,
    NotificationType Type,
    bool IsEnabled);

/// <summary>One preference supplied when replacing notification settings.</summary>
public sealed record NotificationPreferenceRequest(
    NotificationChannel Channel,
    NotificationType Type,
    bool IsEnabled);

/// <summary>Replaces all notification channel preferences.</summary>
public sealed record UpdateNotificationPreferencesRequest
{
    [Required]
    public required IReadOnlyList<NotificationPreferenceRequest> Preferences { get; init; }
}

/// <summary>Standard pagination values for notification queries.</summary>
public sealed record NotificationQuery
{
    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 20;
}

/// <summary>Result of marking notifications read.</summary>
public sealed record MarkNotificationsReadResponse(int UpdatedCount);

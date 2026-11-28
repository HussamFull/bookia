namespace Bookia.Application.Features.Notifications;

/// <summary>Owns notification retrieval, read state, and user preferences.</summary>
public interface INotificationService
{
    Task<NotificationListResponse> GetAsync(Guid userId, NotificationQuery query, CancellationToken cancellationToken);
    Task<bool> MarkReadAsync(Guid userId, Guid notificationId, CancellationToken cancellationToken);
    Task<int> MarkAllReadAsync(Guid userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<NotificationPreferenceResponse>> GetPreferencesAsync(Guid userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<NotificationPreferenceResponse>> UpdatePreferencesAsync(
        Guid userId,
        UpdateNotificationPreferencesRequest request,
        CancellationToken cancellationToken);
}

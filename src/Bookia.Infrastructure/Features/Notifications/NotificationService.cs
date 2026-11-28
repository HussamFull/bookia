using Bookia.Application.Abstractions.Time;
using Bookia.Application.Features.Notifications;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Infrastructure.Features.Notifications;

public sealed class NotificationService(BookiaDbContext dbContext, IDateTimeProvider dateTimeProvider)
    : INotificationService
{
    public async Task<NotificationListResponse> GetAsync(
        Guid userId,
        NotificationQuery query,
        CancellationToken cancellationToken)
    {
        ValidatePagination(query.Page, query.PageSize);
        var notifications = dbContext.Notifications.AsNoTracking()
            .Where(item => item.UserId == userId);
        int totalCount = await notifications.CountAsync(cancellationToken);
        int unreadCount = await notifications.CountAsync(item => item.ReadAtUtc == null, cancellationToken);
        var items = await notifications
            .OrderByDescending(item => item.CreatedAtUtc)
            .ThenByDescending(item => item.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(item => new NotificationResponse(
                item.Id,
                item.Type.ToString(),
                item.Title,
                item.Message,
                item.ImageKey,
                item.ReferenceType,
                item.ReferenceId,
                item.CreatedAtUtc,
                item.ReadAtUtc))
            .ToListAsync(cancellationToken);
        int totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)query.PageSize);
        return new NotificationListResponse(items, query.Page, query.PageSize, totalCount, totalPages, unreadCount);
    }

    public async Task<bool> MarkReadAsync(Guid userId, Guid notificationId, CancellationToken cancellationToken)
    {
        var notification = await dbContext.Notifications.SingleOrDefaultAsync(
            item => item.Id == notificationId && item.UserId == userId,
            cancellationToken);
        if (notification is null)
        {
            return false;
        }

        notification.ReadAtUtc ??= dateTimeProvider.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<int> MarkAllReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        DateTimeOffset readAtUtc = dateTimeProvider.UtcNow;
        return await dbContext.Notifications
            .Where(item => item.UserId == userId && item.ReadAtUtc == null)
            .ExecuteUpdateAsync(
                update => update.SetProperty(item => item.ReadAtUtc, readAtUtc),
                cancellationToken);
    }

    public async Task<IReadOnlyList<NotificationPreferenceResponse>> GetPreferencesAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var stored = await dbContext.NotificationPreferences.AsNoTracking()
            .Where(item => item.UserId == userId)
            .Select(item => new NotificationPreferenceResponse(item.Channel, item.Type, item.IsEnabled))
            .ToListAsync(cancellationToken);
        var overrides = stored.ToDictionary(item => (item.Channel, item.Type), item => item.IsEnabled);
        return SupportedChannels()
            .SelectMany(channel => Enum.GetValues<NotificationType>()
                .Select(type => new NotificationPreferenceResponse(
                    channel,
                    type,
                    overrides.GetValueOrDefault((channel, type), true))))
            .ToArray();
    }

    public async Task<IReadOnlyList<NotificationPreferenceResponse>> UpdatePreferencesAsync(
        Guid userId,
        UpdateNotificationPreferencesRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Preferences.Count > 100)
        {
            throw new DomainValidationException(
                "preferences",
                "At most 100 notification preferences may be submitted.",
                "Notifications.PreferencesLimit");
        }

        var supportedChannels = SupportedChannels().ToHashSet();
        if (request.Preferences.Any(item =>
                !supportedChannels.Contains(item.Channel) || !Enum.IsDefined(item.Type)) ||
            request.Preferences.Select(item => (item.Channel, item.Type)).Distinct().Count() != request.Preferences.Count)
        {
            throw new DomainValidationException(
                "preferences",
                "Preferences must contain unique supported channel and notification type pairs.",
                "Notifications.PreferencesInvalid");
        }

        var stored = await dbContext.NotificationPreferences
            .Where(item => item.UserId == userId)
            .ToListAsync(cancellationToken);
        foreach (var preference in request.Preferences)
        {
            var existing = stored.SingleOrDefault(item =>
                item.Channel == preference.Channel && item.Type == preference.Type);
            if (existing is null)
            {
                dbContext.NotificationPreferences.Add(new NotificationPreference
                {
                    UserId = userId,
                    Channel = preference.Channel,
                    Type = preference.Type,
                    IsEnabled = preference.IsEnabled
                });
            }
            else
            {
                existing.IsEnabled = preference.IsEnabled;
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return await GetPreferencesAsync(userId, cancellationToken);
    }

    private static NotificationChannel[] SupportedChannels() =>
        [NotificationChannel.InApp, NotificationChannel.Email];

    private static void ValidatePagination(int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            throw new DomainValidationException(
                "page",
                "Page must be positive and page size must be between 1 and 100.",
                "Validation.InvalidPagination");
        }
    }
}

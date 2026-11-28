using Bookia.Application.Features.Content;
using Bookia.Application.Abstractions.Time;
using Bookia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Infrastructure.Features.Content;

public sealed class ContentService(BookiaDbContext dbContext, IDateTimeProvider dateTimeProvider) : IContentService
{
    public async Task<ContentPageResponse?> GetPublishedPageAsync(
        string slug,
        string languageCode,
        CancellationToken cancellationToken)
    {
        string normalizedSlug = slug.Trim().ToLowerInvariant();
        string requestedLanguage = languageCode.Trim().ToLowerInvariant();
        DateTimeOffset now = dateTimeProvider.UtcNow;
        var pages = await dbContext.ContentPages.AsNoTracking()
            .Where(item => item.Slug == normalizedSlug &&
                item.IsActive &&
                item.PublishedAtUtc != null &&
                item.PublishedAtUtc <= now &&
                (item.LanguageCode == requestedLanguage || item.LanguageCode == "en"))
            .OrderByDescending(item => item.Version)
            .Select(item => new ContentPageResponse(
                item.Slug,
                item.LanguageCode,
                item.Title,
                item.Body,
                item.Version,
                item.PublishedAtUtc))
            .ToListAsync(cancellationToken);

        return pages.FirstOrDefault(item => item.LanguageCode == requestedLanguage)
            ?? pages.FirstOrDefault(item => item.LanguageCode == "en");
    }
}

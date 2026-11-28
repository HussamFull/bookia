namespace Bookia.Application.Features.Content;

/// <summary>Retrieves published localized content pages.</summary>
public interface IContentService
{
    Task<ContentPageResponse?> GetPublishedPageAsync(
        string slug,
        string languageCode,
        CancellationToken cancellationToken);
}

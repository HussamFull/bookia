namespace Bookia.Application.Features.Content;

/// <summary>Published localized content page.</summary>
public sealed record ContentPageResponse(
    string Slug,
    string LanguageCode,
    string Title,
    string Body,
    int Version,
    DateTimeOffset? PublishedAtUtc);

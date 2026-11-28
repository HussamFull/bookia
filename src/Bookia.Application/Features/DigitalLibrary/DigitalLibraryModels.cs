namespace Bookia.Application.Features.DigitalLibrary;

/// <summary>A digital book entitlement available to the authenticated customer.</summary>
public sealed record DigitalLibraryItemResponse(
    Guid EntitlementId,
    Guid BookVariantId,
    string Title,
    string Format,
    DateTimeOffset PurchasedAtUtc,
    int DownloadCount,
    int? MaximumDownloads);

/// <summary>Private digital file and safe download metadata for an authorized entitlement.</summary>
public sealed record DigitalDownloadFile(
    Stream Content,
    string ContentType,
    string FileName);

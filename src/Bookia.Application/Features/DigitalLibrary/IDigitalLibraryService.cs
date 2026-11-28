namespace Bookia.Application.Features.DigitalLibrary;

/// <summary>Lists digital entitlements and streams files only to their owners.</summary>
public interface IDigitalLibraryService
{
    Task<IReadOnlyList<DigitalLibraryItemResponse>> GetLibraryAsync(
        Guid userId,
        string? languageCode,
        CancellationToken cancellationToken);

    Task<DigitalDownloadFile> DownloadAsync(
        Guid userId,
        Guid entitlementId,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken);
}

namespace Bookia.Application.Abstractions.Storage;

public sealed record StoredPrivateBookAsset(string StorageKey, long SizeBytes, string Checksum);

/// <summary>Reads private digital book assets and creates deterministic sample files for development seeding.</summary>
public interface IPrivateBookStorage
{
    /// <summary>Opens a private digital asset by its storage key.</summary>
    Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken);

    /// <summary>Creates a minimal valid sample asset if the storage key does not exist.</summary>
    Task EnsureSampleAssetAsync(string storageKey, string fileFormat, CancellationToken cancellationToken);

    Task<StoredPrivateBookAsset> StoreAsync(
        Guid bookVariantId,
        string fileExtension,
        Stream content,
        long maximumSizeBytes,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException("Private digital asset uploads are not supported by this storage provider.");

    Task DeleteAsync(string storageKey, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Private digital asset deletion is not supported by this storage provider.");
}

using Bookia.Application.Abstractions.Storage;
using Bookia.Application.Configuration;
using Bookia.Domain.Exceptions;
using Microsoft.Extensions.Options;

namespace Bookia.Infrastructure.Storage;

public sealed class LocalBookImageStorage(IOptions<StorageOptions> options) : IBookImageStorage
{
    private static readonly IReadOnlyDictionary<string, string> Extensions = new Dictionary<string, string>(
        StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp"
    };

    private readonly string _publicRoot = Path.GetFullPath(options.Value.PublicRootPath);

    public async Task<string> SaveAsync(Stream content, string contentType, CancellationToken cancellationToken)
    {
        EnsureProvider();
        if (!Extensions.TryGetValue(contentType, out var extension))
        {
            throw new ArgumentException("The image content type is not supported.", nameof(contentType));
        }

        string key = $"book-images/{Guid.CreateVersion7():N}{extension}";
        string path = ResolvePath(key);
        string temporaryPath = path + ".upload";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            await using (var output = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                useAsync: true))
            {
                await content.CopyToAsync(output, cancellationToken);
                if (output.Length == 0)
                {
                    throw new InvalidOperationException("The uploaded book image is empty.");
                }
            }

            File.Move(temporaryPath, path);
            return key;
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureProvider();
        string path = ResolvePath(storageKey);
        if (!File.Exists(path))
        {
            throw new NotFoundException("Book image", storageKey);
        }

        Stream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureProvider();
        string path = ResolvePath(storageKey);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private void EnsureProvider()
    {
        if (!options.Value.Provider.Equals("LocalPrivate", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Book image storage provider '{options.Value.Provider}' is not supported.");
        }
    }

    private string ResolvePath(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey) ||
            storageKey.StartsWith('/') ||
            storageKey.StartsWith('\\') ||
            Path.IsPathRooted(storageKey))
        {
            throw new ArgumentException("The book image storage key is invalid.", nameof(storageKey));
        }

        string[] segments = storageKey.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length != 2 || segments[0] != "book-images" ||
            segments.Any(segment => segment is "." or ".."))
        {
            throw new ArgumentException("The book image storage key is invalid.", nameof(storageKey));
        }

        string path = Path.GetFullPath(Path.Combine([_publicRoot, .. segments]));
        string rootWithSeparator = _publicRoot.EndsWith(Path.DirectorySeparatorChar)
            ? _publicRoot
            : _publicRoot + Path.DirectorySeparatorChar;
        if (!path.StartsWith(rootWithSeparator, OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal))
        {
            throw new ArgumentException("The book image storage key is invalid.", nameof(storageKey));
        }

        return path;
    }
}

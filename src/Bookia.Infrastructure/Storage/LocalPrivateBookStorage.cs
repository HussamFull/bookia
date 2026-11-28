using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Bookia.Application.Abstractions.Storage;
using Bookia.Application.Configuration;
using Bookia.Domain.Exceptions;
using Microsoft.Extensions.Options;

namespace Bookia.Infrastructure.Storage;

public sealed class LocalPrivateBookStorage(IOptions<StorageOptions> options) : IPrivateBookStorage
{
    private readonly string _privateRoot = Path.GetFullPath(options.Value.PrivateRootPath);
    private static readonly IReadOnlyDictionary<string, string> DigitalExtensions =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".pdf"] = "PDF",
            [".epub"] = "EPUB"
        };

    public Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureProvider();
        string path = ResolvePath(storageKey);
        if (!File.Exists(path))
        {
            throw new NotFoundException("Digital asset", storageKey);
        }

        Stream stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);
        return Task.FromResult(stream);
    }

    public async Task EnsureSampleAssetAsync(
        string storageKey,
        string fileFormat,
        CancellationToken cancellationToken)
    {
        EnsureProvider();
        string path = ResolvePath(storageKey);
        if (File.Exists(path))
        {
            return;
        }

        byte[] content = fileFormat.ToUpperInvariant() switch
        {
            "PDF" => CreateSamplePdf(),
            "EPUB" => CreateSampleEpub(),
            _ => throw new InvalidOperationException($"Sample file format '{fileFormat}' is not supported.")
        };
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            await File.WriteAllBytesAsync(path, content, cancellationToken);
        }
        catch (IOException) when (File.Exists(path))
        {
            // Another application instance created the same deterministic seed asset.
        }
    }

    public async Task<StoredPrivateBookAsset> StoreAsync(
        Guid bookVariantId,
        string fileExtension,
        Stream content,
        long maximumSizeBytes,
        CancellationToken cancellationToken)
    {
        EnsureProvider();
        if (bookVariantId == Guid.Empty || !DigitalExtensions.TryGetValue(fileExtension, out _))
        {
            throw new ArgumentException("The digital book asset details are invalid.", nameof(fileExtension));
        }

        string storageKey = $"books/{bookVariantId:N}/{Guid.CreateVersion7():N}{fileExtension.ToLowerInvariant()}";
        string targetPath = ResolvePath(storageKey);
        string temporaryPath = targetPath + ".upload";
        Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
        long size = 0;
        using var checksum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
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
                byte[] buffer = new byte[81920];
                int read;
                while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    size += read;
                    if (size > maximumSizeBytes)
                    {
                        throw new InvalidOperationException("The uploaded digital book exceeds the configured size limit.");
                    }

                    checksum.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
            }

            if (size == 0)
            {
                throw new InvalidOperationException("The uploaded digital book is empty.");
            }

            File.Move(temporaryPath, targetPath);
            return new StoredPrivateBookAsset(
                storageKey,
                size,
                Convert.ToHexString(checksum.GetHashAndReset()).ToLowerInvariant());
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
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
            throw new InvalidOperationException(
                $"Digital book storage provider '{options.Value.Provider}' is not supported by this service.");
        }
    }

    private string ResolvePath(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey) ||
            storageKey.StartsWith('/') ||
            storageKey.StartsWith('\\') ||
            Path.IsPathRooted(storageKey))
        {
            throw new ArgumentException("The digital asset storage key is invalid.", nameof(storageKey));
        }

        string[] segments = storageKey.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || segments.Any(segment => segment is "." or ".."))
        {
            throw new ArgumentException("The digital asset storage key is invalid.", nameof(storageKey));
        }

        string path = Path.GetFullPath(Path.Combine([_privateRoot, .. segments]));
        string rootWithSeparator = _privateRoot.EndsWith(Path.DirectorySeparatorChar)
            ? _privateRoot
            : _privateRoot + Path.DirectorySeparatorChar;
        if (!path.StartsWith(rootWithSeparator, OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal))
        {
            throw new ArgumentException("The digital asset storage key is invalid.", nameof(storageKey));
        }

        return path;
    }

    private static byte[] CreateSamplePdf()
    {
        const string content = "BT /F1 18 Tf 72 720 Td (Bookia sample digital book) Tj ET";
        using var output = new MemoryStream();
        var offsets = new List<long> { 0 };
        void Write(string value) => output.Write(Encoding.ASCII.GetBytes(value));
        void WriteObject(int number, string value)
        {
            offsets.Add(output.Position);
            Write($"{number} 0 obj\n{value}\nendobj\n");
        }

        Write("%PDF-1.4\n");
        WriteObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        WriteObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        WriteObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>");
        WriteObject(4, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        offsets.Add(output.Position);
        Write($"5 0 obj\n<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}\nendstream\nendobj\n");
        long xrefOffset = output.Position;
        Write("xref\n0 6\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Count; index++)
        {
            Write($"{offsets[index]:D10} 00000 n \n");
        }

        Write($"trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");
        return output.ToArray();
    }

    private static byte[] CreateSampleEpub()
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            var mimeType = archive.CreateEntry("mimetype", CompressionLevel.NoCompression);
            using (var writer = new StreamWriter(mimeType.Open(), Encoding.ASCII))
            {
                writer.Write("application/epub+zip");
            }

            AddTextEntry(archive, "META-INF/container.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                "<container version=\"1.0\" xmlns=\"urn:oasis:names:tc:opendocument:xmlns:container\">" +
                "<rootfiles><rootfile full-path=\"OEBPS/content.opf\" media-type=\"application/oebps-package+xml\"/>" +
                "</rootfiles></container>");
            AddTextEntry(archive, "OEBPS/content.opf",
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                "<package xmlns=\"http://www.idpf.org/2007/opf\" version=\"3.0\" unique-identifier=\"book-id\">" +
                "<metadata xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:identifier id=\"book-id\">urn:uuid:bookia-sample</dc:identifier>" +
                "<dc:title>Bookia sample digital book</dc:title><dc:language>en</dc:language></metadata>" +
                "<manifest><item id=\"chapter\" href=\"chapter.xhtml\" media-type=\"application/xhtml+xml\"/></manifest>" +
                "<spine><itemref idref=\"chapter\"/></spine></package>");
            AddTextEntry(archive, "OEBPS/chapter.xhtml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>Bookia sample</title></head>" +
                "<body><h1>Bookia sample digital book</h1><p>This is a development sample.</p></body></html>");
        }

        return output.ToArray();
    }

    private static void AddTextEntry(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(content);
    }
}

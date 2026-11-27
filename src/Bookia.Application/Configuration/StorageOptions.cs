using System.ComponentModel.DataAnnotations;

namespace Bookia.Application.Configuration;

/// <summary>
/// File storage configuration for private digital books and public media assets.
/// </summary>
public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    [Required(AllowEmptyStrings = false)]
    public string Provider { get; init; } = "LocalPrivate";

    [Required(AllowEmptyStrings = false)]
    public string PrivateRootPath { get; init; } = "./storage/private";

    [Required(AllowEmptyStrings = false)]
    public string PublicRootPath { get; init; } = "./storage/public";

    [Range(1024, 524_288_000)]
    public long MaxUploadSizeBytes { get; init; } = 52_428_800; // 50 MB default
}

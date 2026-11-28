using System.ComponentModel.DataAnnotations;

namespace Bookia.Application.Configuration;

/// <summary>Limits access to purchased digital books.</summary>
public sealed class DigitalLibraryOptions
{
    public const string SectionName = "DigitalLibrary";

    [Range(1, 100000)]
    public int? MaximumDownloadsPerEntitlement { get; init; }
}

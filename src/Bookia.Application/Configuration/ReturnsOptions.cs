using System.ComponentModel.DataAnnotations;

namespace Bookia.Application.Configuration;

public sealed class ReturnsOptions
{
    [Range(1, 365)]
    public int ReturnWindowDays { get; set; } = 14;
}

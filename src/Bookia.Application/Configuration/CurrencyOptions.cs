using System.ComponentModel.DataAnnotations;

namespace Bookia.Application.Configuration;

/// <summary>
/// Multi-currency and catalog localization defaults.
/// </summary>
public sealed class CurrencyOptions : IValidatableObject
{
    public const string SectionName = "Commerce";

    [Required(AllowEmptyStrings = false)]
    [StringLength(3, MinimumLength = 3)]
    public string DefaultCurrency { get; init; } = "EUR";

    [Required(AllowEmptyStrings = false)]
    [StringLength(10, MinimumLength = 2)]
    public string DefaultLanguage { get; init; } = "en";

    [MinLength(1)]
    public string[] SupportedCurrencies { get; init; } = ["EUR", "USD", "SYP"];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!SupportedCurrencies.Contains(DefaultCurrency, StringComparer.OrdinalIgnoreCase))
        {
            yield return new ValidationResult(
                $"DefaultCurrency '{DefaultCurrency}' must be listed in SupportedCurrencies.",
                [nameof(DefaultCurrency)]);
        }
    }
}

using System.ComponentModel.DataAnnotations;

namespace Bookia.Application.Configuration;

/// <summary>
/// Outbound transactional email and SMTP settings.
/// </summary>
public sealed class SmtpOptions : IValidatableObject
{
    public const string SectionName = "Email";

    [Required(AllowEmptyStrings = false)]
    public string Provider { get; init; } = "Smtp";

    [Required(AllowEmptyStrings = false)]
    [EmailAddress]
    public string FromEmail { get; init; } = string.Empty;

    [Required(AllowEmptyStrings = false)]
    public string FromName { get; init; } = string.Empty;

    public string SmtpHost { get; init; } = string.Empty;

    [Range(1, 65535)]
    public int SmtpPort { get; init; } = 587;

    public string? SmtpUsername { get; init; }

    public string? SmtpPassword { get; init; }

    public bool UseSsl { get; init; } = true;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.Equals(Provider, "Smtp", StringComparison.OrdinalIgnoreCase) &&
            string.IsNullOrWhiteSpace(SmtpHost))
        {
            yield return new ValidationResult(
                "SmtpHost is required when Email:Provider is set to Smtp.",
                [nameof(SmtpHost)]);
        }
    }
}

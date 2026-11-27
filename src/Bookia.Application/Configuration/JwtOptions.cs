using System.ComponentModel.DataAnnotations;

namespace Bookia.Application.Configuration;

/// <summary>
/// JWT authentication and token lifetime settings.
/// </summary>
public sealed class JwtOptions : IValidatableObject
{
    public const string SectionName = "Jwt";

    [Required(AllowEmptyStrings = false)]
    public string Issuer { get; init; } = string.Empty;

    [Required(AllowEmptyStrings = false)]
    public string Audience { get; init; } = string.Empty;

    /// <summary>
    /// Symmetric signing key loaded from User Secrets or environment variables (minimum 32 characters).
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    [MinLength(32)]
    public string SigningKey { get; init; } = string.Empty;

    public string[] PreviousSigningKeys { get; init; } = [];

    [Range(1, 1440)]
    public int AccessTokenMinutes { get; init; } = 10;

    [Range(1, 365)]
    public int RefreshTokenDays { get; init; } = 30;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (SigningKey.Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
        {
            // Allow explicit placeholder only if not marked production; further production check happens in startup validator.
        }

        yield break;
    }
}

using Bookia.Application.Configuration;
using Microsoft.Extensions.Options;

namespace Bookia.Api.Extensions;

/// <summary>
/// Registers and validates strongly-typed application options on startup.
/// </summary>
public static class OptionsExtensions
{
    public static IServiceCollection AddBookiaOptions(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddValidatedOptions<JwtOptions>(JwtOptions.SectionName);
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtProductionOptionsValidator>();
        services.AddValidatedOptions<AuthOptions>(AuthOptions.SectionName);
        services.Configure<ExternalAuthOptions>(configuration.GetSection(ExternalAuthOptions.SectionName));

        services.AddValidatedOptions<DatabaseOptions>(DatabaseOptions.SectionName);
        services.AddValidatedOptions<SmtpOptions>(SmtpOptions.SectionName);
        services.AddValidatedOptions<StorageOptions>(StorageOptions.SectionName);
        services.AddValidatedOptions<PaymentOptions>(PaymentOptions.SectionName);
        services.AddValidatedOptions<DigitalLibraryOptions>(DigitalLibraryOptions.SectionName);
        services.AddValidatedOptions<CurrencyOptions>(CurrencyOptions.SectionName);
        services.AddValidatedOptions<CorsOptions>(CorsOptions.SectionName);
        services.AddValidatedOptions<RateLimitingOptions>(RateLimitingOptions.SectionName);

        return services;
    }

    private static OptionsBuilder<TOptions> AddValidatedOptions<TOptions>(
        this IServiceCollection services,
        string sectionName) where TOptions : class =>
        services.AddOptionsWithValidateOnStart<TOptions>()
            .BindConfiguration(sectionName)
            .ValidateDataAnnotations();
}

/// <summary>
/// Enforces production-grade JWT signing key requirements while allowing secret-free local startup in Phase 1.
/// </summary>
internal sealed class JwtProductionOptionsValidator(IHostEnvironment environment) : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.SigningKey) &&
            options.SigningKey.Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
        {
            return ValidateOptionsResult.Fail("Jwt:SigningKey must not contain placeholder values.");
        }

        if (!environment.IsDevelopment() && !environment.IsEnvironment("Testing"))
        {
            if (string.IsNullOrWhiteSpace(options.SigningKey) || options.SigningKey.Length < 32)
            {
                return ValidateOptionsResult.Fail(
                    "Jwt:SigningKey is required and must be at least 32 characters in non-development environments.");
            }
        }

        return ValidateOptionsResult.Success;
    }
}

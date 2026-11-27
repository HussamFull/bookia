using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Bookia.Application.Abstractions.Identity;
using Bookia.Application.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Bookia.Infrastructure.Identity;

public sealed class OpenIdExternalIdentityTokenValidator : IExternalIdentityTokenValidator
{
    private const string GoogleIssuer = "https://accounts.google.com";
    private const string AppleIssuer = "https://appleid.apple.com";

    private readonly ConfigurationManager<OpenIdConnectConfiguration> _googleConfiguration;
    private readonly ConfigurationManager<OpenIdConnectConfiguration> _appleConfiguration;
    private readonly ExternalAuthOptions _options;

    public OpenIdExternalIdentityTokenValidator(IOptions<ExternalAuthOptions> options)
    {
        _options = options.Value;
        var documentRetriever = new HttpDocumentRetriever { RequireHttps = true };
        _googleConfiguration = CreateConfigurationManager(
            "https://accounts.google.com/.well-known/openid-configuration",
            documentRetriever);
        _appleConfiguration = CreateConfigurationManager(
            "https://appleid.apple.com/.well-known/openid-configuration",
            documentRetriever);
    }

    public async Task<ExternalIdentity?> ValidateAsync(
        string provider,
        string identityToken,
        string nonce,
        CancellationToken cancellationToken)
    {
        var (manager, issuers, audiences) = provider.ToLowerInvariant() switch
        {
            "google" when !string.IsNullOrWhiteSpace(_options.Google.ClientId) =>
                (_googleConfiguration, new[] { GoogleIssuer, "accounts.google.com" }, new[] { _options.Google.ClientId }),
            "apple" when !string.IsNullOrWhiteSpace(_options.Apple.ClientId) =>
                (_appleConfiguration, new[] { AppleIssuer }, new[] { _options.Apple.ClientId }),
            "google" or "apple" => throw new InvalidOperationException(
                $"The {provider} identity client ID is not configured."),
            _ => throw new ArgumentOutOfRangeException(nameof(provider), "Unsupported external identity provider.")
        };

        var openIdConfiguration = await manager.GetConfigurationAsync(cancellationToken);
        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuers = issuers,
            ValidateAudience = true,
            ValidAudiences = audiences,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            RequireSignedTokens = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKeys = openIdConfiguration.SigningKeys,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256]
        };

        var tokenHandler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        ClaimsPrincipal principal;
        try
        {
            principal = tokenHandler.ValidateToken(identityToken, validationParameters, out _);
        }
        catch (Exception exception) when (exception is SecurityTokenException or ArgumentException or FormatException)
        {
            return null;
        }

        var subject = principal.FindFirst("sub")?.Value;
        var tokenNonce = principal.FindFirst("nonce")?.Value;
        if (string.IsNullOrWhiteSpace(subject) ||
            string.IsNullOrWhiteSpace(tokenNonce) ||
            !CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(tokenNonce),
                System.Text.Encoding.UTF8.GetBytes(nonce)))
        {
            return null;
        }

        string? email = principal.FindFirst("email")?.Value;
        var emailVerified = string.Equals(
            principal.FindFirst("email_verified")?.Value,
            "true",
            StringComparison.OrdinalIgnoreCase);
        var name = principal.FindFirst("name")?.Value;

        return new ExternalIdentity(subject, email, emailVerified, name);
    }

    private static ConfigurationManager<OpenIdConnectConfiguration> CreateConfigurationManager(
        string metadataAddress,
        IDocumentRetriever documentRetriever) =>
        new(
            metadataAddress,
            new OpenIdConnectConfigurationRetriever(),
            documentRetriever);
}

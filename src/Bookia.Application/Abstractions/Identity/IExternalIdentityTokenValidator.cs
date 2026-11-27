namespace Bookia.Application.Abstractions.Identity;

public interface IExternalIdentityTokenValidator
{
    Task<ExternalIdentity?> ValidateAsync(
        string provider,
        string identityToken,
        string nonce,
        CancellationToken cancellationToken);
}

public sealed record ExternalIdentity(
    string Subject,
    string? Email,
    bool EmailVerified,
    string? Name);

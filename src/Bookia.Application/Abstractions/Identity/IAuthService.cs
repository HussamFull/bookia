using Bookia.Application.Features.Auth.Models;

namespace Bookia.Application.Abstractions.Identity;

public interface IAuthService
{
    Task<AuthResult> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken);

    Task<AuthResult> LoginAsync(LoginRequest request, CancellationToken cancellationToken);

    Task<AuthResult> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken);

    Task RevokeRefreshTokenAsync(Guid userId, string refreshToken, CancellationToken cancellationToken);

    Task RevokeAllRefreshTokensAsync(Guid userId, CancellationToken cancellationToken);

    Task RequestPasswordResetAsync(ForgotPasswordRequest request, CancellationToken cancellationToken);

    Task<ResetSessionResult> VerifyOtpAsync(VerifyOtpRequest request, CancellationToken cancellationToken);

    Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken);

    Task<AuthResult> ExternalLoginAsync(
        string provider,
        ExternalLoginRequest request,
        CancellationToken cancellationToken);

    Task LinkExternalLoginAsync(
        Guid userId,
        string provider,
        ExternalLoginRequest request,
        CancellationToken cancellationToken);
}

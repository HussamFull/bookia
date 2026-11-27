namespace Bookia.Application.Features.Auth.Models;

public sealed record RegisterRequest(
    string FullName,
    string Email,
    string Password,
    string ConfirmPassword);

public sealed record LoginRequest(string Email, string Password);

public sealed record RefreshRequest(string RefreshToken);

public sealed record ForgotPasswordRequest(string Email);

public sealed record VerifyOtpRequest(string Email, string Otp);

public sealed record ResetPasswordRequest(
    string Email,
    string ResetSessionToken,
    string NewPassword,
    string ConfirmPassword);

public sealed record ExternalLoginRequest(string IdentityToken, string Nonce);

public sealed record AuthenticatedUser(
    Guid Id,
    string Email,
    string FullName,
    IReadOnlyCollection<string> Roles);

public sealed record AuthResult(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    DateTimeOffset RefreshTokenExpiresAtUtc,
    AuthenticatedUser User);

public sealed record ResetSessionResult(string ResetSessionToken, DateTimeOffset ExpiresAtUtc);

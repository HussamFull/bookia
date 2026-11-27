using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Bookia.Application.Abstractions.Email;
using Bookia.Application.Abstractions.Identity;
using Bookia.Application.Abstractions.Time;
using Bookia.Application.Configuration;
using Bookia.Application.Features.Auth.Models;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Bookia.Infrastructure.Identity;

public sealed class AuthService(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    BookiaDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    IEmailSender emailSender,
    IExternalIdentityTokenValidator externalTokenValidator,
    IOptions<JwtOptions> jwtOptions,
    IOptions<AuthOptions> authOptions) : IAuthService
{
    private const string CustomerRole = "Customer";
    private const string GenericInvalidCredentials = "Invalid email or password.";
    private const string GenericOtpFailure = "The verification request is invalid or expired.";
    private readonly JwtOptions _jwtOptions = jwtOptions.Value;
    private readonly AuthOptions _authOptions = authOptions.Value;

    public async Task<AuthResult> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken)
    {
        var existingUser = await userManager.FindByEmailAsync(request.Email.Trim());
        if (existingUser is not null)
        {
            throw new ConflictException("Auth.EmailAlreadyRegistered", "Unable to register with the supplied details.");
        }

        var user = new ApplicationUser
        {
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            FullName = request.FullName.Trim(),
            IsActive = true
        };

        AuthResult? authResult = null;
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

            var createResult = await userManager.CreateAsync(user, request.Password);
            if (!createResult.Succeeded)
            {
                ThrowIdentityFailure(createResult, "Auth.RegistrationFailed");
            }

            var roleResult = await userManager.AddToRoleAsync(user, CustomerRole);
            if (!roleResult.Succeeded)
            {
                ThrowIdentityFailure(roleResult, "Auth.RoleAssignmentFailed");
            }

            authResult = await CreateAuthResultAsync(user, Guid.CreateVersion7(), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });

        return authResult ?? throw new InvalidOperationException("Registration completed without issuing authentication tokens.");
    }

    public async Task<AuthResult> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null || !user.IsActive)
        {
            throw new UnauthorizedException("Auth.InvalidCredentials", GenericInvalidCredentials);
        }

        var signInResult = await signInManager.CheckPasswordSignInAsync(
            user,
            request.Password,
            lockoutOnFailure: true);
        if (!signInResult.Succeeded)
        {
            throw new UnauthorizedException("Auth.InvalidCredentials", GenericInvalidCredentials);
        }

        user.LastLoginAtUtc = dateTimeProvider.UtcNow;
        var updateResult = await userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            ThrowIdentityFailure(updateResult, "Auth.LoginFailed");
        }

        return await CreateAuthResultAsync(user, Guid.CreateVersion7(), cancellationToken);
    }

    public async Task<AuthResult> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken)
    {
        var tokenHash = HashRefreshToken(request.RefreshToken);
        AuthResult? authResult = null;
        var reuseDetected = false;
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();

        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            var now = dateTimeProvider.UtcNow;
            var storedToken = await dbContext.RefreshTokens
                .AsNoTracking()
                .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);

            if (storedToken is null)
            {
                throw new UnauthorizedException("Auth.InvalidRefreshToken", "The refresh token is invalid or expired.");
            }

            if (storedToken.RevokedAtUtc is not null)
            {
                if (storedToken.ReplacedByTokenId is not null)
                {
                    await RevokeTokenFamilyAsync(storedToken.UserId, storedToken.TokenFamilyId, now, cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    reuseDetected = true;
                    return;
                }

                throw new UnauthorizedException("Auth.InvalidRefreshToken", "The refresh token is invalid or expired.");
            }

            if (storedToken.ExpiresAtUtc <= now)
            {
                throw new UnauthorizedException("Auth.InvalidRefreshToken", "The refresh token is invalid or expired.");
            }

            var user = await userManager.FindByIdAsync(storedToken.UserId.ToString());
            if (user is null || !user.IsActive)
            {
                throw new UnauthorizedException("Auth.InvalidRefreshToken", "The refresh token is invalid or expired.");
            }

            var replacementToken = CreateRefreshToken(user.Id, storedToken.TokenFamilyId, now);
            dbContext.RefreshTokens.Add(replacementToken.Entity);
            await dbContext.SaveChangesAsync(cancellationToken);

            var updatedRows = await dbContext.RefreshTokens
                .Where(token => token.Id == storedToken.Id &&
                    token.RevokedAtUtc == null &&
                    token.ExpiresAtUtc > now)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.RevokedAtUtc, now)
                    .SetProperty(token => token.ReplacedByTokenId, replacementToken.Entity.Id)
                    .SetProperty(token => token.UpdatedAtUtc, now), cancellationToken);

            if (updatedRows == 0)
            {
                var latest = await dbContext.RefreshTokens
                    .AsNoTracking()
                    .SingleOrDefaultAsync(token => token.Id == storedToken.Id, cancellationToken);
                if (latest?.ReplacedByTokenId is not null)
                {
                    dbContext.RefreshTokens.Remove(replacementToken.Entity);
                    await dbContext.SaveChangesAsync(cancellationToken);
                    await RevokeTokenFamilyAsync(storedToken.UserId, storedToken.TokenFamilyId, now, cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    reuseDetected = true;
                    return;
                }

                throw new UnauthorizedException("Auth.InvalidRefreshToken", "The refresh token is invalid or expired.");
            }

            authResult = await CreateAuthResultAsync(
                user,
                replacementToken,
                cancellationToken,
                refreshTokenAlreadyPersisted: true);
            await transaction.CommitAsync(cancellationToken);
        });

        if (reuseDetected)
        {
            throw new UnauthorizedException(
                "Auth.RefreshTokenReuseDetected",
                "The refresh token is invalid or expired. Please sign in again.");
        }

        return authResult ?? throw new InvalidOperationException("Refresh completed without issuing authentication tokens.");
    }

    public async Task RevokeRefreshTokenAsync(
        Guid userId,
        string refreshToken,
        CancellationToken cancellationToken)
    {
        var now = dateTimeProvider.UtcNow;
        await dbContext.RefreshTokens
            .Where(token => token.UserId == userId &&
                token.TokenHash == HashRefreshToken(refreshToken) &&
                token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(token => token.RevokedAtUtc, now)
                .SetProperty(token => token.UpdatedAtUtc, now), cancellationToken);
    }

    public async Task RevokeAllRefreshTokensAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = dateTimeProvider.UtcNow;
        await dbContext.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(token => token.RevokedAtUtc, now)
                .SetProperty(token => token.UpdatedAtUtc, now), cancellationToken);
    }

    public async Task RequestPasswordResetAsync(
        ForgotPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null || !user.IsActive || string.IsNullOrWhiteSpace(user.Email))
        {
            return;
        }

        var now = dateTimeProvider.UtcNow;
        var canonicalEmail = user.Email;
        var cooldownStartsAt = now.AddSeconds(-_authOptions.OtpResendCooldownSeconds);
        string otpValue = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        string otpHash = HashChallenge(user.Id, "password-reset-otp", otpValue);
        PasswordResetOtp? otp = null;
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                System.Data.IsolationLevel.Serializable,
                cancellationToken);

            var isCoolingDown = await dbContext.PasswordResetOtps
                .AnyAsync(item => item.Email == canonicalEmail &&
                    item.Purpose == OtpPurpose.PasswordReset &&
                    item.CreatedAtUtc >= cooldownStartsAt,
                    cancellationToken);
            if (isCoolingDown)
            {
                otp = await dbContext.PasswordResetOtps
                    .FirstOrDefaultAsync(item => item.Email == canonicalEmail &&
                        item.Purpose == OtpPurpose.PasswordReset &&
                        item.OtpHash == otpHash &&
                        item.ConsumedAtUtc == null,
                        cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return;
            }

            var previousChallenges = await dbContext.PasswordResetOtps
                .Where(item => item.Email == canonicalEmail &&
                    item.Purpose == OtpPurpose.PasswordReset &&
                    item.ConsumedAtUtc == null)
                .ToListAsync(cancellationToken);
            foreach (var previousChallenge in previousChallenges)
            {
                previousChallenge.ConsumedAtUtc = now;
            }

            otp = new PasswordResetOtp
            {
                UserId = user.Id,
                Email = canonicalEmail,
                Purpose = OtpPurpose.PasswordReset,
                OtpHash = otpHash,
                ExpiresAtUtc = now.AddMinutes(_authOptions.OtpLifetimeMinutes)
            };
            dbContext.PasswordResetOtps.Add(otp);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });

        if (otp is null)
        {
            return;
        }

        bool emailSent = false;
        try
        {
            await emailSender.SendAsync(
                new EmailMessage(
                    canonicalEmail,
                    "Bookia password reset code",
                    $"Your Bookia verification code is {otpValue}. It expires in {_authOptions.OtpLifetimeMinutes} minutes."),
                cancellationToken);
            emailSent = true;
        }
        finally
        {
            if (!emailSent)
            {
                otp.ConsumedAtUtc = dateTimeProvider.UtcNow;
                await dbContext.SaveChangesAsync(CancellationToken.None);
            }
        }
    }

    public async Task<ResetSessionResult> VerifyOtpAsync(
        VerifyOtpRequest request,
        CancellationToken cancellationToken)
    {
        var canonicalEmail = request.Email.Trim();
        var now = dateTimeProvider.UtcNow;
        var challengeFailed = false;
        ResetSessionResult? result = null;
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();

        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                System.Data.IsolationLevel.Serializable,
                cancellationToken);

            var otp = await dbContext.PasswordResetOtps
                .Where(item => item.Email == canonicalEmail &&
                    item.Purpose == OtpPurpose.PasswordReset &&
                    item.ConsumedAtUtc == null)
                .OrderByDescending(item => item.CreatedAtUtc)
                .FirstOrDefaultAsync(cancellationToken);

            if (otp is null || otp.UserId is null)
            {
                challengeFailed = true;
                await transaction.CommitAsync(cancellationToken);
                return;
            }

            if (otp.ExpiresAtUtc <= now || otp.AttemptCount >= _authOptions.OtpMaximumAttempts)
            {
                otp.ConsumedAtUtc = now;
                challengeFailed = true;
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return;
            }

            var expectedHash = HashChallenge(otp.UserId.Value, "password-reset-otp", request.Otp);
            if (!FixedTimeHashEquals(otp.OtpHash, expectedHash))
            {
                otp.AttemptCount++;
                if (otp.AttemptCount >= _authOptions.OtpMaximumAttempts)
                {
                    otp.ConsumedAtUtc = now;
                }

                challengeFailed = true;
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return;
            }

            string resetSessionToken = CreateOpaqueToken();
            otp.ConsumedAtUtc = now;
            otp.ResetSessionTokenHash = HashChallenge(otp.UserId.Value, "password-reset-session", resetSessionToken);
            otp.ResetSessionExpiresAtUtc = now.AddMinutes(_authOptions.ResetSessionMinutes);
            otp.ResetSessionConsumedAtUtc = null;
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            result = new ResetSessionResult(resetSessionToken, otp.ResetSessionExpiresAtUtc.Value);
        });

        if (challengeFailed || result is null)
        {
            throw new UnauthorizedException("Auth.InvalidOtp", GenericOtpFailure);
        }

        return result;
    }

    public async Task ResetPasswordAsync(
        ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            throw new UnauthorizedException("Auth.InvalidResetSession", GenericOtpFailure);
        }

        var now = dateTimeProvider.UtcNow;
        var resetFailed = false;
        var identityFailure = false;
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();

        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                System.Data.IsolationLevel.Serializable,
                cancellationToken);

            var challenge = await dbContext.PasswordResetOtps
                .Where(otp => otp.UserId == user.Id &&
                    otp.ResetSessionTokenHash != null &&
                    otp.ResetSessionExpiresAtUtc > now &&
                    otp.ResetSessionConsumedAtUtc == null)
                .OrderByDescending(otp => otp.CreatedAtUtc)
                .FirstOrDefaultAsync(cancellationToken);

            if (challenge?.ResetSessionTokenHash is null ||
                !FixedTimeHashEquals(
                    challenge.ResetSessionTokenHash,
                    HashChallenge(user.Id, "password-reset-session", request.ResetSessionToken)))
            {
                resetFailed = true;
                await transaction.CommitAsync(cancellationToken);
                return;
            }

            var resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
            var resetResult = await userManager.ResetPasswordAsync(user, resetToken, request.NewPassword);
            if (!resetResult.Succeeded)
            {
                identityFailure = true;
                await transaction.CommitAsync(cancellationToken);
                return;
            }

            challenge.ResetSessionConsumedAtUtc = now;
            challenge.ResetSessionTokenHash = null;
            await dbContext.SaveChangesAsync(cancellationToken);
            await dbContext.RefreshTokens
                .Where(token => token.UserId == user.Id && token.RevokedAtUtc == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.RevokedAtUtc, now)
                    .SetProperty(token => token.UpdatedAtUtc, now), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });

        if (resetFailed)
        {
            throw new UnauthorizedException("Auth.InvalidResetSession", GenericOtpFailure);
        }

        if (identityFailure)
        {
            throw new DomainValidationException(
                nameof(request.NewPassword),
                "The new password does not meet the account password requirements.",
                "Auth.PasswordPolicyNotMet");
        }
    }

    public async Task<AuthResult> ExternalLoginAsync(
        string provider,
        ExternalLoginRequest request,
        CancellationToken cancellationToken)
    {
        string normalizedProvider = provider.ToLowerInvariant();
        var externalIdentity = await externalTokenValidator.ValidateAsync(
            normalizedProvider,
            request.IdentityToken,
            request.Nonce,
            cancellationToken);
        if (externalIdentity is null)
        {
            throw new UnauthorizedException("Auth.InvalidExternalToken", "The external identity token is invalid.");
        }

        var user = await userManager.FindByLoginAsync(normalizedProvider, externalIdentity.Subject);
        if (user is not null)
        {
            if (!user.IsActive || await userManager.IsLockedOutAsync(user))
            {
                throw new UnauthorizedException("Auth.InvalidExternalToken", "The external identity token is invalid.");
            }

            user.LastLoginAtUtc = dateTimeProvider.UtcNow;
            var updateResult = await userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                ThrowIdentityFailure(updateResult, "Auth.ExternalLoginFailed");
            }

            return await CreateAuthResultAsync(user, Guid.CreateVersion7(), cancellationToken);
        }

        if (!externalIdentity.EmailVerified || string.IsNullOrWhiteSpace(externalIdentity.Email))
        {
            throw new UnauthorizedException(
                "Auth.VerifiedEmailRequired",
                "A verified email address is required to create an account.");
        }

        if (await userManager.FindByEmailAsync(externalIdentity.Email) is not null)
        {
            throw new ConflictException(
                "Auth.ExternalLinkRequired",
                "Sign in with the existing method and link this provider from account settings.");
        }

        user = new ApplicationUser
        {
            UserName = externalIdentity.Email,
            Email = externalIdentity.Email,
            EmailConfirmed = true,
            FullName = string.IsNullOrWhiteSpace(externalIdentity.Name)
                ? externalIdentity.Email
                : externalIdentity.Name,
            IsActive = true
        };

        AuthResult? authResult = null;
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

            var createResult = await userManager.CreateAsync(user);
            if (!createResult.Succeeded)
            {
                ThrowIdentityFailure(createResult, "Auth.ExternalLoginFailed");
            }

            var loginResult = await userManager.AddLoginAsync(
                user,
                new UserLoginInfo(normalizedProvider, externalIdentity.Subject, normalizedProvider));
            if (!loginResult.Succeeded)
            {
                ThrowIdentityFailure(loginResult, "Auth.ExternalLoginFailed");
            }

            var roleResult = await userManager.AddToRoleAsync(user, CustomerRole);
            if (!roleResult.Succeeded)
            {
                ThrowIdentityFailure(roleResult, "Auth.RoleAssignmentFailed");
            }

            authResult = await CreateAuthResultAsync(user, Guid.CreateVersion7(), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });

        return authResult ?? throw new InvalidOperationException("External login completed without issuing authentication tokens.");
    }

    public async Task LinkExternalLoginAsync(
        Guid userId,
        string provider,
        ExternalLoginRequest request,
        CancellationToken cancellationToken)
    {
        string normalizedProvider = provider.ToLowerInvariant();
        var externalIdentity = await externalTokenValidator.ValidateAsync(
            normalizedProvider,
            request.IdentityToken,
            request.Nonce,
            cancellationToken);
        if (externalIdentity is null)
        {
            throw new UnauthorizedException("Auth.InvalidExternalToken", "The external identity token is invalid.");
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive)
        {
            throw new UnauthorizedException("Auth.InvalidAccessToken");
        }

        var linkedUser = await userManager.FindByLoginAsync(normalizedProvider, externalIdentity.Subject);
        if (linkedUser is not null)
        {
            if (linkedUser.Id == userId)
            {
                return;
            }

            throw new ConflictException(
                "Auth.ExternalLoginAlreadyLinked",
                "This external identity is already linked to another account.");
        }

        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            var result = await userManager.AddLoginAsync(
                user,
                new UserLoginInfo(normalizedProvider, externalIdentity.Subject, normalizedProvider));
            if (!result.Succeeded)
            {
                ThrowIdentityFailure(result, "Auth.ExternalLoginLinkFailed");
            }

            await transaction.CommitAsync(cancellationToken);
        });
    }

    private async Task<AuthResult> CreateAuthResultAsync(
        ApplicationUser user,
        Guid tokenFamilyId,
        CancellationToken cancellationToken)
    {
        var now = dateTimeProvider.UtcNow;
        var refreshToken = CreateRefreshToken(user.Id, tokenFamilyId, now);
        return await CreateAuthResultAsync(user, refreshToken, cancellationToken);
    }

    private async Task<AuthResult> CreateAuthResultAsync(
        ApplicationUser user,
        IssuedRefreshToken refreshToken,
        CancellationToken cancellationToken,
        bool refreshTokenAlreadyPersisted = false)
    {
        var now = dateTimeProvider.UtcNow;
        var accessTokenExpiresAt = now.AddMinutes(_jwtOptions.AccessTokenMinutes);
        var roles = await userManager.GetRolesAsync(user);
        var accessToken = CreateAccessToken(user, roles, now, accessTokenExpiresAt);

        if (!refreshTokenAlreadyPersisted)
        {
            dbContext.RefreshTokens.Add(refreshToken.Entity);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return new AuthResult(
            accessToken,
            refreshToken.RawValue,
            accessTokenExpiresAt,
            refreshToken.Entity.ExpiresAtUtc,
            new AuthenticatedUser(user.Id, user.Email ?? string.Empty, user.FullName, roles.ToArray()));
    }

    private string CreateAccessToken(
        ApplicationUser user,
        IList<string> roles,
        DateTimeOffset issuedAt,
        DateTimeOffset expiresAt)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.CreateVersion7().ToString()),
            new(JwtRegisteredClaimNames.Iat, issuedAt.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64),
            new("token_type", "access"),
            new("name", user.FullName)
        };

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            claims.Add(new Claim(JwtRegisteredClaimNames.Email, user.Email));
        }

        claims.AddRange(roles.Select(role => new Claim("role", role)));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtOptions.SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            _jwtOptions.Issuer,
            _jwtOptions.Audience,
            claims,
            issuedAt.UtcDateTime,
            expiresAt.UtcDateTime,
            credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private IssuedRefreshToken CreateRefreshToken(Guid userId, Guid tokenFamilyId, DateTimeOffset now)
    {
        string rawToken = CreateOpaqueToken();
        var entity = new RefreshToken
        {
            UserId = userId,
            TokenHash = HashRefreshToken(rawToken),
            TokenFamilyId = tokenFamilyId,
            ExpiresAtUtc = now.AddDays(_jwtOptions.RefreshTokenDays)
        };
        return new IssuedRefreshToken(entity, rawToken);
    }

    private async Task RevokeTokenFamilyAsync(
        Guid userId,
        Guid tokenFamilyId,
        DateTimeOffset revokedAtUtc,
        CancellationToken cancellationToken)
    {
        await dbContext.RefreshTokens
            .Where(token => token.UserId == userId &&
                token.TokenFamilyId == tokenFamilyId &&
                token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(token => token.RevokedAtUtc, revokedAtUtc)
                .SetProperty(token => token.UpdatedAtUtc, revokedAtUtc), cancellationToken);
    }

    private string HashChallenge(Guid userId, string purpose, string value)
    {
        var key = Encoding.UTF8.GetBytes(_jwtOptions.SigningKey);
        var bytes = Encoding.UTF8.GetBytes($"{userId:D}:{purpose}:{value}");
        return Convert.ToHexString(HMACSHA256.HashData(key, bytes));
    }

    private static string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static bool FixedTimeHashEquals(string expectedHash, string actualHash) =>
        CryptographicOperations.FixedTimeEquals(
            Convert.FromHexString(expectedHash),
            Convert.FromHexString(actualHash));

    private static string CreateOpaqueToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static void ThrowIdentityFailure(IdentityResult result, string errorCode)
    {
        var descriptions = result.Errors
            .Select(error => new DomainValidationError(
                errorCode,
                "identity",
                error.Description))
            .ToArray();

        if (result.Errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName"))
        {
            throw new ConflictException(errorCode, "Unable to complete the authentication request.");
        }

        throw new DomainValidationException(descriptions);
    }

    private sealed record IssuedRefreshToken(RefreshToken Entity, string RawValue);
}

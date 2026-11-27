using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Bookia.Application.Abstractions.Email;
using Bookia.Application.Abstractions.Identity;
using Bookia.Application.Common.Models;
using Bookia.Application.Configuration;
using Bookia.Application.Features.Auth.Models;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Bookia.Api.IntegrationTests;

public sealed class AuthFlowIntegrationTests : IAsyncLifetime
{
    private const string TestPassword = "Bookia!Pass123";
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public AuthFlowIntegrationTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:BookiaDatabase"] =
                        "Server=localhost;Database=BookiaDb;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;MultipleActiveResultSets=True",
                    ["Jwt:SigningKey"] = "IntegrationTest_Only_SigningKey_AtLeast_32_Chars_Long"
                });
            });
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IExternalIdentityTokenValidator>();
                services.AddSingleton<IExternalIdentityTokenValidator, FakeExternalIdentityTokenValidator>();
            });
        });
        _client = _factory.CreateClient();
    }

    [Fact]
    public async Task RegisterAndLogin_UsesCustomerRoleAndEnforcesLockout()
    {
        string email = NewEmail();
        var registration = await RegisterAsync(email);

        Assert.Equal(HttpStatusCode.OK, registration.Response.StatusCode);
        Assert.Contains("Customer", registration.Result.User.Roles);

        for (int attempt = 0; attempt < 5; attempt++)
        {
            var invalidLogin = await _client.PostAsJsonAsync(
                "/api/v1/auth/login",
                new LoginRequest(email, "Wrong!Pass123"));
            Assert.Equal(HttpStatusCode.Unauthorized, invalidLogin.StatusCode);
        }

        var lockedLogin = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest(email, TestPassword));
        Assert.Equal(HttpStatusCode.Unauthorized, lockedLogin.StatusCode);
    }

    [Fact]
    public async Task Refresh_RotatesHashesDetectsReuseAndLogoutAllRevokesSessions()
    {
        string email = NewEmail();
        var firstLogin = await RegisterAsync(email);
        var firstRefresh = firstLogin.Result.RefreshToken;

        var rotateResponse = await _client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new RefreshRequest(firstRefresh));
        Assert.True(
            rotateResponse.StatusCode == HttpStatusCode.OK,
            await rotateResponse.Content.ReadAsStringAsync());
        var rotated = (await ReadResponseAsync<AuthResult>(rotateResponse)).Data!;

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            string expectedHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(firstRefresh)));
            var stored = await dbContext.RefreshTokens.SingleAsync(token => token.TokenHash == expectedHash);

            Assert.NotEqual(firstRefresh, stored.TokenHash);
            Assert.NotNull(stored.RevokedAtUtc);
            Assert.NotNull(stored.ReplacedByTokenId);
        }

        var reused = await _client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new RefreshRequest(firstRefresh));
        Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);

        var rotatedAfterReuse = await _client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new RefreshRequest(rotated.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, rotatedAfterReuse.StatusCode);

        var activeSessionA = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest(email, TestPassword));
        var activeSessionB = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest(email, TestPassword));
        Assert.Equal(HttpStatusCode.OK, activeSessionA.StatusCode);
        Assert.Equal(HttpStatusCode.OK, activeSessionB.StatusCode);
        var sessionA = (await ReadResponseAsync<AuthResult>(activeSessionA)).Data!;
        var sessionB = (await ReadResponseAsync<AuthResult>(activeSessionB)).Data!;

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionA.AccessToken);
        var logoutAll = await _client.PostAsync("/api/v1/auth/logout-all", content: null);
        Assert.Equal(HttpStatusCode.OK, logoutAll.StatusCode);
        _client.DefaultRequestHeaders.Authorization = null;

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            string[] sessionHashes = new[] { sessionA.RefreshToken, sessionB.RefreshToken }
                .Select(token => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))))
                .ToArray();
            var revokedSessions = await dbContext.RefreshTokens
                .Where(token => sessionHashes.Contains(token.TokenHash))
                .ToListAsync();
            Assert.Equal(2, revokedSessions.Count);
            Assert.All(revokedSessions, token => Assert.NotNull(token.RevokedAtUtc));
        }
    }

    [Fact]
    public async Task PasswordReset_StoresOnlyOtpHashAndInvalidatesSessions()
    {
        string email = NewEmail();
        var registration = await RegisterAsync(email);

        var forgotResponse = await _client.PostAsJsonAsync(
            "/api/v1/auth/forgot-password",
            new ForgotPasswordRequest(email));
        Assert.Equal(HttpStatusCode.OK, forgotResponse.StatusCode);

        var outbox = _factory.Services.GetRequiredService<IDevelopmentEmailOutbox>();
        var emailMessage = Assert.Single(outbox.GetMessages());
        var otp = Regex.Match(emailMessage.TextBody, @"\b[0-9]{6}\b").Value;
        Assert.Equal(6, otp.Length);

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            var stored = await dbContext.PasswordResetOtps.SingleAsync(item => item.Email == email);
            Assert.NotEqual(otp, stored.OtpHash);
            Assert.DoesNotContain(otp, stored.OtpHash);
        }

        var verifyResponse = await _client.PostAsJsonAsync(
            "/api/v1/auth/verify-otp",
            new VerifyOtpRequest(email, otp));
        Assert.True(
            verifyResponse.StatusCode == HttpStatusCode.OK,
            await verifyResponse.Content.ReadAsStringAsync());
        var resetSession = (await ReadResponseAsync<ResetSessionResult>(verifyResponse)).Data!;

        var resetResponse = await _client.PostAsJsonAsync(
            "/api/v1/auth/reset-password",
            new ResetPasswordRequest(email, resetSession.ResetSessionToken, "Another!Pass456", "Another!Pass456"));
        Assert.Equal(HttpStatusCode.OK, resetResponse.StatusCode);

        var oldRefresh = await _client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new RefreshRequest(registration.Result.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, oldRefresh.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            var consumedChallenge = await dbContext.PasswordResetOtps.SingleAsync(item => item.Email == email);
            Assert.NotNull(consumedChallenge.ResetSessionConsumedAtUtc);
            Assert.Null(consumedChallenge.ResetSessionTokenHash);
        }

        var newPasswordLogin = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest(email, "Another!Pass456"));
        Assert.Equal(HttpStatusCode.OK, newPasswordLogin.StatusCode);
    }

    [Fact]
    public async Task InvalidOtp_IsRejected()
    {
        string email = NewEmail();
        await RegisterAsync(email);
        var forgot = await _client.PostAsJsonAsync(
            "/api/v1/auth/forgot-password",
            new ForgotPasswordRequest(email));
        Assert.Equal(HttpStatusCode.OK, forgot.StatusCode);

        var invalidOtp = await _client.PostAsJsonAsync(
            "/api/v1/auth/verify-otp",
            new VerifyOtpRequest(email, "000000"));
        Assert.Equal(HttpStatusCode.Unauthorized, invalidOtp.StatusCode);
    }

    [Fact]
    public async Task PasswordResetOtp_ConsumesChallengeAfterMaximumFailedAttempts()
    {
        string email = NewEmail();
        await RegisterAsync(email);

        using var scope = _factory.Services.CreateScope();
        var authService = scope.ServiceProvider.GetRequiredService<IAuthService>();
        await authService.RequestPasswordResetAsync(new ForgotPasswordRequest(email), CancellationToken.None);
        var emailMessage = Assert.Single(
            _factory.Services.GetRequiredService<IDevelopmentEmailOutbox>().GetMessages());
        var otp = Regex.Match(emailMessage.TextBody, @"\b[0-9]{6}\b").Value;

        for (int attempt = 0; attempt < 5; attempt++)
        {
            await Assert.ThrowsAsync<UnauthorizedException>(async () =>
                await authService.VerifyOtpAsync(
                    new VerifyOtpRequest(email, "000000"),
                    CancellationToken.None));
        }

        await Assert.ThrowsAsync<UnauthorizedException>(async () =>
            await authService.VerifyOtpAsync(
                new VerifyOtpRequest(email, otp),
                CancellationToken.None));

        var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
        var challenge = await dbContext.PasswordResetOtps.SingleAsync(item => item.Email == email);
        Assert.Equal(5, challenge.AttemptCount);
        Assert.NotNull(challenge.ConsumedAtUtc);
    }

    [Fact]
    public async Task ForgotPassword_ReturnsSameResponseForUnknownEmail()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/auth/forgot-password",
            new ForgotPasswordRequest(NewEmail()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "If an account exists for this email, a verification code has been sent.",
            (await ReadResponseAsync<object>(response)).Message);
        Assert.Empty(_factory.Services.GetRequiredService<IDevelopmentEmailOutbox>().GetMessages());
    }

    [Fact]
    public async Task Logout_RevokesOnlyTheSuppliedRefreshSession()
    {
        var registration = await RegisterAsync(NewEmail());
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", registration.Result.AccessToken);

        var logout = await _client.PostAsJsonAsync(
            "/api/v1/auth/logout",
            new RefreshRequest(registration.Result.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);

        _client.DefaultRequestHeaders.Authorization = null;
        var refresh = await _client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new RefreshRequest(registration.Result.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task ExternalIdentity_CreatesAccountAndRequiresAuthenticatedSafeLinking()
    {
        string email = NewEmail();
        var localAccount = await RegisterAsync(email);
        AssertIssuedAccessTokenIsValid(localAccount.Result.AccessToken);
        string sharedSubject = $"shared-{Guid.NewGuid():N}";
        var externalRequest = new ExternalLoginRequest(sharedSubject, "nonce");

        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", localAccount.Result.AccessToken);
        var link = await _client.PostAsJsonAsync("/api/v1/auth/google/link", externalRequest);
        Assert.Equal(HttpStatusCode.OK, link.StatusCode);

        var externalLogin = await _client.PostAsJsonAsync("/api/v1/auth/google", externalRequest);
        Assert.Equal(HttpStatusCode.OK, externalLogin.StatusCode);
        _client.DefaultRequestHeaders.Authorization = null;

        var otherAccount = await RegisterAsync(NewEmail());
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", otherAccount.Result.AccessToken);
        var conflictingLink = await _client.PostAsJsonAsync("/api/v1/auth/google/link", externalRequest);
        Assert.Equal(HttpStatusCode.Conflict, conflictingLink.StatusCode);
        _client.DefaultRequestHeaders.Authorization = null;

        var firstTimeLogin = await _client.PostAsJsonAsync(
            "/api/v1/auth/google",
            new ExternalLoginRequest($"new-{Guid.NewGuid():N}", "nonce"));
        Assert.Equal(HttpStatusCode.OK, firstTimeLogin.StatusCode);

        var unverifiedIdentity = await _client.PostAsJsonAsync(
            "/api/v1/auth/google",
            new ExternalLoginRequest("unverified-subject", "nonce"));
        Assert.Equal(HttpStatusCode.Unauthorized, unverifiedIdentity.StatusCode);

        var invalidIdentity = await _client.PostAsJsonAsync(
            "/api/v1/auth/google",
            new ExternalLoginRequest("invalid", "nonce"));
        Assert.Equal(HttpStatusCode.Unauthorized, invalidIdentity.StatusCode);
    }

    public async Task InitializeAsync()
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<BookiaDbContext>().Database.MigrateAsync();
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        _factory.Dispose();
        return Task.CompletedTask;
    }

    private async Task<(HttpResponseMessage Response, AuthResult Result)> RegisterAsync(string email)
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new RegisterRequest("Integration Test User", email, TestPassword, TestPassword));
        return (response, (await ReadResponseAsync<AuthResult>(response)).Data!);
    }

    private static async Task<ApiResponse<T>> ReadResponseAsync<T>(HttpResponseMessage response)
    {
        return (await response.Content.ReadFromJsonAsync<ApiResponse<T>>())!;
    }

    private static string NewEmail() => $"auth-{Guid.NewGuid():N}@example.test";

    private void AssertIssuedAccessTokenIsValid(string token)
    {
        var jwtOptions = _factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        var parameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
            ValidateLifetime = true,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256]
        };
        var principal = new JwtSecurityTokenHandler().ValidateToken(token, parameters, out _);
        Assert.Equal("access", principal.FindFirst("token_type")?.Value);
    }

    private sealed class FakeExternalIdentityTokenValidator : IExternalIdentityTokenValidator
    {
        public Task<ExternalIdentity?> ValidateAsync(
            string provider,
            string identityToken,
            string nonce,
            CancellationToken cancellationToken)
        {
            if (identityToken == "invalid")
            {
                return Task.FromResult<ExternalIdentity?>(null);
            }

            bool verified = identityToken != "unverified-subject";
            return Task.FromResult<ExternalIdentity?>(new ExternalIdentity(
                identityToken,
                $"{identityToken}@external.example.test",
                verified,
                "External Test User"));
        }
    }
}

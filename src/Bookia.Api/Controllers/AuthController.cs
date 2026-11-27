using System.Security.Claims;
using Bookia.Api.Extensions;
using Bookia.Application.Abstractions.Identity;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Auth.Models;
using Bookia.Domain.Exceptions;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Bookia.Api.Controllers;

/// <summary>
/// Provides customer registration, token, password recovery, and external sign-in endpoints.
/// </summary>
[ApiController]
[Route("api/v1/auth")]
[Produces("application/json")]
[Tags("Authentication")]
[EnableRateLimiting(SecurityExtensions.AuthRateLimitPolicy)]
public sealed class AuthController(IAuthService authService) : ControllerBase
{
    /// <summary>
    /// Registers a new customer and returns access and refresh tokens.
    /// </summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<AuthResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<AuthResult>>> Register(
        RegisterRequest request,
        IValidator<RegisterRequest> validator,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailure<AuthResult>(validation);
        }

        var result = await authService.RegisterAsync(request, cancellationToken);
        return Ok(ApiResponse<AuthResult>.Ok(result, "Account created.", HttpContext.TraceIdentifier));
    }

    /// <summary>
    /// Authenticates a customer by email and password.
    /// </summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<AuthResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<AuthResult>>> Login(
        LoginRequest request,
        IValidator<LoginRequest> validator,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailure<AuthResult>(validation);
        }

        var result = await authService.LoginAsync(request, cancellationToken);
        return Ok(ApiResponse<AuthResult>.Ok(result, "Signed in successfully.", HttpContext.TraceIdentifier));
    }

    /// <summary>
    /// Rotates an opaque refresh token. Reuse of a rotated token revokes its whole token family.
    /// </summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<AuthResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<AuthResult>>> Refresh(
        RefreshRequest request,
        IValidator<RefreshRequest> validator,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailure<AuthResult>(validation);
        }

        var result = await authService.RefreshAsync(request, cancellationToken);
        return Ok(ApiResponse<AuthResult>.Ok(result, "Tokens refreshed.", HttpContext.TraceIdentifier));
    }

    /// <summary>
    /// Revokes the authenticated user's supplied refresh-token session.
    /// </summary>
    [HttpPost("logout")]
    [Authorize]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<object?>>> Logout(
        RefreshRequest request,
        IValidator<RefreshRequest> validator,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailure<object?>(validation);
        }

        await authService.RevokeRefreshTokenAsync(GetAuthenticatedUserId(), request.RefreshToken, cancellationToken);
        return Ok(ApiResponse.Ok("Signed out successfully.", HttpContext.TraceIdentifier));
    }

    /// <summary>
    /// Revokes all active refresh-token sessions for the authenticated user.
    /// </summary>
    [HttpPost("logout-all")]
    [Authorize]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<object?>>> LogoutAll(CancellationToken cancellationToken)
    {
        await authService.RevokeAllRefreshTokensAsync(GetAuthenticatedUserId(), cancellationToken);
        return Ok(ApiResponse.Ok("All sessions were signed out.", HttpContext.TraceIdentifier));
    }

    /// <summary>
    /// Requests a six-digit password-reset code without disclosing whether an account exists.
    /// </summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting(SecurityExtensions.AuthOtpRateLimitPolicy)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiResponse<object?>>> ForgotPassword(
        ForgotPasswordRequest request,
        IValidator<ForgotPasswordRequest> validator,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailure<object?>(validation);
        }

        await authService.RequestPasswordResetAsync(request, cancellationToken);
        return Ok(ApiResponse.Ok(
            "If an account exists for this email, a verification code has been sent.",
            HttpContext.TraceIdentifier));
    }

    /// <summary>
    /// Validates a password-reset code and issues a short-lived reset-session token.
    /// </summary>
    [HttpPost("verify-otp")]
    [AllowAnonymous]
    [EnableRateLimiting(SecurityExtensions.AuthOtpRateLimitPolicy)]
    [ProducesResponseType(typeof(ApiResponse<ResetSessionResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<ResetSessionResult>>> VerifyOtp(
        VerifyOtpRequest request,
        IValidator<VerifyOtpRequest> validator,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailure<ResetSessionResult>(validation);
        }

        var result = await authService.VerifyOtpAsync(request, cancellationToken);
        return Ok(ApiResponse<ResetSessionResult>.Ok(result, "Verification succeeded.", HttpContext.TraceIdentifier));
    }

    /// <summary>
    /// Changes a password using a single-use reset-session token and revokes existing sessions.
    /// </summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting(SecurityExtensions.AuthOtpRateLimitPolicy)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<object?>>> ResetPassword(
        ResetPasswordRequest request,
        IValidator<ResetPasswordRequest> validator,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailure<object?>(validation);
        }

        await authService.ResetPasswordAsync(request, cancellationToken);
        return Ok(ApiResponse.Ok("Password reset successfully.", HttpContext.TraceIdentifier));
    }

    /// <summary>
    /// Validates a Google OpenID Connect identity token and signs in or creates a customer account.
    /// </summary>
    [HttpPost("google")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<AuthResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status401Unauthorized)]
    public Task<ActionResult<ApiResponse<AuthResult>>> Google(
        ExternalLoginRequest request,
        IValidator<ExternalLoginRequest> validator,
        CancellationToken cancellationToken) =>
        ExternalLogin("google", request, validator, cancellationToken);

    /// <summary>
    /// Validates an Apple OpenID Connect identity token and signs in or creates a customer account.
    /// </summary>
    [HttpPost("apple")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<AuthResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status401Unauthorized)]
    public Task<ActionResult<ApiResponse<AuthResult>>> Apple(
        ExternalLoginRequest request,
        IValidator<ExternalLoginRequest> validator,
        CancellationToken cancellationToken) =>
        ExternalLogin("apple", request, validator, cancellationToken);

    /// <summary>
    /// Links the authenticated account to a verified Google identity.
    /// </summary>
    [HttpPost("google/link")]
    [Authorize]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status200OK)]
    public Task<ActionResult<ApiResponse<object?>>> LinkGoogle(
        ExternalLoginRequest request,
        IValidator<ExternalLoginRequest> validator,
        CancellationToken cancellationToken) =>
        LinkExternalLogin("google", request, validator, cancellationToken);

    /// <summary>
    /// Links the authenticated account to a verified Apple identity.
    /// </summary>
    [HttpPost("apple/link")]
    [Authorize]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status200OK)]
    public Task<ActionResult<ApiResponse<object?>>> LinkApple(
        ExternalLoginRequest request,
        IValidator<ExternalLoginRequest> validator,
        CancellationToken cancellationToken) =>
        LinkExternalLogin("apple", request, validator, cancellationToken);

    private async Task<ActionResult<ApiResponse<AuthResult>>> ExternalLogin(
        string provider,
        ExternalLoginRequest request,
        IValidator<ExternalLoginRequest> validator,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailure<AuthResult>(validation);
        }

        var result = await authService.ExternalLoginAsync(provider, request, cancellationToken);
        return Ok(ApiResponse<AuthResult>.Ok(result, "Signed in successfully.", HttpContext.TraceIdentifier));
    }

    private async Task<ActionResult<ApiResponse<object?>>> LinkExternalLogin(
        string provider,
        ExternalLoginRequest request,
        IValidator<ExternalLoginRequest> validator,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailure<object?>(validation);
        }

        await authService.LinkExternalLoginAsync(
            GetAuthenticatedUserId(),
            provider,
            request,
            cancellationToken);
        return Ok(ApiResponse.Ok("External identity linked successfully.", HttpContext.TraceIdentifier));
    }

    private ActionResult<ApiResponse<T>> ValidationFailure<T>(ValidationResult validation)
    {
        var errors = validation.Errors
            .Select(error => new ErrorDetail(
                string.IsNullOrWhiteSpace(error.ErrorCode) ? "Validation.Failed" : error.ErrorCode,
                ToCamelCase(error.PropertyName),
                error.ErrorMessage))
            .ToArray();

        return BadRequest(ApiResponse<T>.Fail("Validation failed.", errors, HttpContext.TraceIdentifier));
    }

    private Guid GetAuthenticatedUserId()
    {
        var subject = User.FindFirstValue("sub");
        if (Guid.TryParse(subject, out var userId))
        {
            return userId;
        }

        throw new UnauthorizedException("Auth.InvalidAccessToken");
    }

    private static string ToCamelCase(string value) =>
        string.IsNullOrEmpty(value) ? value : char.ToLowerInvariant(value[0]) + value[1..];
}

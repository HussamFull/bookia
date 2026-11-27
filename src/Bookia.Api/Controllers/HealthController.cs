using Bookia.Application.Abstractions.Time;
using Bookia.Application.Common.Models;
using Bookia.Application.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Bookia.Api.Controllers;

/// <summary>
/// Provides API availability, version, and active commerce defaults for client diagnostics.
/// </summary>
[ApiController]
[Route("api/v1/health")]
[Produces("application/json")]
[Tags("Health")]
public sealed class HealthController(
    IDateTimeProvider dateTimeProvider,
    IHostEnvironment environment,
    IOptions<CurrencyOptions> currencyOptions) : ControllerBase
{
    /// <summary>
    /// Returns the operational status of the Bookia v1 API.
    /// </summary>
    /// <remarks>
    /// Used by Flutter and monitoring clients to verify API reachability, UTC clock alignment, and default localization metadata.
    /// </remarks>
    /// <response code="200">API is operational and ready to serve requests.</response>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<ApiHealthDto>), StatusCodes.Status200OK)]
    public ActionResult<ApiResponse<ApiHealthDto>> Get()
    {
        var dto = new ApiHealthDto(
            Service: "Bookia.Api",
            Version: "v1",
            Environment: environment.EnvironmentName,
            Status: "Healthy",
            UtcNow: dateTimeProvider.UtcNow,
            DefaultCurrency: currencyOptions.Value.DefaultCurrency,
            DefaultLanguage: currencyOptions.Value.DefaultLanguage);

        return Ok(ApiResponse<ApiHealthDto>.Ok(dto, "Bookia API is healthy.", HttpContext.TraceIdentifier));
    }
}

/// <summary>
/// Diagnostic status payload returned by <c>GET /api/v1/health</c>.
/// </summary>
/// <param name="Service">Logical service name.</param>
/// <param name="Version">API contract version.</param>
/// <param name="Environment">Active host environment name.</param>
/// <param name="Status">Health status label.</param>
/// <param name="UtcNow">Current server timestamp in ISO 8601 UTC.</param>
/// <param name="DefaultCurrency">Configured ISO 4217 default currency.</param>
/// <param name="DefaultLanguage">Configured default catalog language code.</param>
public sealed record ApiHealthDto(
    string Service,
    string Version,
    string Environment,
    string Status,
    DateTimeOffset UtcNow,
    string DefaultCurrency,
    string DefaultLanguage);

using System.Security.Claims;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Catalog;
using Bookia.Application.Features.Profile;
using Bookia.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookia.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/v1/home")]
[Produces("application/json")]
[Tags("Home")]
public sealed class HomeController(
    ICatalogService catalogService,
    IProfileService profileService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<HomeResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiResponse<HomeResponse>>> Get(CancellationToken cancellationToken)
    {
        var home = await catalogService.GetHomeAsync(
            Request.GetRequestLanguageCode(),
            await ResolveCurrencyAsync(cancellationToken),
            cancellationToken);
        return Ok(ApiResponse<HomeResponse>.Ok(home, traceId: HttpContext.TraceIdentifier));
    }

    private async Task<string> ResolveCurrencyAsync(CancellationToken cancellationToken)
    {
        var requested = Request.Headers["X-Currency"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(requested))
        {
            return requested;
        }

        var subject = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(subject, out var userId)
            ? (await profileService.GetProfileAsync(userId, cancellationToken)).PreferredCurrencyCode
            : "EUR";
    }
}

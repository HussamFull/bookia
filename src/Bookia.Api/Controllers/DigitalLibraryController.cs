using System.Security.Claims;
using Bookia.Api.Extensions;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.DigitalLibrary;
using Bookia.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookia.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/library")]
[Produces("application/json")]
[Tags("Digital Library")]
public sealed class DigitalLibraryController(IDigitalLibraryService digitalLibraryService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<DigitalLibraryItemResponse>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<DigitalLibraryItemResponse>>>> GetLibrary(
        CancellationToken cancellationToken)
    {
        var items = await digitalLibraryService.GetLibraryAsync(
            GetUserId(),
            Request.GetRequestLanguageCode(),
            cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<DigitalLibraryItemResponse>>.Ok(
            items,
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpGet("{entitlementId:guid}/download")]
    [Produces("application/pdf", "application/epub+zip")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Download(
        Guid entitlementId,
        CancellationToken cancellationToken)
    {
        var download = await digitalLibraryService.DownloadAsync(
            GetUserId(),
            entitlementId,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers["User-Agent"].FirstOrDefault(),
            cancellationToken);
        return File(download.Content, download.ContentType, download.FileName, enableRangeProcessing: true);
    }

    private Guid GetUserId()
    {
        var subject = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(subject, out var userId)
            ? userId
            : throw new UnauthorizedException("Auth.InvalidAccessToken");
    }
}

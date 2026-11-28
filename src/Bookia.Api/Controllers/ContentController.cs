using Bookia.Api.Extensions;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Content;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookia.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/v1/content")]
[Produces("application/json")]
[Tags("Content")]
public sealed class ContentController(IContentService contentService) : ControllerBase
{
    [HttpGet("{slug}")]
    [ProducesResponseType(typeof(ApiResponse<ContentPageResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<ContentPageResponse>>> Get(
        string slug,
        CancellationToken cancellationToken)
    {
        var page = await contentService.GetPublishedPageAsync(
            slug,
            Request.GetRequestLanguageCode(),
            cancellationToken);
        if (page is null)
        {
            return NotFound(ApiResponse.Fail(
                "The content page was not found.",
                [new ErrorDetail("Content.NotFound", "slug", "The requested content page is unavailable.")],
                HttpContext.TraceIdentifier));
        }

        return Ok(ApiResponse<ContentPageResponse>.Ok(page, traceId: HttpContext.TraceIdentifier));
    }
}

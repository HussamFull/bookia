using System.Security.Claims;
using Bookia.Api.Extensions;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Support;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookia.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/v1/support")]
[Produces("application/json")]
[Tags("Support")]
public sealed class SupportController(ISupportService supportService) : ControllerBase
{
    [HttpGet("faqs")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<FaqResponse>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<FaqResponse>>>> GetFaqs(
        CancellationToken cancellationToken)
    {
        var faqs = await supportService.GetFaqsAsync(Request.GetRequestLanguageCode(), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<FaqResponse>>.Ok(faqs, traceId: HttpContext.TraceIdentifier));
    }

    [HttpPost("contact")]
    [ProducesResponseType(typeof(ApiResponse<ContactMessageResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<ContactMessageResponse>>> Contact(
        CreateContactMessageRequest request,
        CancellationToken cancellationToken)
    {
        Guid? userId = Guid.TryParse(
            User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier),
            out var parsedUserId)
            ? parsedUserId
            : null;
        var result = await supportService.CreateContactMessageAsync(userId, request, cancellationToken);
        return Ok(ApiResponse<ContactMessageResponse>.Ok(
            result,
            "Your message has been received.",
            HttpContext.TraceIdentifier));
    }
}

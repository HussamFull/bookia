using System.Security.Claims;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Returns;
using Bookia.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookia.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1")]
[Produces("application/json")]
[Tags("Returns")]
public sealed class ReturnsController(IReturnService returnService) : ControllerBase
{
    [HttpPost("orders/{orderId:guid}/returns")]
    [ProducesResponseType(typeof(ApiResponse<ReturnResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<ReturnResponse>>> Create(
        Guid orderId,
        CreateReturnRequest request,
        CancellationToken cancellationToken)
    {
        var result = await returnService.CreateAsync(GetUserId(), orderId, request, cancellationToken);
        return Created("/api/v1/returns", ApiResponse<ReturnResponse>.Ok(
            result,
            "Return request submitted.",
            HttpContext.TraceIdentifier));
    }

    [HttpGet("returns")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<ReturnResponse>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<PagedResult<ReturnResponse>>>> Get(
        [FromQuery] ReturnQuery query,
        CancellationToken cancellationToken)
    {
        var returns = await returnService.GetAsync(GetUserId(), query, cancellationToken);
        return Ok(ApiResponse<PagedResult<ReturnResponse>>.Ok(
            returns,
            traceId: HttpContext.TraceIdentifier));
    }

    private Guid GetUserId()
    {
        var subject = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(subject, out var userId)
            ? userId
            : throw new UnauthorizedException("Auth.InvalidAccessToken");
    }
}

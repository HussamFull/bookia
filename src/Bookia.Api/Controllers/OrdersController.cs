using System.Security.Claims;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Checkout;
using Bookia.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookia.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/orders")]
[Produces("application/json")]
[Tags("Orders")]
public sealed class OrdersController(IOrderService orderService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<OrderSummaryResponse>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<PagedResult<OrderSummaryResponse>>>> Get(
        [FromQuery] OrderQuery query,
        CancellationToken cancellationToken)
    {
        var result = await orderService.GetOrdersAsync(GetUserId(), query, cancellationToken);
        return Ok(ApiResponse<PagedResult<OrderSummaryResponse>>.Ok(
            result,
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpGet("{id:guid}", Name = nameof(GetById))]
    [ProducesResponseType(typeof(ApiResponse<OrderDetailsResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<OrderDetailsResponse>>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await orderService.GetOrderAsync(GetUserId(), id, cancellationToken);
        return Ok(ApiResponse<OrderDetailsResponse>.Ok(result, traceId: HttpContext.TraceIdentifier));
    }

    [HttpPost("{id:guid}/cancel")]
    [ProducesResponseType(typeof(ApiResponse<OrderDetailsResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<OrderDetailsResponse>>> Cancel(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await orderService.CancelAsync(GetUserId(), id, cancellationToken);
        return Ok(ApiResponse<OrderDetailsResponse>.Ok(
            result,
            "Order cancelled.",
            HttpContext.TraceIdentifier));
    }

    private Guid GetUserId()
    {
        var subject = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(subject, out var userId)
            ? userId
            : throw new UnauthorizedException("Auth.InvalidAccessToken");
    }
}

using System.Security.Claims;
using Bookia.Api.Extensions;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Checkout;
using Bookia.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookia.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/checkout")]
[Produces("application/json")]
[Tags("Checkout")]
public sealed class CheckoutController(ICheckoutService checkoutService) : ControllerBase
{
    [HttpPost("preview")]
    [ProducesResponseType(typeof(ApiResponse<CheckoutPreviewResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<CheckoutPreviewResponse>>> Preview(
        CheckoutRequest request,
        CancellationToken cancellationToken)
    {
        var result = await checkoutService.PreviewAsync(
            GetUserId(),
            request,
            Request.Headers["X-Currency"].FirstOrDefault(),
            Request.GetRequestLanguageCode(),
            cancellationToken);
        return Ok(ApiResponse<CheckoutPreviewResponse>.Ok(
            result,
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPost("place-order")]
    [ProducesResponseType(typeof(ApiResponse<OrderDetailsResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<OrderDetailsResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<OrderDetailsResponse>>> PlaceOrder(
        CheckoutRequest request,
        CancellationToken cancellationToken)
    {
        var result = await checkoutService.PlaceOrderAsync(
            GetUserId(),
            request,
            Request.Headers["Idempotency-Key"].FirstOrDefault() ?? string.Empty,
            Request.Headers["X-Currency"].FirstOrDefault(),
            Request.GetRequestLanguageCode(),
            cancellationToken);
        var response = ApiResponse<OrderDetailsResponse>.Ok(
            result.Order,
            result.WasCreated ? "Order placed." : "This order was already placed.",
            HttpContext.TraceIdentifier);
        if (!result.WasCreated)
        {
            return Ok(response);
        }

        return CreatedAtAction(
            nameof(OrdersController.GetById),
            "Orders",
            new { id = result.Order.Id },
            response);
    }

    private Guid GetUserId()
    {
        var subject = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(subject, out var userId)
            ? userId
            : throw new UnauthorizedException("Auth.InvalidAccessToken");
    }
}

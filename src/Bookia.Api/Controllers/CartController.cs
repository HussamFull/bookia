using System.Security.Claims;
using Bookia.Api.Extensions;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Shopping;
using Bookia.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookia.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/cart")]
[Produces("application/json")]
[Tags("Cart")]
public sealed class CartController(ICartService cartService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<CartResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<CartResponse>>> Get(CancellationToken cancellationToken)
    {
        var result = await cartService.GetAsync(
            GetUserId(),
            Request.Headers["X-Currency"].FirstOrDefault(),
            Request.GetRequestLanguageCode(),
            cancellationToken);
        return Ok(ApiResponse<CartResponse>.Ok(result, traceId: HttpContext.TraceIdentifier));
    }

    [HttpPost("items")]
    [ProducesResponseType(typeof(ApiResponse<CartResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ApiResponse<CartResponse>>> AddItem(
        AddCartItemRequest request,
        CancellationToken cancellationToken)
    {
        var result = await cartService.AddItemAsync(
            GetUserId(),
            request,
            Request.Headers["X-Currency"].FirstOrDefault(),
            Request.GetRequestLanguageCode(),
            cancellationToken);
        return Ok(ApiResponse<CartResponse>.Ok(result, "Cart item added.", HttpContext.TraceIdentifier));
    }

    [HttpPut("items/{itemId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<CartResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<CartResponse>>> UpdateItem(
        Guid itemId,
        UpdateCartItemRequest request,
        CancellationToken cancellationToken)
    {
        var result = await cartService.UpdateItemAsync(
            GetUserId(),
            itemId,
            request.Quantity,
            Request.Headers["X-Currency"].FirstOrDefault(),
            Request.GetRequestLanguageCode(),
            cancellationToken);
        return Ok(ApiResponse<CartResponse>.Ok(result, "Cart item updated.", HttpContext.TraceIdentifier));
    }

    [HttpDelete("items/{itemId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<CartResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<CartResponse>>> RemoveItem(
        Guid itemId,
        CancellationToken cancellationToken)
    {
        var result = await cartService.RemoveItemAsync(
            GetUserId(),
            itemId,
            Request.Headers["X-Currency"].FirstOrDefault(),
            Request.GetRequestLanguageCode(),
            cancellationToken);
        return Ok(ApiResponse<CartResponse>.Ok(result, "Cart item removed.", HttpContext.TraceIdentifier));
    }

    [HttpDelete]
    [ProducesResponseType(typeof(ApiResponse<CartResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<CartResponse>>> Clear(CancellationToken cancellationToken)
    {
        var result = await cartService.ClearAsync(
            GetUserId(),
            Request.Headers["X-Currency"].FirstOrDefault(),
            Request.GetRequestLanguageCode(),
            cancellationToken);
        return Ok(ApiResponse<CartResponse>.Ok(result, "Cart cleared.", HttpContext.TraceIdentifier));
    }

    [HttpPost("apply-coupon")]
    [ProducesResponseType(typeof(ApiResponse<CartResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiResponse<CartResponse>>> ApplyCoupon(
        ApplyCouponRequest request,
        CancellationToken cancellationToken)
    {
        var result = await cartService.ApplyCouponAsync(
            GetUserId(),
            request.Code,
            Request.Headers["X-Currency"].FirstOrDefault(),
            Request.GetRequestLanguageCode(),
            cancellationToken);
        return Ok(ApiResponse<CartResponse>.Ok(result, "Coupon applied.", HttpContext.TraceIdentifier));
    }

    [HttpDelete("remove-coupon")]
    [HttpDelete("coupon")]
    [ProducesResponseType(typeof(ApiResponse<CartResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<CartResponse>>> RemoveCoupon(CancellationToken cancellationToken)
    {
        var result = await cartService.RemoveCouponAsync(
            GetUserId(),
            Request.Headers["X-Currency"].FirstOrDefault(),
            Request.GetRequestLanguageCode(),
            cancellationToken);
        return Ok(ApiResponse<CartResponse>.Ok(result, "Coupon removed.", HttpContext.TraceIdentifier));
    }

    private Guid GetUserId()
    {
        var subject = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(subject, out var userId)
            ? userId
            : throw new UnauthorizedException("Auth.InvalidAccessToken");
    }
}

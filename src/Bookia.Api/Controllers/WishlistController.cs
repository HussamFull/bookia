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
[Route("api/v1/wishlist")]
[Produces("application/json")]
[Tags("Wishlist")]
public sealed class WishlistController(
    IWishlistService wishlistService,
    ICartService cartService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<WishlistResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<WishlistResponse>>> Get(CancellationToken cancellationToken)
    {
        var result = await wishlistService.GetAsync(
            GetUserId(),
            Request.Headers["X-Currency"].FirstOrDefault(),
            Request.GetRequestLanguageCode(),
            cancellationToken);
        return Ok(ApiResponse<WishlistResponse>.Ok(result, traceId: HttpContext.TraceIdentifier));
    }

    [HttpPost("items")]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<object?>>> Add(
        AddWishlistItemRequest request,
        CancellationToken cancellationToken)
    {
        await wishlistService.AddAsync(GetUserId(), request.BookVariantId, cancellationToken);
        return Ok(ApiResponse.Ok("Book variant added to wishlist.", HttpContext.TraceIdentifier));
    }

    [HttpDelete("items/{variantId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Remove(Guid variantId, CancellationToken cancellationToken)
    {
        await wishlistService.RemoveAsync(GetUserId(), variantId, cancellationToken);
        return NoContent();
    }

    [HttpPost("items/{variantId:guid}/move-to-cart")]
    [ProducesResponseType(typeof(ApiResponse<CartResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<CartResponse>>> MoveToCart(
        Guid variantId,
        CancellationToken cancellationToken)
    {
        var cart = await cartService.MoveFromWishlistAsync(
            GetUserId(),
            variantId,
            Request.Headers["X-Currency"].FirstOrDefault(),
            Request.GetRequestLanguageCode(),
            cancellationToken);
        return Ok(ApiResponse<CartResponse>.Ok(cart, "Book variant moved to cart.", HttpContext.TraceIdentifier));
    }

    private Guid GetUserId()
    {
        var subject = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(subject, out var userId)
            ? userId
            : throw new UnauthorizedException("Auth.InvalidAccessToken");
    }
}

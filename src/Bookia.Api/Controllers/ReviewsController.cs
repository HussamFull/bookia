using System.Security.Claims;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Reviews;
using Bookia.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookia.Api.Controllers;

[ApiController]
[Route("api/v1")]
[Produces("application/json")]
[Tags("Reviews")]
public sealed class ReviewsController(IReviewService reviewService) : ControllerBase
{
    [HttpGet("books/{bookId:guid}/reviews")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<BookReviewsResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<BookReviewsResponse>>> GetBookReviews(
        Guid bookId,
        [FromQuery] ReviewQuery query,
        CancellationToken cancellationToken)
    {
        var result = await reviewService.GetBookReviewsAsync(bookId, query, cancellationToken);
        return Ok(ApiResponse<BookReviewsResponse>.Ok(result, traceId: HttpContext.TraceIdentifier));
    }

    [HttpPost("books/{bookId:guid}/reviews")]
    [Authorize]
    [ProducesResponseType(typeof(ApiResponse<ReviewResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<ReviewResponse>>> Create(
        Guid bookId,
        CreateReviewRequest request,
        CancellationToken cancellationToken)
    {
        var review = await reviewService.CreateAsync(GetUserId(), bookId, request, cancellationToken);
        var response = ApiResponse<ReviewResponse>.Ok(
            review,
            "Review submitted for moderation.",
            HttpContext.TraceIdentifier);
        return Created($"/api/v1/books/{bookId}/reviews", response);
    }

    [HttpDelete("reviews/{reviewId:guid}")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid reviewId, CancellationToken cancellationToken)
    {
        await reviewService.DeleteAsync(GetUserId(), reviewId, cancellationToken);
        return NoContent();
    }

    private Guid GetUserId()
    {
        var subject = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(subject, out var userId)
            ? userId
            : throw new UnauthorizedException("Auth.InvalidAccessToken");
    }
}

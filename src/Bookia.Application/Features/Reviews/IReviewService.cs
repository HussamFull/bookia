namespace Bookia.Application.Features.Reviews;

/// <summary>Owns review creation, public listing, and review-owner deletion.</summary>
public interface IReviewService
{
    Task<BookReviewsResponse> GetBookReviewsAsync(Guid bookId, ReviewQuery query, CancellationToken cancellationToken);
    Task<ReviewResponse> CreateAsync(Guid userId, Guid bookId, CreateReviewRequest request, CancellationToken cancellationToken);
    Task DeleteAsync(Guid userId, Guid reviewId, CancellationToken cancellationToken);
}

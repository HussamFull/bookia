using System.Data;
using Bookia.Application.Features.Reviews;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Infrastructure.Features.Reviews;

public sealed class ReviewService(BookiaDbContext dbContext) : IReviewService
{
    public async Task<BookReviewsResponse> GetBookReviewsAsync(
        Guid bookId,
        ReviewQuery query,
        CancellationToken cancellationToken)
    {
        ValidatePagination(query.Page, query.PageSize);
        var book = await dbContext.Books.AsNoTracking()
            .Where(item => item.Id == bookId && item.IsActive && item.IsPublished)
            .Select(item => new { item.AverageRating, item.ReviewCount })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Book", bookId);
        var reviews = dbContext.BookReviews.AsNoTracking()
            .Where(item => item.BookId == bookId && item.Status == ReviewStatus.Approved);
        int count = await reviews.CountAsync(cancellationToken);
        var items = await reviews
            .OrderByDescending(item => item.CreatedAtUtc)
            .ThenByDescending(item => item.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(item => new ReviewResponse(
                item.Id,
                item.UserId,
                item.Rating,
                item.Title,
                item.Body,
                item.IsVerifiedPurchase,
                item.CreatedAtUtc))
            .ToListAsync(cancellationToken);
        int totalPages = count == 0 ? 0 : (int)Math.Ceiling(count / (double)query.PageSize);
        return new BookReviewsResponse(
            items,
            count == book.ReviewCount ? book.AverageRating : await reviews.AverageAsync(item => (decimal)item.Rating, cancellationToken),
            count,
            query.Page,
            query.PageSize,
            totalPages);
    }

    public async Task<ReviewResponse> CreateAsync(
        Guid userId,
        Guid bookId,
        CreateReviewRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Rating is < 1 or > 5)
        {
            throw new DomainValidationException("rating", "Rating must be between 1 and 5.", "Reviews.RatingInvalid");
        }

        var strategy = dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);
            if (!await dbContext.Books.AnyAsync(
                    item => item.Id == bookId && item.IsActive && item.IsPublished,
                    cancellationToken))
            {
                throw new NotFoundException("Book", bookId);
            }

            if (await dbContext.BookReviews.AnyAsync(
                    item => item.UserId == userId && item.BookId == bookId,
                    cancellationToken))
            {
                throw new ConflictException(
                    "Reviews.Duplicate",
                    "You have already submitted a review for this book.");
            }

            bool isVerifiedPurchase = await dbContext.Orders.AnyAsync(order =>
                order.UserId == userId &&
                (order.Status == OrderStatus.Delivered ||
                 (order.Status != OrderStatus.Cancelled &&
                  order.Status != OrderStatus.Failed &&
                  dbContext.Payments.Any(payment =>
                      payment.OrderId == order.Id && payment.Status == PaymentStatus.Captured))) &&
                dbContext.OrderItems.Any(item => item.OrderId == order.Id &&
                    item.BookVariantId != null &&
                    dbContext.BookVariants.Any(variant =>
                        variant.Id == item.BookVariantId && variant.BookId == bookId)),
                cancellationToken);

            var review = new BookReview
            {
                UserId = userId,
                BookId = bookId,
                Rating = request.Rating,
                Title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim(),
                Body = string.IsNullOrWhiteSpace(request.Body) ? null : request.Body.Trim(),
                Status = ReviewStatus.Approved,
                IsVerifiedPurchase = isVerifiedPurchase
            };
            dbContext.BookReviews.Add(review);
            await dbContext.SaveChangesAsync(cancellationToken);
            await RefreshBookRatingAsync(bookId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new ReviewResponse(
                review.Id,
                review.UserId,
                review.Rating,
                review.Title,
                review.Body,
                review.IsVerifiedPurchase,
                review.CreatedAtUtc);
        });
    }

    public async Task DeleteAsync(Guid userId, Guid reviewId, CancellationToken cancellationToken)
    {
        var strategy = dbContext.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);
            var review = await dbContext.BookReviews.SingleOrDefaultAsync(
                item => item.Id == reviewId && item.UserId == userId,
                cancellationToken)
                ?? throw new NotFoundException("Review", reviewId);
            dbContext.BookReviews.Remove(review);
            await RefreshBookRatingAsync(review.BookId, cancellationToken, reviewId);
            await transaction.CommitAsync(cancellationToken);
        });
    }

    private async Task RefreshBookRatingAsync(
        Guid bookId,
        CancellationToken cancellationToken,
        Guid? excludedReviewId = null)
    {
        var summary = await dbContext.BookReviews.AsNoTracking()
            .Where(item => item.BookId == bookId &&
                item.Status == ReviewStatus.Approved &&
                (excludedReviewId == null || item.Id != excludedReviewId))
            .GroupBy(item => item.BookId)
            .Select(group => new { Count = group.Count(), Average = group.Average(item => (decimal)item.Rating) })
            .SingleOrDefaultAsync(cancellationToken);
        var book = await dbContext.Books.SingleAsync(item => item.Id == bookId, cancellationToken);
        book.ReviewCount = summary?.Count ?? 0;
        book.AverageRating = summary?.Average ?? 0m;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static void ValidatePagination(int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            throw new DomainValidationException(
                "page",
                "Page must be positive and page size must be between 1 and 100.",
                "Validation.InvalidPagination");
        }
    }
}

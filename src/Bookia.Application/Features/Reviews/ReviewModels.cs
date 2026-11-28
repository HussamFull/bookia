using System.ComponentModel.DataAnnotations;

namespace Bookia.Application.Features.Reviews;

/// <summary>Approved book review returned to catalog consumers.</summary>
public sealed record ReviewResponse(
    Guid Id,
    Guid UserId,
    int Rating,
    string? Title,
    string? Body,
    bool IsVerifiedPurchase,
    DateTimeOffset CreatedAtUtc);

/// <summary>Approved reviews and rating summary for a book.</summary>
public sealed record BookReviewsResponse(
    IReadOnlyList<ReviewResponse> Items,
    decimal AverageRating,
    int ReviewsCount,
    int Page,
    int PageSize,
    int TotalPages);

/// <summary>Payload for submitting a book review.</summary>
public sealed record CreateReviewRequest
{
    [Range(1, 5)]
    public int Rating { get; init; }

    [StringLength(200)]
    public string? Title { get; init; }

    [StringLength(4000)]
    public string? Body { get; init; }
}

/// <summary>Pagination values for a book's approved reviews.</summary>
public sealed record ReviewQuery
{
    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 20;
}

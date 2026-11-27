using FluentValidation;

namespace Bookia.Application.Common.Models;

/// <summary>
/// Standard pagination parameters for list endpoints.
/// </summary>
public record PaginationQuery
{
    /// <summary>
    /// 1-based page number. Defaults to 1.
    /// </summary>
    public int Page { get; init; } = 1;

    /// <summary>
    /// Number of items per page (1-100). Defaults to 20.
    /// </summary>
    public int PageSize { get; init; } = 20;
}

/// <summary>
/// Validates <see cref="PaginationQuery"/> bounds.
/// </summary>
public sealed class PaginationQueryValidator : AbstractValidator<PaginationQuery>
{
    public const int MaxPageSize = 100;

    public PaginationQueryValidator()
    {
        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1)
            .WithErrorCode("Validation.InvalidPage");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, MaxPageSize)
            .WithErrorCode("Validation.InvalidPageSize");
    }
}

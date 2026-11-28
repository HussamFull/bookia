using Bookia.Application.Common.Models;
using Bookia.Domain.Enums;
using FluentValidation;

namespace Bookia.Application.Features.Catalog;

public sealed record CountryResponse(
    Guid Id,
    string Code,
    string Name,
    string PhonePrefix,
    string DefaultCurrencyCode);

public sealed record RegionResponse(Guid Id, string Code, string Name);

public sealed record CurrencyResponse(
    string Code,
    string Name,
    string Symbol,
    int DecimalDigits);

public sealed record CategoryResponse(
    Guid Id,
    string Slug,
    string Name,
    string? Description,
    int BookCount,
    IReadOnlyList<CategoryResponse> Children);

public sealed record BannerResponse(
    Guid Id,
    string Title,
    string ImageKey,
    string TargetType,
    Guid? TargetId,
    string? TargetUrl,
    int DisplayOrder);

public sealed record BookCardResponse(
    Guid Id,
    string Slug,
    string Title,
    string? Isbn13,
    IReadOnlyList<string> Authors,
    string? Publisher,
    string? Category,
    string ProductType,
    string? CoverImageKey,
    decimal? Price,
    string CurrencyCode,
    IReadOnlyList<string> Formats,
    bool InStock,
    string Availability,
    decimal AverageRating,
    int ReviewCount);

public sealed record BookVariantResponse(
    Guid Id,
    string Sku,
    string Format,
    string ProductType,
    decimal? Price,
    bool InStock,
    string Availability);

public sealed record BookImageResponse(string StorageKey, string? AltText, int DisplayOrder, bool IsCover);

public sealed record BookTranslationResponse(
    string LanguageCode,
    string Title,
    string? Description,
    string? SeoTitle,
    string? SeoDescription);

public sealed record BookDetailsResponse(
    Guid Id,
    string Slug,
    string? Isbn13,
    string Title,
    string? Description,
    string LanguageCode,
    string ProductType,
    DateOnly? PublicationDate,
    int? PageCount,
    decimal AverageRating,
    int ReviewCount,
    long SalesCount,
    string? Publisher,
    string? Category,
    IReadOnlyList<string> Authors,
    IReadOnlyList<BookImageResponse> Images,
    IReadOnlyList<BookVariantResponse> Variants,
    IReadOnlyList<BookTranslationResponse> Translations,
    string CurrencyCode);

public sealed record HomeResponse(
    string LanguageCode,
    string CurrencyCode,
    IReadOnlyList<BannerResponse> Banners,
    IReadOnlyList<CategoryResponse> Categories,
    IReadOnlyList<BookCardResponse> BestSellers,
    IReadOnlyList<BookCardResponse> NewArrivals);

public sealed record BookQuery(
    string? Search,
    Guid? CategoryId,
    Guid? AuthorId,
    Guid? PublisherId,
    string? Format,
    decimal? MinPrice,
    decimal? MaxPrice,
    bool? InStock,
    string? Sort,
    int Page = 1,
    int PageSize = 20);

public sealed class BookQueryValidator : AbstractValidator<BookQuery>
{
    private static readonly string[] SortOptions =
        ["PriceAsc", "PriceDesc", "Newest", "BestSelling", "TopRated"];

    public BookQueryValidator()
    {
        RuleFor(query => query.Page)
            .GreaterThanOrEqualTo(1)
            .WithErrorCode("Catalog.PaginationInvalid");
        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, 100)
            .WithErrorCode("Catalog.PaginationInvalid");
        RuleFor(query => query.Search)
            .MaximumLength(200)
            .When(query => query.Search is not null)
            .WithErrorCode("Catalog.SearchTooLong");
        RuleFor(query => query.MinPrice)
            .GreaterThanOrEqualTo(0)
            .When(query => query.MinPrice.HasValue)
            .WithErrorCode("Catalog.PriceRangeInvalid");
        RuleFor(query => query.MaxPrice)
            .GreaterThanOrEqualTo(0)
            .When(query => query.MaxPrice.HasValue)
            .WithErrorCode("Catalog.PriceRangeInvalid");
        RuleFor(query => query.MinPrice)
            .Must((query, minimum) =>
                !minimum.HasValue || !query.MaxPrice.HasValue || minimum <= query.MaxPrice)
            .WithErrorCode("Catalog.PriceRangeInvalid");
        RuleFor(query => query.Sort)
            .Must(value => string.IsNullOrWhiteSpace(value) ||
                SortOptions.Contains(value, StringComparer.OrdinalIgnoreCase))
            .WithErrorCode("Catalog.SortInvalid");
        RuleFor(query => query.Format)
            .Must(value => string.IsNullOrWhiteSpace(value) ||
                (Enum.TryParse<BookFormat>(value, ignoreCase: true, out var format) &&
                 Enum.IsDefined(format)))
            .WithErrorCode("Catalog.FormatInvalid");
    }
}

public sealed record BookPageResponse(PagedResult<BookCardResponse> Page);

public interface ICatalogService
{
    Task<IReadOnlyList<CountryResponse>> GetCountriesAsync(string languageCode, CancellationToken cancellationToken);

    Task<IReadOnlyList<RegionResponse>> GetRegionsAsync(
        string countryCode,
        string languageCode,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CurrencyResponse>> GetCurrenciesAsync(CancellationToken cancellationToken);

    Task<HomeResponse> GetHomeAsync(
        string languageCode,
        string currencyCode,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CategoryResponse>> GetCategoriesAsync(
        string languageCode,
        CancellationToken cancellationToken);

    Task<CategoryResponse> GetCategoryAsync(Guid categoryId, string languageCode, CancellationToken cancellationToken);

    Task<BookPageResponse> GetBooksAsync(
        BookQuery query,
        string languageCode,
        string currencyCode,
        CancellationToken cancellationToken);

    Task<BookDetailsResponse> GetBookAsync(
        string idOrSlug,
        string languageCode,
        string currencyCode,
        CancellationToken cancellationToken);
}

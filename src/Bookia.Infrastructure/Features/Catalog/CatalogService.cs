using System.Text.Json;
using Bookia.Application.Abstractions.Time;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Catalog;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Infrastructure.Features.Catalog;

public sealed class CatalogService(
    BookiaDbContext dbContext,
    IDateTimeProvider dateTimeProvider) : ICatalogService
{
    private static readonly string[] SupportedSorts =
        ["PriceAsc", "PriceDesc", "Newest", "BestSelling", "TopRated"];

    public async Task<IReadOnlyList<CountryResponse>> GetCountriesAsync(
        string languageCode,
        CancellationToken cancellationToken)
    {
        var countries = await dbContext.Countries.AsNoTracking()
            .Where(country => country.IsEnabled)
            .OrderBy(country => country.Name)
            .ToListAsync(cancellationToken);
        return countries.Select(country => new CountryResponse(
            country.Id,
            country.IsoAlpha2Code,
            LocalizedName(country.Name, country.LocalizedNamesJson, languageCode),
            country.PhonePrefix ?? string.Empty,
            country.DefaultCurrencyCode)).ToArray();
    }

    public async Task<IReadOnlyList<CurrencyResponse>> GetCurrenciesAsync(CancellationToken cancellationToken)
    {
        return await dbContext.Currencies.AsNoTracking()
            .Where(currency => currency.IsEnabled)
            .OrderBy(currency => currency.Code)
            .Select(currency => new CurrencyResponse(
                currency.Code,
                currency.DisplayName,
                currency.Symbol,
                currency.DecimalDigits))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RegionResponse>> GetRegionsAsync(
        string countryCode,
        string languageCode,
        CancellationToken cancellationToken)
    {
        string normalizedCode = countryCode.Trim().ToUpperInvariant();
        var country = await dbContext.Countries.AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.IsoAlpha2Code == normalizedCode && item.IsEnabled,
                cancellationToken)
            ?? throw new NotFoundException("Country", countryCode);
        var regions = await dbContext.Regions.AsNoTracking()
            .Where(region => region.CountryId == country.Id && region.IsEnabled)
            .OrderBy(region => region.Name)
            .ToListAsync(cancellationToken);
        return regions.Select(region => new RegionResponse(
            region.Id,
            region.Code,
            LocalizedName(region.Name, region.LocalizedNamesJson, languageCode))).ToArray();
    }

    public async Task<HomeResponse> GetHomeAsync(
        string languageCode,
        string currencyCode,
        CancellationToken cancellationToken)
    {
        currencyCode = await ValidateCurrencyAsync(currencyCode, cancellationToken);
        var now = dateTimeProvider.UtcNow;
        var bannerRows = await dbContext.Banners.AsNoTracking()
            .Where(banner => banner.IsActive &&
                (!banner.StartsAtUtc.HasValue || banner.StartsAtUtc <= now) &&
                (!banner.EndsAtUtc.HasValue || banner.EndsAtUtc >= now))
            .OrderBy(banner => banner.DisplayOrder)
            .ToListAsync(cancellationToken);
        var bannerIds = bannerRows.Select(banner => banner.Id).ToArray();
        var bannerTranslations = await dbContext.BannerTranslations.AsNoTracking()
            .Where(translation => bannerIds.Contains(translation.BannerId))
            .ToListAsync(cancellationToken);
        var banners = bannerRows.Select(banner =>
        {
            var title = SelectTranslation(
                bannerTranslations.Where(translation => translation.BannerId == banner.Id),
                languageCode)?.Title ?? banner.Title;
            return new BannerResponse(
                banner.Id,
                title,
                banner.ImageStorageKey,
                banner.TargetType.ToString(),
                banner.TargetId,
                banner.TargetUrl,
                banner.DisplayOrder);
        }).ToArray();

        var categories = await GetCategoriesAsync(languageCode, cancellationToken);
        var bestSellerIds = await dbContext.Books.AsNoTracking()
            .Where(book => book.IsActive && book.IsPublished)
            .OrderByDescending(book => book.SalesCount)
            .ThenByDescending(book => book.CreatedAtUtc)
            .Select(book => book.Id)
            .Take(10)
            .ToListAsync(cancellationToken);
        var newArrivalIds = await dbContext.Books.AsNoTracking()
            .Where(book => book.IsActive && book.IsPublished)
            .OrderByDescending(book => book.PublicationDate)
            .ThenByDescending(book => book.CreatedAtUtc)
            .Select(book => book.Id)
            .Take(10)
            .ToListAsync(cancellationToken);
        var bestSellers = await GetCardsByIdsAsync(bestSellerIds, languageCode, currencyCode, cancellationToken);
        var newArrivals = await GetCardsByIdsAsync(newArrivalIds, languageCode, currencyCode, cancellationToken);
        return new HomeResponse(languageCode, currencyCode, banners, categories, bestSellers, newArrivals);
    }

    public async Task<IReadOnlyList<CategoryResponse>> GetCategoriesAsync(
        string languageCode,
        CancellationToken cancellationToken)
    {
        var categories = await dbContext.Categories.AsNoTracking()
            .Where(category => category.IsActive)
            .OrderBy(category => category.DisplayOrder)
            .ThenBy(category => category.Slug)
            .ToListAsync(cancellationToken);
        return await BuildCategoryTreeAsync(categories, languageCode, cancellationToken);
    }

    public async Task<CategoryResponse> GetCategoryAsync(
        Guid categoryId,
        string languageCode,
        CancellationToken cancellationToken)
    {
        var categories = await dbContext.Categories.AsNoTracking()
            .Where(category => category.IsActive)
            .OrderBy(category => category.DisplayOrder)
            .ToListAsync(cancellationToken);
        var tree = await BuildCategoryTreeAsync(categories, languageCode, cancellationToken);
        return FindCategory(tree, categoryId)
            ?? throw new NotFoundException("Category", categoryId);
    }

    public async Task<BookPageResponse> GetBooksAsync(
        BookQuery query,
        string languageCode,
        string currencyCode,
        CancellationToken cancellationToken)
    {
        ValidateBookQuery(query);
        currencyCode = await ValidateCurrencyAsync(currencyCode, cancellationToken);
        var booksQuery = dbContext.Books.AsNoTracking()
            .Where(book => book.IsActive && book.IsPublished);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            string search = query.Search.Trim();
            booksQuery = booksQuery.Where(book =>
                (book.Isbn13 != null && book.Isbn13.Contains(search)) ||
                dbContext.BookTranslations.Any(translation =>
                    translation.BookId == book.Id && translation.Title.Contains(search)) ||
                dbContext.BookAuthors.Any(link =>
                    link.BookId == book.Id && dbContext.Authors.Any(author =>
                        author.Id == link.AuthorId && author.Name != null && author.Name.Contains(search))));
        }

        if (query.CategoryId is Guid categoryId)
        {
            booksQuery = booksQuery.Where(book => book.CategoryId == categoryId);
        }

        if (query.AuthorId is Guid authorId)
        {
            booksQuery = booksQuery.Where(book => dbContext.BookAuthors.Any(
                link => link.BookId == book.Id && link.AuthorId == authorId));
        }

        if (query.PublisherId is Guid publisherId)
        {
            booksQuery = booksQuery.Where(book => book.PublisherId == publisherId);
        }

        if (!string.IsNullOrWhiteSpace(query.Format))
        {
            var format = ParseFormat(query.Format);
            booksQuery = booksQuery.Where(book => dbContext.BookVariants.Any(
                variant => variant.BookId == book.Id && variant.IsActive && variant.Format == format));
        }

        if (query.InStock == true)
        {
            booksQuery = booksQuery.Where(book =>
                dbContext.BookVariants.Any(variant =>
                    variant.BookId == book.Id && variant.IsActive &&
                    (variant.ProductType == ProductType.Digital ||
                     dbContext.Inventories.Any(inventory =>
                         inventory.BookVariantId == variant.Id &&
                         inventory.QuantityOnHand > inventory.QuantityReserved))));
        }
        else if (query.InStock == false)
        {
            booksQuery = booksQuery.Where(book =>
                !dbContext.BookVariants.Any(variant =>
                    variant.BookId == book.Id && variant.IsActive &&
                    (variant.ProductType == ProductType.Digital ||
                     dbContext.Inventories.Any(inventory =>
                         inventory.BookVariantId == variant.Id &&
                         inventory.QuantityOnHand > inventory.QuantityReserved))));
        }

        var sort = NormalizeSort(query.Sort);
        if (sort == "BestSelling")
        {
            booksQuery = booksQuery.OrderByDescending(book => book.SalesCount)
                .ThenByDescending(book => book.CreatedAtUtc);
        }
        else if (sort == "TopRated")
        {
            booksQuery = booksQuery.OrderByDescending(book => book.AverageRating)
                .ThenByDescending(book => book.ReviewCount);
        }
        else if (sort == "Newest")
        {
            booksQuery = booksQuery.OrderByDescending(book => book.PublicationDate)
                .ThenByDescending(book => book.CreatedAtUtc);
        }

        var candidates = await booksQuery.ToListAsync(cancellationToken);
        var cards = await GetCardsByIdsAsync(
            candidates.Select(book => book.Id).ToArray(),
            languageCode,
            currencyCode,
            cancellationToken);
        IEnumerable<BookCardResponse> result = cards;

        if (query.MinPrice.HasValue)
        {
            result = result.Where(book => book.Price >= query.MinPrice);
        }

        if (query.MaxPrice.HasValue)
        {
            result = result.Where(book => book.Price <= query.MaxPrice);
        }

        if (sort == "PriceAsc")
        {
            result = result.OrderBy(book => book.Price ?? decimal.MaxValue);
        }
        else if (sort == "PriceDesc")
        {
            result = result.OrderByDescending(book => book.Price ?? decimal.MinValue);
        }

        var filtered = result.ToArray();
        int totalCount = filtered.Length;
        var pageItems = filtered
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToArray();
        return new BookPageResponse(PagedResult<BookCardResponse>.Create(
            pageItems,
            query.Page,
            query.PageSize,
            totalCount));
    }

    public async Task<BookDetailsResponse> GetBookAsync(
        string idOrSlug,
        string languageCode,
        string currencyCode,
        CancellationToken cancellationToken)
    {
        currencyCode = await ValidateCurrencyAsync(currencyCode, cancellationToken);
        var bookQuery = dbContext.Books.AsNoTracking()
            .Where(book => book.IsActive && book.IsPublished);
        if (Guid.TryParse(idOrSlug, out var bookId))
        {
            bookQuery = bookQuery.Where(book => book.Id == bookId);
        }
        else
        {
            bookQuery = bookQuery.Where(book => book.Slug == idOrSlug);
        }

        var book = await bookQuery.SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Book", idOrSlug);
        var translations = await dbContext.BookTranslations.AsNoTracking()
            .Where(item => item.BookId == book.Id)
            .OrderBy(item => item.LanguageCode)
            .ToListAsync(cancellationToken);
        var translation = SelectTranslation(translations, languageCode);
        var authors = await GetAuthorNamesAsync([book.Id], cancellationToken);
        string? publisher = book.PublisherId.HasValue
            ? await dbContext.Publishers.AsNoTracking()
                .Where(item => item.Id == book.PublisherId)
                .Select(item => item.Name)
                .SingleOrDefaultAsync(cancellationToken)
            : null;
        string? categoryName = book.CategoryId.HasValue
            ? await GetCategoryNameAsync(book.CategoryId.Value, languageCode, cancellationToken)
            : null;
        var images = await dbContext.BookImages.AsNoTracking()
            .Where(image => image.BookId == book.Id)
            .OrderBy(image => image.DisplayOrder)
            .Select(image => new BookImageResponse(
                image.StorageKey,
                image.AltText,
                image.DisplayOrder,
                image.IsCover))
            .ToListAsync(cancellationToken);
        var variants = await dbContext.BookVariants.AsNoTracking()
            .Where(variant => variant.BookId == book.Id && variant.IsActive)
            .OrderBy(variant => variant.Format)
            .ToListAsync(cancellationToken);
        var pricing = await GetVariantPricesAsync(
            variants.Select(variant => variant.Id).ToArray(),
            currencyCode,
            cancellationToken);
        var stock = await GetStockAsync(variants.Select(variant => variant.Id).ToArray(), cancellationToken);
        var variantResponses = variants.Select(variant =>
        {
            bool inStock = IsInStock(variant, stock);
            return new BookVariantResponse(
                variant.Id,
                variant.Sku,
                FormatName(variant.Format),
                variant.ProductType.ToString(),
                pricing.GetValueOrDefault(variant.Id),
                inStock,
                inStock ? "InStock" : "OutOfStock");
        }).ToArray();

        return new BookDetailsResponse(
            book.Id,
            book.Slug,
            book.Isbn13,
            translation?.Title ?? book.Slug,
            translation?.Description,
            book.LanguageCode,
            book.ProductType.ToString(),
            book.PublicationDate,
            book.PageCount,
            book.AverageRating,
            book.ReviewCount,
            book.SalesCount,
            publisher,
            categoryName,
            authors.GetValueOrDefault(book.Id) ?? [],
            images,
            variantResponses,
            translations.Select(item => new BookTranslationResponse(
                item.LanguageCode,
                item.Title,
                item.Description,
                item.SeoTitle,
                item.SeoDescription)).ToArray(),
            currencyCode);
    }

    private async Task<IReadOnlyList<BookCardResponse>> GetCardsByIdsAsync(
        IReadOnlyCollection<Guid> ids,
        string languageCode,
        string currencyCode,
        CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var books = await dbContext.Books.AsNoTracking()
            .Where(book => ids.Contains(book.Id) && book.IsActive && book.IsPublished)
            .ToListAsync(cancellationToken);
        var translations = await dbContext.BookTranslations.AsNoTracking()
            .Where(translation => ids.Contains(translation.BookId))
            .ToListAsync(cancellationToken);
        var translationByBook = translations
            .GroupBy(translation => translation.BookId)
            .ToDictionary(
                group => group.Key,
                group => SelectTranslation(group, languageCode));
        var authors = await GetAuthorNamesAsync(ids, cancellationToken);
        var publisherIds = books.Where(book => book.PublisherId.HasValue)
            .Select(book => book.PublisherId!.Value)
            .Distinct()
            .ToArray();
        var publishers = await dbContext.Publishers.AsNoTracking()
            .Where(publisher => publisherIds.Contains(publisher.Id))
            .ToDictionaryAsync(publisher => publisher.Id, publisher => publisher.Name, cancellationToken);
        var categoryIds = books.Where(book => book.CategoryId.HasValue)
            .Select(book => book.CategoryId!.Value)
            .Distinct()
            .ToArray();
        var categoryNames = await GetCategoryNamesAsync(categoryIds, languageCode, cancellationToken);
        var images = await dbContext.BookImages.AsNoTracking()
            .Where(image => ids.Contains(image.BookId))
            .OrderBy(image => image.DisplayOrder)
            .ToListAsync(cancellationToken);
        var variants = await dbContext.BookVariants.AsNoTracking()
            .Where(variant => ids.Contains(variant.BookId) && variant.IsActive)
            .ToListAsync(cancellationToken);
        var prices = await GetVariantPricesAsync(
            variants.Select(variant => variant.Id).ToArray(),
            currencyCode,
            cancellationToken);
        var stock = await GetStockAsync(variants.Select(variant => variant.Id).ToArray(), cancellationToken);
        var variantsByBook = variants.GroupBy(variant => variant.BookId)
            .ToDictionary(group => group.Key, group => group.ToArray());
        var imagesByBook = images.GroupBy(image => image.BookId)
            .ToDictionary(group => group.Key, group => group.OrderBy(image => image.DisplayOrder).ToArray());

        var cardsById = books.Select(book =>
        {
            var bookVariants = variantsByBook.GetValueOrDefault(book.Id) ?? [];
            var pricesForBook = bookVariants
                .Select(variant => prices.GetValueOrDefault(variant.Id))
                .Where(price => price.HasValue)
                .Select(price => price!.Value)
                .ToArray();
            string? categoryName = book.CategoryId is Guid categoryId &&
                categoryNames.TryGetValue(categoryId, out var name)
                    ? name
                    : null;
            string? publisherName = book.PublisherId is Guid publisherId &&
                publishers.TryGetValue(publisherId, out var publisherNameValue)
                    ? publisherNameValue
                    : null;
            string? cover = imagesByBook.TryGetValue(book.Id, out var bookImages)
                ? bookImages.FirstOrDefault(image => image.IsCover)?.StorageKey ??
                    bookImages.FirstOrDefault()?.StorageKey
                : null;
            bool inStock = bookVariants.Any(variant => IsInStock(variant, stock));
            return new BookCardResponse(
                book.Id,
                book.Slug,
                translationByBook.GetValueOrDefault(book.Id)?.Title ?? book.Slug,
                book.Isbn13,
                authors.GetValueOrDefault(book.Id) ?? [],
                publisherName,
                categoryName,
                book.ProductType.ToString(),
                cover,
                pricesForBook.Length == 0 ? null : pricesForBook.Min(),
                currencyCode,
                bookVariants.Select(variant => FormatName(variant.Format)).Distinct().ToArray(),
                inStock,
                inStock ? "InStock" : "OutOfStock",
                book.AverageRating,
                book.ReviewCount);
        }).ToDictionary(card => card.Id);
        return ids.Where(cardsById.ContainsKey).Select(id => cardsById[id]).ToArray();
    }

    private async Task<Dictionary<Guid, decimal?>> GetVariantPricesAsync(
        IReadOnlyCollection<Guid> variantIds,
        string currencyCode,
        CancellationToken cancellationToken)
    {
        if (variantIds.Count == 0)
        {
            return [];
        }

        var priceRows = await dbContext.BookVariantPrices.AsNoTracking()
            .Where(price => variantIds.Contains(price.BookVariantId))
            .ToListAsync(cancellationToken);
        var rates = await dbContext.ExchangeRates.AsNoTracking()
            .Where(rate => rate.QuoteCurrencyCode == currencyCode &&
                rate.IsActive &&
                rate.EffectiveAtUtc <= dateTimeProvider.UtcNow)
            .OrderByDescending(rate => rate.EffectiveAtUtc)
            .ToListAsync(cancellationToken);
        var rateByBaseCurrency = rates.GroupBy(rate => rate.BaseCurrencyCode)
            .ToDictionary(group => group.Key, group => group.First().Rate);

        return priceRows.GroupBy(price => price.BookVariantId)
            .ToDictionary(
                group => group.Key,
                group =>
                {
                    var exact = group.FirstOrDefault(price => price.CurrencyCode == currencyCode);
                    if (exact is not null)
                    {
                        return (decimal?)exact.Amount;
                    }

                    var convertible = group
                        .Where(price => rateByBaseCurrency.ContainsKey(price.CurrencyCode))
                        .Select(price => price.Amount * rateByBaseCurrency[price.CurrencyCode])
                        .Cast<decimal?>()
                        .FirstOrDefault();
                    return convertible.HasValue ? decimal.Round(convertible.Value, 2) : null;
                });
    }

    private async Task<Dictionary<Guid, int>> GetStockAsync(
        IReadOnlyCollection<Guid> variantIds,
        CancellationToken cancellationToken)
    {
        return await dbContext.Inventories.AsNoTracking()
            .Where(inventory => variantIds.Contains(inventory.BookVariantId) &&
                dbContext.Warehouses.Any(warehouse =>
                    warehouse.Id == inventory.WarehouseId && warehouse.IsActive))
            .GroupBy(inventory => inventory.BookVariantId)
            .Select(group => new
            {
                VariantId = group.Key,
                Available = group.Sum(item => item.QuantityOnHand - item.QuantityReserved)
            })
            .ToDictionaryAsync(item => item.VariantId, item => item.Available, cancellationToken);
    }

    private async Task<Dictionary<Guid, IReadOnlyList<string>>> GetAuthorNamesAsync(
        IReadOnlyCollection<Guid> bookIds,
        CancellationToken cancellationToken)
    {
        var rows = await (
            from link in dbContext.BookAuthors.AsNoTracking()
            join author in dbContext.Authors.AsNoTracking() on link.AuthorId equals author.Id
            where bookIds.Contains(link.BookId)
            orderby link.SortOrder
            select new { link.BookId, author.Name, author.Slug }
        ).ToListAsync(cancellationToken);
        return rows.GroupBy(row => row.BookId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group
                    .Select(row => string.IsNullOrWhiteSpace(row.Name) ? row.Slug : row.Name)
                    .ToArray());
    }

    private async Task<IReadOnlyList<CategoryResponse>> BuildCategoryTreeAsync(
        IReadOnlyList<Category> categories,
        string languageCode,
        CancellationToken cancellationToken)
    {
        var categoryIds = categories.Select(category => category.Id).ToArray();
        var translations = await dbContext.CategoryTranslations.AsNoTracking()
            .Where(translation => categoryIds.Contains(translation.CategoryId))
            .ToListAsync(cancellationToken);
        var translated = translations.GroupBy(translation => translation.CategoryId)
            .ToDictionary(group => group.Key, group => SelectTranslation(group, languageCode));
        var counts = await dbContext.Books.AsNoTracking()
            .Where(book => book.IsActive && book.IsPublished && book.CategoryId.HasValue)
            .GroupBy(book => book.CategoryId!.Value)
            .Select(group => new { CategoryId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.CategoryId, item => item.Count, cancellationToken);
        var childrenByParent = categories.GroupBy(category => category.ParentCategoryId ?? Guid.Empty)
            .ToDictionary(group => group.Key, group => group.ToArray());

        IReadOnlyList<CategoryResponse> Build(Guid? parentId) =>
            childrenByParent.TryGetValue(parentId ?? Guid.Empty, out var children)
                ? children.Select(category =>
                {
                    var translation = translated.GetValueOrDefault(category.Id);
                    return new CategoryResponse(
                        category.Id,
                        category.Slug,
                        translation?.Name ?? category.Slug,
                        translation?.Description,
                        counts.GetValueOrDefault(category.Id),
                        Build(category.Id));
                }).ToArray()
                : [];

        return Build(null);
    }

    private async Task<Dictionary<Guid, string>> GetCategoryNamesAsync(
        IReadOnlyCollection<Guid> categoryIds,
        string languageCode,
        CancellationToken cancellationToken)
    {
        var categories = await dbContext.Categories.AsNoTracking()
            .Where(category => categoryIds.Contains(category.Id))
            .ToDictionaryAsync(category => category.Id, category => category.Slug, cancellationToken);
        var translations = await dbContext.CategoryTranslations.AsNoTracking()
            .Where(translation => categoryIds.Contains(translation.CategoryId))
            .ToListAsync(cancellationToken);
        var selected = translations.GroupBy(translation => translation.CategoryId)
            .ToDictionary(group => group.Key, group => SelectTranslation(group, languageCode)?.Name);
        foreach (var (id, name) in selected.Where(item => !string.IsNullOrWhiteSpace(item.Value)))
        {
            categories[id] = name!;
        }

        return categories;
    }

    private async Task<string?> GetCategoryNameAsync(
        Guid categoryId,
        string languageCode,
        CancellationToken cancellationToken)
    {
        var names = await GetCategoryNamesAsync([categoryId], languageCode, cancellationToken);
        return names.GetValueOrDefault(categoryId);
    }

    private static BookTranslation? SelectTranslation(
        IEnumerable<BookTranslation> translations,
        string languageCode)
    {
        var items = translations.ToArray();
        return items.FirstOrDefault(item =>
                item.LanguageCode.Equals(languageCode, StringComparison.OrdinalIgnoreCase)) ??
            items.FirstOrDefault(item =>
                item.LanguageCode.Equals("en", StringComparison.OrdinalIgnoreCase)) ??
            items.FirstOrDefault();
    }

    private static CategoryTranslation? SelectTranslation(
        IEnumerable<CategoryTranslation> translations,
        string languageCode)
    {
        var items = translations.ToArray();
        return items.FirstOrDefault(item =>
                item.LanguageCode.Equals(languageCode, StringComparison.OrdinalIgnoreCase)) ??
            items.FirstOrDefault(item =>
                item.LanguageCode.Equals("en", StringComparison.OrdinalIgnoreCase)) ??
            items.FirstOrDefault();
    }

    private static BannerTranslation? SelectTranslation(
        IEnumerable<BannerTranslation> translations,
        string languageCode)
    {
        var items = translations.ToArray();
        return items.FirstOrDefault(item =>
                item.LanguageCode.Equals(languageCode, StringComparison.OrdinalIgnoreCase)) ??
            items.FirstOrDefault(item =>
                item.LanguageCode.Equals("en", StringComparison.OrdinalIgnoreCase)) ??
            items.FirstOrDefault();
    }

    private async Task<string> ValidateCurrencyAsync(string currencyCode, CancellationToken cancellationToken)
    {
        string normalized = currencyCode.Trim().ToUpperInvariant();
        if (!await dbContext.Currencies.AnyAsync(
                currency => currency.Code == normalized && currency.IsEnabled,
                cancellationToken))
        {
            throw new DomainValidationException(
                "currency",
                "The requested currency is unavailable.",
                "Catalog.CurrencyUnavailable");
        }

        return normalized;
    }

    private static void ValidateBookQuery(BookQuery query)
    {
        if (query.Page < 1 || query.PageSize is < 1 or > 100)
        {
            throw new DomainValidationException(
                "page",
                "Page must be at least 1 and pageSize must be between 1 and 100.",
                "Catalog.PaginationInvalid");
        }

        if (query.MinPrice < 0 || query.MaxPrice < 0 ||
            (query.MinPrice.HasValue && query.MaxPrice.HasValue && query.MinPrice > query.MaxPrice))
        {
            throw new DomainValidationException(
                "minPrice",
                "The price range is invalid.",
                "Catalog.PriceRangeInvalid");
        }

        if (!string.IsNullOrWhiteSpace(query.Sort) &&
            !SupportedSorts.Contains(query.Sort, StringComparer.OrdinalIgnoreCase))
        {
            throw new DomainValidationException(
                "sort",
                "The requested sort order is not supported.",
                "Catalog.SortInvalid");
        }

        if (!string.IsNullOrWhiteSpace(query.Format))
        {
            _ = ParseFormat(query.Format);
        }

        if (!string.IsNullOrWhiteSpace(query.Search) && query.Search.Length > 200)
        {
            throw new DomainValidationException("search", "Search text cannot exceed 200 characters.");
        }
    }

    private static BookFormat ParseFormat(string value)
    {
        if (Enum.TryParse<BookFormat>(value, ignoreCase: true, out var format) &&
            Enum.IsDefined(format))
        {
            return format;
        }

        throw new DomainValidationException(
            "format",
            "The requested book format is not supported.",
            "Catalog.FormatInvalid");
    }

    private static string NormalizeSort(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "Newest";
        }

        return SupportedSorts.First(sort => sort.Equals(value, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsInStock(BookVariant variant, IReadOnlyDictionary<Guid, int> stock) =>
        variant.ProductType == ProductType.Digital ||
        stock.GetValueOrDefault(variant.Id) > 0;

    private static string FormatName(BookFormat format) =>
        format switch
        {
            BookFormat.Pdf => "PDF",
            BookFormat.Epub => "EPUB",
            _ => format.ToString()
        };

    private static CategoryResponse? FindCategory(IEnumerable<CategoryResponse> categories, Guid id)
    {
        foreach (var category in categories)
        {
            if (category.Id == id)
            {
                return category;
            }

            var child = FindCategory(category.Children, id);
            if (child is not null)
            {
                return child;
            }
        }

        return null;
    }

    private static string LocalizedName(string fallbackName, string? namesJson, string languageCode)
    {
        if (string.IsNullOrWhiteSpace(namesJson))
        {
            return fallbackName;
        }

        try
        {
            var names = JsonSerializer.Deserialize<Dictionary<string, string>>(namesJson);
            if (names is not null &&
                names.TryGetValue(languageCode, out var localized) &&
                !string.IsNullOrWhiteSpace(localized))
            {
                return localized;
            }
        }
        catch (JsonException)
        {
            return fallbackName;
        }

        return fallbackName;
    }
}

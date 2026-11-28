using Bookia.Application.Abstractions.Pricing;
using Bookia.Application.Features.Shopping;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Infrastructure.Features.Shopping;

public sealed class WishlistService(
    BookiaDbContext dbContext,
    IPriceConversionService priceConversionService) : IWishlistService
{
    public async Task<WishlistResponse> GetAsync(
        Guid userId,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken)
    {
        var wishlist = await dbContext.Wishlists.AsNoTracking()
            .SingleOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        string currency = await ResolveCurrencyAsync(userId, currencyCode, cancellationToken);
        if (wishlist is null)
        {
            return new WishlistResponse(currency, []);
        }

        var rows = await (
            from item in dbContext.WishlistItems.AsNoTracking()
            join variant in dbContext.BookVariants.AsNoTracking() on item.BookVariantId equals (Guid?)variant.Id
            join book in dbContext.Books.AsNoTracking() on variant.BookId equals book.Id
            where item.WishlistId == wishlist.Id && item.BookVariantId.HasValue
            select new
            {
                VariantId = variant.Id,
                variant.BookId,
                variant.Sku,
                variant.Format,
                variant.ProductType,
                BookTitle = book.Slug
            }).ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return new WishlistResponse(currency, []);
        }

        var bookIds = rows.Select(row => row.BookId).Distinct().ToArray();
        var translations = await dbContext.BookTranslations.AsNoTracking()
            .Where(item => bookIds.Contains(item.BookId))
            .ToListAsync(cancellationToken);
        var titles = rows.ToDictionary(
            row => row.VariantId,
            row => translations.FirstOrDefault(item =>
                item.BookId == row.BookId &&
                item.LanguageCode == languageCode)?.Title ?? row.BookTitle);
        var prices = await priceConversionService.GetVariantPricesAsync(
            rows.Select(row => row.VariantId).ToArray(),
            currency,
            cancellationToken);
        var stock = await GetAvailableStockAsync(rows.Select(row => row.VariantId).ToArray(), cancellationToken);

        return new WishlistResponse(
            currency,
            rows.Select(row =>
            {
                int? available = row.ProductType == ProductType.Digital
                    ? null
                    : stock.GetValueOrDefault(row.VariantId);
                bool inStock = row.ProductType == ProductType.Digital || available > 0;
                return new WishlistItemResponse(
                    row.VariantId,
                    row.BookId,
                    titles[row.VariantId],
                    row.Sku,
                    row.Format.ToString(),
                    prices.GetValueOrDefault(row.VariantId),
                    currency,
                    available,
                    inStock);
            }).ToArray());
    }

    public async Task AddAsync(Guid userId, Guid bookVariantId, CancellationToken cancellationToken)
    {
        var variant = await dbContext.BookVariants.AsNoTracking()
            .Where(item => item.Id == bookVariantId && item.IsActive)
            .Join(dbContext.Books.AsNoTracking(),
                item => item.BookId,
                book => book.Id,
                (item, book) => new { book.IsActive, book.IsPublished })
            .SingleOrDefaultAsync(cancellationToken);
        if (variant is null || !variant.IsActive || !variant.IsPublished)
        {
            throw new NotFoundException("Book variant", bookVariantId);
        }

        var wishlist = await dbContext.Wishlists
            .SingleOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        if (wishlist is null)
        {
            wishlist = new Wishlist { UserId = userId };
            dbContext.Wishlists.Add(wishlist);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        if (!await dbContext.WishlistItems.AnyAsync(
                item => item.WishlistId == wishlist.Id && item.BookVariantId == bookVariantId,
                cancellationToken))
        {
            dbContext.WishlistItems.Add(new WishlistItem
            {
                WishlistId = wishlist.Id,
                BookVariantId = bookVariantId,
                AddedAtUtc = DateTimeOffset.UtcNow
            });
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task RemoveAsync(Guid userId, Guid bookVariantId, CancellationToken cancellationToken)
    {
        var item = await (
            from wishlist in dbContext.Wishlists
            join wishlistItem in dbContext.WishlistItems on wishlist.Id equals wishlistItem.WishlistId
            where wishlist.UserId == userId && wishlistItem.BookVariantId == bookVariantId
            select wishlistItem).SingleOrDefaultAsync(cancellationToken);
        if (item is null)
        {
            return;
        }

        dbContext.WishlistItems.Remove(item);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<string> ResolveCurrencyAsync(
        Guid userId,
        string? requestedCurrency,
        CancellationToken cancellationToken)
    {
        string preferred = await dbContext.Users.AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => user.PreferredCurrencyCode)
            .SingleAsync(cancellationToken);
        string code = string.IsNullOrWhiteSpace(requestedCurrency)
            ? preferred
            : requestedCurrency.Trim().ToUpperInvariant();
        bool enabled = await dbContext.Currencies.AsNoTracking()
            .AnyAsync(currency => currency.Code == code && currency.IsEnabled, cancellationToken);
        if (!enabled)
        {
            throw new DomainValidationException(
                "currencyCode",
                $"Currency '{code}' is not available.",
                "Localization.CurrencyUnavailable");
        }

        return code;
    }

    private async Task<Dictionary<Guid, int>> GetAvailableStockAsync(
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
}

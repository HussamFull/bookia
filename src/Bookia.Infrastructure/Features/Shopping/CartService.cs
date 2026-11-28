using System.Data;
using Bookia.Application.Abstractions.Pricing;
using Bookia.Application.Abstractions.Time;
using Bookia.Application.Features.Shopping;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Infrastructure.Features.Shopping;

public sealed class CartService(
    BookiaDbContext dbContext,
    IPriceConversionService priceConversionService,
    IDateTimeProvider dateTimeProvider) : ICartService
{
    private const int MaximumQuantity = 99;

    public async Task<CartResponse> GetAsync(
        Guid userId,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken)
    {
        var cart = await GetOrCreateCartAsync(userId, currencyCode, cancellationToken);
        return await BuildResponseAsync(cart, userId, languageCode, cancellationToken);
    }

    public async Task<CartResponse> AddItemAsync(
        Guid userId,
        AddCartItemRequest request,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken)
    {
        ValidateQuantity(request.Quantity);
        var variant = await GetPurchasableVariantAsync(request.BookVariantId, cancellationToken);
        if (variant.ProductType == ProductType.Digital && request.Quantity != 1)
        {
            throw new DomainValidationException(
                "quantity",
                "Digital book variants can only be added with quantity 1.",
                "Cart.DigitalQuantityInvalid");
        }

        var cart = await GetOrCreateCartAsync(userId, currencyCode, cancellationToken);
        var existing = await dbContext.CartItems.SingleOrDefaultAsync(
            item => item.CartId == cart.Id && item.BookVariantId == request.BookVariantId,
            cancellationToken);
        int nextQuantity = variant.ProductType == ProductType.Digital
            ? 1
            : (existing?.Quantity ?? 0) + request.Quantity;
        await ValidateStockAsync(variant, nextQuantity, cancellationToken);
        decimal? price = await GetPriceAsync(request.BookVariantId, cart.CurrencyCode, cancellationToken);
        if (price is null)
        {
            throw new DomainValidationException(
                "currencyCode",
                "A current price is not available for this book in the selected currency.",
                "Cart.PriceUnavailable");
        }

        if (existing is null)
        {
            existing = new CartItem
            {
                CartId = cart.Id,
                BookVariantId = request.BookVariantId,
                Quantity = nextQuantity,
                LastKnownUnitPrice = price,
                LastKnownCurrencyCode = cart.CurrencyCode
            };
            dbContext.CartItems.Add(existing);
        }
        else
        {
            existing.Quantity = nextQuantity;
            existing.LastKnownUnitPrice = price;
            existing.LastKnownCurrencyCode = cart.CurrencyCode;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return await BuildResponseAsync(cart, userId, languageCode, cancellationToken);
    }

    public async Task<CartResponse> UpdateItemAsync(
        Guid userId,
        Guid itemId,
        int quantity,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken)
    {
        var cart = await GetOrCreateCartAsync(userId, currencyCode, cancellationToken);
        var item = await dbContext.CartItems
            .SingleOrDefaultAsync(row => row.Id == itemId && row.CartId == cart.Id, cancellationToken)
            ?? throw new NotFoundException("Cart item", itemId);

        if (quantity == 0)
        {
            dbContext.CartItems.Remove(item);
        }
        else
        {
            ValidateQuantity(quantity);
            var variant = await GetPurchasableVariantAsync(item.BookVariantId, cancellationToken);
            if (variant.ProductType == ProductType.Digital && quantity != 1)
            {
                throw new DomainValidationException(
                    "quantity",
                    "Digital book variants can only have quantity 1.",
                    "Cart.DigitalQuantityInvalid");
            }

            await ValidateStockAsync(variant, quantity, cancellationToken);
            item.Quantity = quantity;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return await BuildResponseAsync(cart, userId, languageCode, cancellationToken);
    }

    public async Task<CartResponse> RemoveItemAsync(
        Guid userId,
        Guid itemId,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken)
    {
        var cart = await GetOrCreateCartAsync(userId, currencyCode, cancellationToken);
        var item = await dbContext.CartItems
            .SingleOrDefaultAsync(row => row.Id == itemId && row.CartId == cart.Id, cancellationToken)
            ?? throw new NotFoundException("Cart item", itemId);
        dbContext.CartItems.Remove(item);
        await dbContext.SaveChangesAsync(cancellationToken);
        return await BuildResponseAsync(cart, userId, languageCode, cancellationToken);
    }

    public async Task<CartResponse> ClearAsync(
        Guid userId,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken)
    {
        var cart = await GetOrCreateCartAsync(userId, currencyCode, cancellationToken);
        var items = await dbContext.CartItems.Where(item => item.CartId == cart.Id).ToListAsync(cancellationToken);
        dbContext.CartItems.RemoveRange(items);
        cart.CouponId = null;
        await dbContext.SaveChangesAsync(cancellationToken);
        return await BuildResponseAsync(cart, userId, languageCode, cancellationToken);
    }

    public async Task<CartResponse> ApplyCouponAsync(
        Guid userId,
        string code,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Trim().Length > 80)
        {
            throw new DomainValidationException(
                "code",
                "A coupon code of up to 80 characters is required.",
                "Coupon.CodeInvalid");
        }

        var cart = await GetOrCreateCartAsync(userId, currencyCode, cancellationToken);
        var current = await BuildResponseAsync(cart, userId, languageCode, cancellationToken);
        if (current.Subtotal is null)
        {
            throw new DomainValidationException(
                "coupon",
                "The coupon cannot be applied while one or more cart prices are unavailable.",
                "Coupon.CartPriceUnavailable");
        }

        var coupon = await dbContext.Coupons.SingleOrDefaultAsync(
            item => item.Code == code.Trim().ToUpperInvariant(),
            cancellationToken)
            ?? throw new DomainValidationException("code", "The coupon code is not valid.", "Coupon.Invalid");
        var evaluation = await EvaluateCouponAsync(coupon, userId, current.Subtotal.Value, cart.CurrencyCode, cancellationToken);
        if (evaluation.Error is not null)
        {
            throw new DomainValidationException("code", evaluation.Error, evaluation.ErrorCode!);
        }

        cart.CouponId = coupon.Id;
        await dbContext.SaveChangesAsync(cancellationToken);
        return await BuildResponseAsync(cart, userId, languageCode, cancellationToken);
    }

    public async Task<CartResponse> RemoveCouponAsync(
        Guid userId,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken)
    {
        var cart = await GetOrCreateCartAsync(userId, currencyCode, cancellationToken);
        cart.CouponId = null;
        await dbContext.SaveChangesAsync(cancellationToken);
        return await BuildResponseAsync(cart, userId, languageCode, cancellationToken);
    }

    public async Task<CartResponse> MoveFromWishlistAsync(
        Guid userId,
        Guid bookVariantId,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken)
    {
        var strategy = dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);
            var wishlistItem = await (
                from wishlist in dbContext.Wishlists
                join item in dbContext.WishlistItems on wishlist.Id equals item.WishlistId
                where wishlist.UserId == userId && item.BookVariantId == bookVariantId
                select item).SingleOrDefaultAsync(cancellationToken)
                ?? throw new NotFoundException("Wishlist item", bookVariantId);

            var cart = await AddItemAsync(
                userId,
                new AddCartItemRequest(bookVariantId, 1),
                currencyCode,
                languageCode,
                cancellationToken);
            dbContext.WishlistItems.Remove(wishlistItem);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return cart;
        });
    }

    private async Task<Cart> GetOrCreateCartAsync(
        Guid userId,
        string? requestedCurrency,
        CancellationToken cancellationToken)
    {
        var cart = await dbContext.Carts
            .SingleOrDefaultAsync(item => item.UserId == userId && item.IsActive, cancellationToken);
        string preferredCurrency = await dbContext.Users.AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => user.PreferredCurrencyCode)
            .SingleAsync(cancellationToken);
        string currency = string.IsNullOrWhiteSpace(requestedCurrency)
            ? cart?.CurrencyCode ?? preferredCurrency
            : requestedCurrency.Trim().ToUpperInvariant();
        if (!await dbContext.Currencies.AsNoTracking()
                .AnyAsync(item => item.Code == currency && item.IsEnabled, cancellationToken))
        {
            throw new DomainValidationException(
                "currencyCode",
                $"Currency '{currency}' is not available.",
                "Localization.CurrencyUnavailable");
        }

        if (cart is null)
        {
            cart = new Cart { UserId = userId, CurrencyCode = currency };
            dbContext.Carts.Add(cart);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        else if (!string.Equals(cart.CurrencyCode, currency, StringComparison.Ordinal))
        {
            cart.CurrencyCode = currency;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return cart;
    }

    private async Task<CartResponse> BuildResponseAsync(
        Cart cart,
        Guid userId,
        string languageCode,
        CancellationToken cancellationToken)
    {
        var rows = await (
            from item in dbContext.CartItems
            join variant in dbContext.BookVariants on item.BookVariantId equals variant.Id
            join book in dbContext.Books on variant.BookId equals book.Id
            where item.CartId == cart.Id
            select new
            {
                Item = item,
                VariantId = variant.Id,
                variant.Sku,
                variant.Format,
                variant.ProductType,
                BookId = book.Id,
                BookTitle = book.Slug
            }).ToListAsync(cancellationToken);
        var bookIds = rows.Select(row => row.BookId).Distinct().ToArray();
        var translations = await dbContext.BookTranslations.AsNoTracking()
            .Where(item => bookIds.Contains(item.BookId))
            .ToListAsync(cancellationToken);
        var prices = await priceConversionService.GetVariantPricesAsync(
            rows.Select(row => row.VariantId).ToArray(),
            cart.CurrencyCode,
            cancellationToken);
        var stock = await GetAvailableStockAsync(rows.Select(row => row.VariantId).ToArray(), cancellationToken);
        var warnings = new HashSet<string>(StringComparer.Ordinal);
        var lines = new List<CartLineResponse>(rows.Count);
        bool allPricesAvailable = true;
        decimal subtotal = 0m;

        foreach (var row in rows)
        {
            decimal? price = prices.GetValueOrDefault(row.VariantId);
            bool priceChanged = price.HasValue &&
                row.Item.LastKnownCurrencyCode == cart.CurrencyCode &&
                row.Item.LastKnownUnitPrice.HasValue &&
                row.Item.LastKnownUnitPrice.Value != price.Value;
            if (!price.HasValue)
            {
                allPricesAvailable = false;
                warnings.Add("PriceUnavailable");
            }
            else
            {
                subtotal += price.Value * row.Item.Quantity;
                if (priceChanged)
                {
                    warnings.Add("PriceChanged");
                }

                row.Item.LastKnownUnitPrice = price;
                row.Item.LastKnownCurrencyCode = cart.CurrencyCode;
            }

            int? available = row.ProductType == ProductType.Digital
                ? null
                : stock.GetValueOrDefault(row.VariantId);
            bool inStock = row.ProductType == ProductType.Digital || available > 0;
            if (!inStock)
            {
                warnings.Add("OutOfStock");
            }
            else if (available.HasValue && available.Value < row.Item.Quantity)
            {
                warnings.Add("InsufficientStock");
            }

            string title = translations.FirstOrDefault(item =>
                item.BookId == row.BookId &&
                item.LanguageCode == languageCode)?.Title ?? row.BookTitle;
            lines.Add(new CartLineResponse(
                row.Item.Id,
                row.VariantId,
                title,
                row.Sku,
                row.Format.ToString(),
                row.Item.Quantity,
                price,
                price.HasValue ? price.Value * row.Item.Quantity : null,
                inStock,
                available,
                priceChanged));
        }

        if (dbContext.ChangeTracker.HasChanges())
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        decimal? subtotalValue = allPricesAvailable ? subtotal : null;
        decimal? discount = 0m;
        string? couponCode = null;
        if (cart.CouponId.HasValue)
        {
            var coupon = await dbContext.Coupons
                .SingleOrDefaultAsync(item => item.Id == cart.CouponId.Value, cancellationToken);
            if (coupon is null)
            {
                cart.CouponId = null;
                warnings.Add("CouponNoLongerValid");
            }
            else if (subtotalValue.HasValue)
            {
                var evaluation = await EvaluateCouponAsync(
                    coupon,
                    userId,
                    subtotalValue.Value,
                    cart.CurrencyCode,
                    cancellationToken);
                if (evaluation.Error is not null)
                {
                    cart.CouponId = null;
                    warnings.Add("CouponNoLongerValid");
                }
                else
                {
                    discount = evaluation.Discount;
                    couponCode = coupon.Code;
                }
            }
            else
            {
                discount = null;
                warnings.Add("CouponPriceUnavailable");
            }
        }

        if (dbContext.ChangeTracker.HasChanges())
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        decimal? grandTotal = subtotalValue.HasValue && discount.HasValue
            ? Math.Max(0m, subtotalValue.Value - discount.Value)
            : null;
        return new CartResponse(
            cart.Id,
            cart.CurrencyCode,
            lines,
            subtotalValue,
            discount,
            grandTotal,
            couponCode,
            warnings.ToArray());
    }

    private async Task<(decimal? Discount, string? Error, string? ErrorCode)> EvaluateCouponAsync(
        Coupon coupon,
        Guid userId,
        decimal subtotal,
        string currencyCode,
        CancellationToken cancellationToken)
    {
        var now = dateTimeProvider.UtcNow;
        if (!coupon.IsActive)
        {
            return (null, "The coupon is inactive.", "Coupon.Inactive");
        }

        if (coupon.StartsAtUtc > now)
        {
            return (null, "The coupon is not active yet.", "Coupon.NotStarted");
        }

        if (coupon.EndsAtUtc < now)
        {
            return (null, "The coupon has expired.", "Coupon.Expired");
        }

        if (coupon.MinimumSubtotal.HasValue && subtotal < coupon.MinimumSubtotal.Value)
        {
            return (null, "The cart subtotal does not meet the coupon minimum.", "Coupon.MinimumSubtotalNotMet");
        }

        if (coupon.TotalUsageLimit.HasValue && coupon.UsageCount >= coupon.TotalUsageLimit.Value)
        {
            return (null, "The coupon usage limit has been reached.", "Coupon.UsageLimitReached");
        }

        if (coupon.PerUserUsageLimit.HasValue)
        {
            int uses = await dbContext.CouponRedemptions.CountAsync(
                item => item.CouponId == coupon.Id && item.UserId == userId,
                cancellationToken);
            if (uses >= coupon.PerUserUsageLimit.Value)
            {
                return (null, "You have reached the usage limit for this coupon.", "Coupon.UserUsageLimitReached");
            }
        }

        if (coupon.Value <= 0m ||
            (coupon.DiscountType == DiscountType.Percentage && coupon.Value > 100m) ||
            coupon.MinimumSubtotal < 0m ||
            coupon.MaximumDiscount < 0m ||
            !Enum.IsDefined(coupon.DiscountType))
        {
            return (null, "The coupon configuration is invalid.", "Coupon.ConfigurationInvalid");
        }

        decimal discount;
        if (coupon.DiscountType == DiscountType.Percentage)
        {
            discount = CouponDiscountCalculator.CalculatePercentageDiscount(
                subtotal,
                coupon.Value,
                coupon.MaximumDiscount,
                (await GetCurrencyDecimalDigitsAsync(currencyCode, cancellationToken)) ?? 2);
        }
        else
        {
            if (string.IsNullOrWhiteSpace(coupon.CurrencyCode))
            {
                return (null, "The fixed-amount coupon does not have a currency configured.", "Coupon.CurrencyMissing");
            }

            decimal? converted = await priceConversionService.ConvertAsync(
                coupon.Value,
                coupon.CurrencyCode,
                currencyCode,
                cancellationToken);
            if (!converted.HasValue)
            {
                return (null, "The coupon amount cannot be converted to the cart currency.", "Coupon.CurrencyConversionUnavailable");
            }

            discount = CouponDiscountCalculator.CalculateFixedDiscount(
                subtotal,
                converted.Value,
                (await GetCurrencyDecimalDigitsAsync(currencyCode, cancellationToken)) ?? 2);
        }

        return (discount, null, null);
    }

    private Task<int?> GetCurrencyDecimalDigitsAsync(string currencyCode, CancellationToken cancellationToken) =>
        dbContext.Currencies.AsNoTracking()
            .Where(item => item.Code == currencyCode && item.IsEnabled)
            .Select(item => (int?)item.DecimalDigits)
            .SingleOrDefaultAsync(cancellationToken);

    private async Task<decimal?> GetPriceAsync(
        Guid variantId,
        string currencyCode,
        CancellationToken cancellationToken)
    {
        var prices = await priceConversionService.GetVariantPricesAsync([variantId], currencyCode, cancellationToken);
        return prices.GetValueOrDefault(variantId);
    }

    private async Task<(Guid Id, ProductType ProductType)> GetPurchasableVariantAsync(
        Guid variantId,
        CancellationToken cancellationToken)
    {
        var result = await (
            from variant in dbContext.BookVariants.AsNoTracking()
            join book in dbContext.Books.AsNoTracking() on variant.BookId equals book.Id
            where variant.Id == variantId
            select new
            {
                variant.Id,
                variant.ProductType,
                VariantIsActive = variant.IsActive,
                BookIsActive = book.IsActive,
                book.IsPublished
            }).SingleOrDefaultAsync(cancellationToken);
        if (result is null || !result.VariantIsActive || !result.BookIsActive || !result.IsPublished)
        {
            throw new NotFoundException("Book variant", variantId);
        }

        return (result.Id, result.ProductType);
    }

    private async Task ValidateStockAsync(
        (Guid Id, ProductType ProductType) variant,
        int quantity,
        CancellationToken cancellationToken)
    {
        if (variant.ProductType == ProductType.Digital)
        {
            return;
        }

        var available = await dbContext.Inventories.AsNoTracking()
            .Where(inventory => inventory.BookVariantId == variant.Id &&
                dbContext.Warehouses.Any(warehouse =>
                    warehouse.Id == inventory.WarehouseId && warehouse.IsActive))
            .SumAsync(inventory => (int?)(inventory.QuantityOnHand - inventory.QuantityReserved), cancellationToken)
            ?? 0;
        if (available < quantity)
        {
            throw new BusinessRuleViolationException(
                "Cart.InsufficientStock",
                $"Only {Math.Max(0, available)} units are currently available.");
        }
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

    private static void ValidateQuantity(int quantity)
    {
        if (quantity is < 1 or > MaximumQuantity)
        {
            throw new DomainValidationException(
                "quantity",
                $"Quantity must be between 1 and {MaximumQuantity}.",
                "Cart.QuantityInvalid");
        }
    }
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Auth.Models;
using Bookia.Application.Features.Shopping;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Api.IntegrationTests;

public sealed class Phase5ShoppingIntegrationTests : IAsyncLifetime
{
    private const string TestPassword = "Bookia!Pass123";
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public Phase5ShoppingIntegrationTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:BookiaDatabase"] =
                        "Server=localhost;Database=BookiaDb;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;MultipleActiveResultSets=True",
                    ["Jwt:SigningKey"] = "IntegrationTest_Only_SigningKey_AtLeast_32_Chars_Long"
                });
            });
        });
        _client = _factory.CreateClient();
    }

    [Fact]
    public async Task WishlistAndCart_AddUpdateRemoveAndMoveItems()
    {
        var auth = await RegisterAsync();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var variant = await GetPhysicalVariantAsync();

        var addWishlist = await _client.PostAsJsonAsync(
            "/api/v1/wishlist/items",
            new AddWishlistItemRequest(variant.Id));
        Assert.Equal(HttpStatusCode.OK, addWishlist.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync(
            "/api/v1/wishlist/items",
            new AddWishlistItemRequest(variant.Id))).StatusCode);
        var wishlist = (await ReadResponseAsync<WishlistResponse>(
            await _client.GetAsync("/api/v1/wishlist"))).Data!;
        Assert.Single(wishlist.Items);
        Assert.Equal(variant.Id, wishlist.Items[0].BookVariantId);

        var addCart = await _client.PostAsJsonAsync(
            "/api/v1/cart/items",
            new AddCartItemRequest(variant.Id, 2));
        Assert.Equal(HttpStatusCode.OK, addCart.StatusCode);
        var cart = (await ReadResponseAsync<CartResponse>(addCart)).Data!;
        var line = Assert.Single(cart.Items);
        Assert.Equal(2, line.Quantity);
        Assert.True(line.InStock);
        Assert.False(line.PriceChanged);

        var moved = await _client.PostAsync(
            $"/api/v1/wishlist/items/{variant.Id}/move-to-cart",
            content: null);
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        cart = (await ReadResponseAsync<CartResponse>(moved)).Data!;
        Assert.Equal(3, Assert.Single(cart.Items).Quantity);
        Assert.Empty((await ReadResponseAsync<WishlistResponse>(
            await _client.GetAsync("/api/v1/wishlist"))).Data!.Items);

        line = Assert.Single(cart.Items);
        var updated = await _client.PutAsJsonAsync(
            $"/api/v1/cart/items/{line.ItemId}",
            new UpdateCartItemRequest(0));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Empty((await ReadResponseAsync<CartResponse>(updated)).Data!.Items);
        Assert.Equal(0m, (await ReadResponseAsync<CartResponse>(
            await _client.GetAsync("/api/v1/cart"))).Data!.Subtotal);
    }

    [Fact]
    public async Task Cart_EnforcesStockDigitalQuantityAndCouponRules()
    {
        var auth = await RegisterAsync();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var physical = await GetPhysicalVariantAsync();
        var digital = await GetDigitalVariantAsync();

        var outOfStock = await _client.PostAsJsonAsync(
            "/api/v1/cart/items",
            new AddCartItemRequest(physical.Id, physical.AvailableQuantity + 1));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, outOfStock.StatusCode);

        var invalidDigitalQuantity = await _client.PostAsJsonAsync(
            "/api/v1/cart/items",
            new AddCartItemRequest(digital.Id, 2));
        Assert.Equal(HttpStatusCode.BadRequest, invalidDigitalQuantity.StatusCode);

        var addCart = await _client.PostAsJsonAsync(
            "/api/v1/cart/items",
            new AddCartItemRequest(physical.Id, 2));
        Assert.Equal(HttpStatusCode.OK, addCart.StatusCode);
        var validCoupon = await _client.PostAsJsonAsync(
            "/api/v1/cart/apply-coupon",
            new ApplyCouponRequest("welcome10"));
        Assert.Equal(HttpStatusCode.OK, validCoupon.StatusCode);
        var discounted = (await ReadResponseAsync<CartResponse>(validCoupon)).Data!;
        Assert.Equal("WELCOME10", discounted.CouponCode);
        Assert.True(discounted.DiscountAmount > 0m);
        Assert.Equal(discounted.Subtotal - discounted.DiscountAmount, discounted.GrandTotal);

        var seededFixedCoupon = await _client.PostAsJsonAsync(
            "/api/v1/cart/apply-coupon",
            new ApplyCouponRequest("SAVE5"));
        Assert.Equal(HttpStatusCode.OK, seededFixedCoupon.StatusCode);
        Assert.Equal(5m, (await ReadResponseAsync<CartResponse>(seededFixedCoupon)).Data!.DiscountAmount);

        var convertedCouponCode = $"SAVE-SYP-{Guid.NewGuid():N}";
        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            dbContext.ExchangeRates.Add(new ExchangeRate
            {
                BaseCurrencyCode = "SYP",
                QuoteCurrencyCode = "USD",
                Rate = 0.01m,
                Provider = "Phase5IntegrationTest",
                EffectiveAtUtc = DateTimeOffset.UtcNow.AddSeconds(-1),
                FetchedAtUtc = DateTimeOffset.UtcNow,
                IsActive = true
            });
            dbContext.Coupons.Add(new Coupon
            {
                Code = convertedCouponCode,
                DiscountType = DiscountType.FixedAmount,
                Value = 500m,
                CurrencyCode = "SYP",
                StartsAtUtc = DateTimeOffset.UtcNow.AddDays(-1),
                EndsAtUtc = DateTimeOffset.UtcNow.AddDays(1),
                IsActive = true
            });
            await dbContext.SaveChangesAsync();
        }

        _client.DefaultRequestHeaders.Remove("X-Currency");
        _client.DefaultRequestHeaders.Add("X-Currency", "USD");
        var fixedCoupon = await _client.PostAsJsonAsync(
            "/api/v1/cart/apply-coupon",
            new ApplyCouponRequest(convertedCouponCode));
        Assert.Equal(HttpStatusCode.OK, fixedCoupon.StatusCode);
        var fixedDiscount = (await ReadResponseAsync<CartResponse>(fixedCoupon)).Data!;
        Assert.Equal("USD", fixedDiscount.CurrencyCode);
        Assert.Equal(convertedCouponCode, fixedDiscount.CouponCode);
        Assert.Equal(5m, fixedDiscount.DiscountAmount);

        var expiredCode = $"EXPIRED-{Guid.NewGuid():N}";
        var belowMinimumCode = $"MINIMUM-{Guid.NewGuid():N}";
        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            dbContext.Coupons.AddRange(
                new Coupon
                {
                    Code = expiredCode,
                    DiscountType = DiscountType.Percentage,
                    Value = 10,
                    StartsAtUtc = DateTimeOffset.UtcNow.AddDays(-5),
                    EndsAtUtc = DateTimeOffset.UtcNow.AddDays(-1),
                    IsActive = true
                },
                new Coupon
                {
                    Code = belowMinimumCode,
                    DiscountType = DiscountType.FixedAmount,
                    Value = 1,
                    CurrencyCode = "EUR",
                    StartsAtUtc = DateTimeOffset.UtcNow.AddDays(-1),
                    EndsAtUtc = DateTimeOffset.UtcNow.AddDays(1),
                    MinimumSubtotal = 100000m,
                    IsActive = true
                });
            await dbContext.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(
            "/api/v1/cart/apply-coupon",
            new ApplyCouponRequest(expiredCode))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(
            "/api/v1/cart/apply-coupon",
            new ApplyCouponRequest(belowMinimumCode))).StatusCode);

        var removedCoupon = await _client.DeleteAsync("/api/v1/cart/remove-coupon");
        Assert.Equal(HttpStatusCode.OK, removedCoupon.StatusCode);
        var cart = (await ReadResponseAsync<CartResponse>(removedCoupon)).Data!;
        Assert.Null(cart.CouponCode);
        Assert.Equal(0m, cart.DiscountAmount);
        _client.DefaultRequestHeaders.Remove("X-Currency");
    }

    [Fact]
    public async Task Cart_GetReportsChangedPriceAndNewlyUnavailableStock()
    {
        var auth = await RegisterAsync();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var variantId = await CreateSingleStockVariantAsync();

        var added = await _client.PostAsJsonAsync(
            "/api/v1/cart/items",
            new AddCartItemRequest(variantId, 1));
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            var price = await dbContext.BookVariantPrices.SingleAsync(
                item => item.BookVariantId == variantId && item.CurrencyCode == "EUR");
            price.Amount = 16m;
            var inventory = await dbContext.Inventories.SingleAsync(item => item.BookVariantId == variantId);
            inventory.QuantityReserved = inventory.QuantityOnHand;
            await dbContext.SaveChangesAsync();
        }

        var response = await _client.GetAsync("/api/v1/cart");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cart = (await ReadResponseAsync<CartResponse>(response)).Data!;
        var line = Assert.Single(cart.Items);
        Assert.Equal(16m, line.UnitPrice);
        Assert.True(line.PriceChanged);
        Assert.False(line.InStock);
        Assert.Equal(0, line.AvailableQuantity);
        Assert.Contains("PriceChanged", cart.Warnings);
        Assert.Contains("OutOfStock", cart.Warnings);
    }

    public async Task InitializeAsync()
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<BookiaDbContext>().Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            var testRates = await dbContext.ExchangeRates
                .Where(item => item.Provider == "Phase5IntegrationTest")
                .ToListAsync();
            var testCoupons = await dbContext.Coupons
                .Where(item => item.Code.StartsWith("SAVE-SYP-"))
                .ToListAsync();
            dbContext.ExchangeRates.RemoveRange(testRates);
            dbContext.Coupons.RemoveRange(testCoupons);
            await dbContext.SaveChangesAsync();
        }

        _client.Dispose();
        _factory.Dispose();
    }

    private async Task<AuthResult> RegisterAsync()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new RegisterRequest("Phase Five User", $"phase5-{Guid.NewGuid():N}@example.test", TestPassword, TestPassword));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ReadResponseAsync<AuthResult>(response)).Data!;
    }

    private async Task<(Guid Id, int AvailableQuantity)> GetPhysicalVariantAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
        var variant = await (
            from item in dbContext.BookVariants.AsNoTracking()
            join price in dbContext.BookVariantPrices.AsNoTracking() on item.Id equals price.BookVariantId
            join inventory in dbContext.Inventories.AsNoTracking() on item.Id equals inventory.BookVariantId
            where item.ProductType == ProductType.Physical &&
                item.IsActive &&
                price.CurrencyCode == "EUR" &&
                inventory.QuantityOnHand - inventory.QuantityReserved >= 3
            orderby price.Amount descending
            select new
            {
                item.Id,
                Available = inventory.QuantityOnHand - inventory.QuantityReserved
            }).FirstAsync();
        return (variant.Id, variant.Available);
    }

    private async Task<(Guid Id, int AvailableQuantity)> GetDigitalVariantAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
        var variantId = await dbContext.BookVariants.AsNoTracking()
            .Where(item => item.ProductType == ProductType.Digital && item.IsActive)
            .Select(item => item.Id)
            .FirstAsync();
        return (variantId, 0);
    }

    private async Task<Guid> CreateSingleStockVariantAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
        Guid bookId = await dbContext.Books.AsNoTracking()
            .Where(item => item.Slug == "quiet-page")
            .Select(item => item.Id)
            .SingleAsync();
        Guid warehouseId = await dbContext.Warehouses.AsNoTracking()
            .Where(item => item.IsActive)
            .Select(item => item.Id)
            .FirstAsync();
        var variant = new BookVariant
        {
            BookId = bookId,
            Sku = $"PHASE5-{Guid.NewGuid():N}",
            Format = BookFormat.Paperback,
            ProductType = ProductType.Physical,
            IsActive = true
        };
        dbContext.BookVariants.Add(variant);
        await dbContext.SaveChangesAsync();
        dbContext.BookVariantPrices.Add(new BookVariantPrice
        {
            BookVariantId = variant.Id,
            CurrencyCode = "EUR",
            Amount = 15m
        });
        dbContext.Inventories.Add(new Inventory
        {
            BookVariantId = variant.Id,
            WarehouseId = warehouseId,
            QuantityOnHand = 1,
            QuantityReserved = 0,
            ReorderThreshold = 0
        });
        await dbContext.SaveChangesAsync();
        return variant.Id;
    }

    private static async Task<ApiResponse<T>> ReadResponseAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ApiResponse<T>>())!;
}

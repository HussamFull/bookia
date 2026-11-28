using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Auth.Models;
using Bookia.Application.Features.Checkout;
using Bookia.Application.Features.Shopping;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bookia.Api.IntegrationTests;

public sealed class Phase6CheckoutIntegrationTests : IAsyncLifetime
{
    private const string TestPassword = "Bookia!Pass123";
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public Phase6CheckoutIntegrationTests()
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
    public async Task OpenApi_ContainsCheckoutAndOrderRoutes()
    {
        var response = await _client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/api/v1/checkout/preview", out _));
        Assert.True(paths.TryGetProperty("/api/v1/checkout/place-order", out _));
        Assert.True(paths.TryGetProperty("/api/v1/orders", out _));
        Assert.True(paths.TryGetProperty("/api/v1/orders/{id}", out _));
        Assert.True(paths.TryGetProperty("/api/v1/orders/{id}/cancel", out _));
    }

    [Fact]
    public async Task Checkout_PreviewsPlacesIdempotentlyAndCancellationReleasesInventory()
    {
        var auth = await RegisterAsync();
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var setup = await CreatePhysicalVariantAsync(initialStock: 3);
        var request = await CreateCheckoutRequestAsync();
        var before = await GetInventoryAsync(setup.VariantId);

        var add = await _client.PostAsJsonAsync(
            "/api/v1/cart/items",
            new AddCartItemRequest(setup.VariantId, 2));
        Assert.Equal(HttpStatusCode.OK, add.StatusCode);
        var applyCoupon = await _client.PostAsJsonAsync(
            "/api/v1/cart/apply-coupon",
            new ApplyCouponRequest("WELCOME10"));
        Assert.Equal(HttpStatusCode.OK, applyCoupon.StatusCode);

        var previewResponse = await _client.PostAsJsonAsync("/api/v1/checkout/preview", request);
        Assert.Equal(HttpStatusCode.OK, previewResponse.StatusCode);
        var preview = (await ReadResponseAsync<CheckoutPreviewResponse>(previewResponse)).Data!;
        Assert.Equal("EUR", preview.CurrencyCode);
        Assert.Equal(30m, preview.Subtotal);
        Assert.Equal(3m, preview.DiscountAmount);
        Assert.True(preview.GrandTotal >= preview.Subtotal);
        Assert.Contains("TaxNotConfigured", preview.Warnings);

        using var placeRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/checkout/place-order")
        {
            Content = JsonContent.Create(request)
        };
        string idempotencyKey = $"phase6-{Guid.NewGuid():N}";
        placeRequest.Headers.Add("Idempotency-Key", idempotencyKey);
        var placedResponse = await _client.SendAsync(placeRequest);
        Assert.True(
            placedResponse.StatusCode == HttpStatusCode.Created,
            await placedResponse.Content.ReadAsStringAsync());
        var placed = (await ReadResponseAsync<OrderDetailsResponse>(placedResponse)).Data!;
        Assert.Equal("Pending", placed.Status);
        Assert.Single(placed.Items);
        Assert.Equal(2, placed.Items[0].Quantity);
        Assert.Equal("WELCOME10", placed.CouponCode);
        Assert.Single(placed.StatusHistory);
        Assert.Contains("\"currencyCode\":\"EUR\"", placed.TaxSnapshotJson!);
        Assert.Equal("Phase Six User", placed.BillingAddress.RecipientName);
        Assert.StartsWith("BK-", placed.OrderNumber);
        var afterPlace = await GetInventoryAsync(setup.VariantId);
        Assert.Equal(before.Reserved + 2, afterPlace.Reserved);

        using var replayRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/checkout/place-order")
        {
            Content = JsonContent.Create(request)
        };
        replayRequest.Headers.Add("Idempotency-Key", idempotencyKey);
        var replayResponse = await _client.SendAsync(replayRequest);
        Assert.Equal(HttpStatusCode.OK, replayResponse.StatusCode);
        var replayed = (await ReadResponseAsync<OrderDetailsResponse>(replayResponse)).Data!;
        Assert.Equal(placed.Id, replayed.Id);

        var listed = (await ReadResponseAsync<PagedResult<OrderSummaryResponse>>(
            await _client.GetAsync("/api/v1/orders?page=1&pageSize=10"))).Data!;
        Assert.Contains(listed.Items, item => item.Id == placed.Id);
        var cancelledResponse = await _client.PostAsync(
            $"/api/v1/orders/{placed.Id}/cancel",
            content: null);
        Assert.Equal(HttpStatusCode.OK, cancelledResponse.StatusCode);
        var cancelled = (await ReadResponseAsync<OrderDetailsResponse>(cancelledResponse)).Data!;
        Assert.Equal("Cancelled", cancelled.Status);
        Assert.Equal(2, cancelled.StatusHistory.Count);
        Assert.Equal(before.Reserved, (await GetInventoryAsync(setup.VariantId)).Reserved);

        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
        Assert.Equal(1, await dbContext.InventoryTransactions.CountAsync(
            item => item.ReferenceType == "Order" &&
                item.ReferenceId == placed.Id &&
                item.Type == InventoryTransactionType.Reservation));
        Assert.Equal(1, await dbContext.InventoryTransactions.CountAsync(
            item => item.ReferenceType == "Order" &&
                item.ReferenceId == placed.Id &&
                item.Type == InventoryTransactionType.ReservationRelease));
        Assert.True(await dbContext.CouponRedemptions.AnyAsync(item => item.OrderId == placed.Id));
        Assert.Empty((await ReadResponseAsync<CartResponse>(
            await _client.GetAsync("/api/v1/cart"))).Data!.Items);
    }

    [Fact]
    public async Task Checkout_RejectsInventoryThatWasConsumedAfterAddingToCart()
    {
        var auth = await RegisterAsync();
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var setup = await CreatePhysicalVariantAsync(initialStock: 1);
        var request = await CreateCheckoutRequestAsync();
        var add = await _client.PostAsJsonAsync(
            "/api/v1/cart/items",
            new AddCartItemRequest(setup.VariantId, 1));
        Assert.Equal(HttpStatusCode.OK, add.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            var inventory = await dbContext.Inventories.SingleAsync(
                item => item.BookVariantId == setup.VariantId);
            inventory.QuantityReserved = inventory.QuantityOnHand;
            await dbContext.SaveChangesAsync();
        }

        try
        {
            using var placeRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/checkout/place-order")
            {
                Content = JsonContent.Create(request)
            };
            placeRequest.Headers.Add("Idempotency-Key", $"phase6-stock-{Guid.NewGuid():N}");
            var response = await _client.SendAsync(placeRequest);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        }
        finally
        {
            using (var scope = _factory.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
                var inventory = await dbContext.Inventories.SingleAsync(
                    item => item.BookVariantId == setup.VariantId);
                inventory.QuantityReserved = 0;
                await dbContext.SaveChangesAsync();
            }

            await _client.DeleteAsync("/api/v1/cart");
        }
    }

    public async Task InitializeAsync()
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<BookiaDbContext>().Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    private async Task<AuthResult> RegisterAsync()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new RegisterRequest(
                "Phase Six User",
                $"phase6-{Guid.NewGuid():N}@example.test",
                TestPassword,
                TestPassword));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ReadResponseAsync<AuthResult>(response)).Data!;
    }

    private async Task<(Guid VariantId, Guid WarehouseId)> CreatePhysicalVariantAsync(int initialStock)
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
        var book = await dbContext.Books.AsNoTracking()
            .Where(item => item.Slug == "quiet-page")
            .Select(item => new { item.Id })
            .SingleAsync();
        Guid warehouseId = await dbContext.Warehouses.AsNoTracking()
            .Where(item => item.IsActive)
            .Select(item => item.Id)
            .FirstAsync();
        var variant = new BookVariant
        {
            BookId = book.Id,
            Sku = $"PHASE6-{Guid.NewGuid():N}",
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
            QuantityOnHand = initialStock,
            QuantityReserved = 0
        });
        await dbContext.SaveChangesAsync();
        return (variant.Id, warehouseId);
    }

    private async Task<CheckoutRequest> CreateCheckoutRequestAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
        var country = await dbContext.Countries.AsNoTracking()
            .SingleAsync(item => item.IsoAlpha2Code == "DE");
        var region = await dbContext.Regions.AsNoTracking()
            .SingleAsync(item => item.CountryId == country.Id && item.Code == "BE");
        var shippingMethodId = await dbContext.ShippingMethods.AsNoTracking()
            .Where(item => item.Code == "STANDARD" && item.IsActive)
            .Select(item => item.Id)
            .SingleAsync();
        return new CheckoutRequest
        {
            CountryId = country.Id,
            RegionId = region.Id,
            RecipientName = "Phase Six User",
            Phone = "+49 111 222333",
            City = "Berlin",
            PostalCode = "10115",
            AddressLine1 = "Test Street 1",
            ShippingMethodId = shippingMethodId
        };
    }

    private async Task<(int OnHand, int Reserved)> GetInventoryAsync(Guid variantId)
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
        var item = await dbContext.Inventories.AsNoTracking()
            .SingleAsync(inventory => inventory.BookVariantId == variantId);
        return (item.QuantityOnHand, item.QuantityReserved);
    }

    private static async Task<ApiResponse<T>> ReadResponseAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ApiResponse<T>>())!;
}

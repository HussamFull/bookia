using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Bookia.Application.Abstractions.Storage;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Auth.Models;
using Bookia.Application.Features.Checkout;
using Bookia.Application.Features.DigitalLibrary;
using Bookia.Application.Features.Payments;
using Bookia.Application.Features.Shopping;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bookia.Api.IntegrationTests;

public sealed class Phase7PaymentsAndLibraryIntegrationTests : IAsyncLifetime
{
    private const string TestPassword = "Bookia!Pass123";
    private const string WebhookSecret = "phase7-test-webhook-secret-at-least-32";
    private readonly string _privateStorageRoot = Path.Combine(
        Path.GetTempPath(),
        $"bookia-phase7-{Guid.NewGuid():N}");
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public Phase7PaymentsAndLibraryIntegrationTests()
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
                    ["Jwt:SigningKey"] = "IntegrationTest_Only_SigningKey_AtLeast_32_Chars_Long",
                    ["Payments:EnableDevelopmentProvider"] = "true",
                    ["Payments:WebhookSecrets:development"] = WebhookSecret,
                    ["Storage:PrivateRootPath"] = _privateStorageRoot,
                    ["DigitalLibrary:MaximumDownloadsPerEntitlement"] = "1"
                });
            });
        });
        _client = _factory.CreateClient();
    }

    [Fact]
    public async Task OpenApi_ContainsPaymentWebhookRefundAndDigitalLibraryRoutes()
    {
        using var document = JsonDocument.Parse(
            await (await _client.GetAsync("/openapi/v1.json")).Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/api/v1/payments/initiate", out _));
        Assert.True(paths.TryGetProperty("/api/v1/payments/orders/{orderId}", out _));
        Assert.True(paths.TryGetProperty("/api/v1/payments/webhooks/{provider}", out _));
        Assert.True(paths.TryGetProperty("/api/v1/payments/{paymentId}/refund", out _));
        Assert.True(paths.TryGetProperty("/api/v1/library", out _));
        Assert.True(paths.TryGetProperty("/api/v1/library/{entitlementId}/download", out _));
    }

    [Fact]
    public async Task VerifiedPaymentWebhookCommitsPhysicalInventoryOnceAndRefundIsIdempotent()
    {
        var auth = await RegisterAsync(_client);
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var variant = await CreatePhysicalVariantAsync(initialStock: 2);
        await AddToCartAsync(_client, variant.VariantId, quantity: 2);
        var order = await PlaceOrderAsync(_client, "phase7-physical-order");
        var payment = await InitiatePaymentAsync(_client, order.Id, PaymentMethodType.BankCard);

        using var webhookClient = _factory.CreateClient();
        var webhookEvent = CreateSucceededEvent(payment);
        var invalidSignatureResponse = await SendWebhookAsync(webhookClient, webhookEvent, "invalid");
        Assert.Equal(HttpStatusCode.Unauthorized, invalidSignatureResponse.StatusCode);

        var concurrentResponses = await Task.WhenAll(
            SendWebhookAsync(webhookClient, webhookEvent, SignWebhook(webhookEvent)),
            SendWebhookAsync(webhookClient, webhookEvent, SignWebhook(webhookEvent)));
        Assert.All(concurrentResponses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        var concurrentResults = await Task.WhenAll(
            concurrentResponses.Select(ReadResponseAsync<PaymentWebhookResponse>));
        Assert.Single(concurrentResults, result => result.Data!.Processed);
        Assert.Single(concurrentResults, result => result.Data!.Duplicate);

        var duplicateResponse = await SendWebhookAsync(
            webhookClient,
            webhookEvent,
            SignWebhook(webhookEvent));
        Assert.Equal(HttpStatusCode.OK, duplicateResponse.StatusCode);
        var duplicate = (await ReadResponseAsync<PaymentWebhookResponse>(duplicateResponse)).Data!;
        Assert.False(duplicate.Processed);
        Assert.True(duplicate.Duplicate);

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            var inventory = await dbContext.Inventories.AsNoTracking()
                .SingleAsync(item => item.BookVariantId == variant.VariantId);
            Assert.Equal(0, inventory.QuantityOnHand);
            Assert.Equal(0, inventory.QuantityReserved);
            Assert.Equal(1, await dbContext.InventoryTransactions.CountAsync(
                item => item.ReferenceType == "Order" &&
                    item.ReferenceId == order.Id &&
                    item.Type == InventoryTransactionType.Sale));
            Assert.Equal(PaymentStatus.Captured, (await dbContext.Payments.SingleAsync(
                item => item.Id == payment.Id)).Status);
            Assert.Equal(OrderStatus.Confirmed, (await dbContext.Orders.SingleAsync(
                item => item.Id == order.Id)).Status);
        }

        var customerRefundAttempt = await SendRefundAsync(
            _client,
            payment.Id,
            payment.Amount,
            "phase7-customer-refund");
        Assert.Equal(HttpStatusCode.Forbidden, customerRefundAttempt.StatusCode);

        using var adminClient = await CreateAdminClientAsync(auth.User.Id, auth.User.Email);
        var refundResponse = await SendRefundAsync(
            adminClient,
            payment.Id,
            payment.Amount,
            "phase7-admin-refund");
        Assert.Equal(HttpStatusCode.Created, refundResponse.StatusCode);
        var refund = (await ReadResponseAsync<RefundResponse>(refundResponse)).Data!;
        Assert.Equal("Pending", refund.Status);
        var replay = await SendRefundAsync(
            adminClient,
            payment.Id,
            payment.Amount,
            "phase7-admin-refund");
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(refund.Id, (await ReadResponseAsync<RefundResponse>(replay)).Data!.Id);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await SendRefundAsync(
            adminClient,
            payment.Id,
            1m,
            "phase7-refund-exceeds-balance")).StatusCode);

        using var verificationScope = _factory.Services.CreateScope();
        var verificationDb = verificationScope.ServiceProvider.GetRequiredService<BookiaDbContext>();
        Assert.Equal(1, await verificationDb.Refunds.CountAsync(
            item => item.PaymentId == payment.Id));
    }

    [Fact]
    public async Task CashOnDeliveryCreatesPendingPaymentWithoutMarkingOrderPaid()
    {
        var auth = await RegisterAsync(_client);
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var variant = await CreatePhysicalVariantAsync(initialStock: 1);
        await AddToCartAsync(_client, variant.VariantId, quantity: 1);
        var order = await PlaceOrderAsync(_client, "phase7-cod-order");

        var payment = await InitiatePaymentAsync(
            _client,
            order.Id,
            PaymentMethodType.CashOnDelivery);

        Assert.Equal("cod", payment.Provider);
        Assert.Equal("Pending", payment.Status);
        Assert.Null(payment.CheckoutUrl);
        var currentOrderPayments = (await ReadResponseAsync<IReadOnlyList<PaymentDetailsResponse>>(
            await _client.GetAsync($"/api/v1/payments/orders/{order.Id}"))).Data!;
        Assert.Equal("Pending", Assert.Single(currentOrderPayments).Status);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync(
            $"/api/v1/orders/{order.Id}/cancel",
            content: null)).StatusCode);
    }

    [Fact]
    public async Task DigitalPaymentGrantsPrivateDownloadOnlyToOwnerAndEnforcesConfiguredLimit()
    {
        var auth = await RegisterAsync(_client);
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        Guid digitalVariantId = await GetSeededDigitalVariantIdAsync("first-steps-in-code");
        await AddToCartAsync(_client, digitalVariantId, quantity: 1);
        var order = await PlaceOrderAsync(_client, "phase7-digital-order");
        var payment = await InitiatePaymentAsync(_client, order.Id, PaymentMethodType.PayPal);

        var webhookEvent = CreateSucceededEvent(payment);
        var webhookResponse = await SendWebhookAsync(
            _client,
            webhookEvent,
            SignWebhook(webhookEvent));
        Assert.Equal(HttpStatusCode.OK, webhookResponse.StatusCode);

        var library = (await ReadResponseAsync<IReadOnlyList<DigitalLibraryItemResponse>>(
            await _client.GetAsync("/api/v1/library"))).Data!;
        var entitlement = Assert.Single(library);
        Assert.Equal("First Steps in Code", entitlement.Title);
        Assert.Equal("PDF", entitlement.Format);
        Assert.Equal(0, entitlement.DownloadCount);
        Assert.Equal(1, entitlement.MaximumDownloads);

        using (var localizedRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/library"))
        {
            localizedRequest.Headers.Add("Accept-Language", "ar");
            var localizedLibrary = (await ReadResponseAsync<IReadOnlyList<DigitalLibraryItemResponse>>(
                await _client.SendAsync(localizedRequest))).Data!;
            Assert.Equal("خطواتك الأولى في البرمجة", Assert.Single(localizedLibrary).Title);
        }

        var download = await _client.GetAsync(
            $"/api/v1/library/{entitlement.EntitlementId}/download");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
        byte[] file = await download.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(file, 0, Math.Min(file.Length, 5)));

        var afterDownload = (await ReadResponseAsync<IReadOnlyList<DigitalLibraryItemResponse>>(
            await _client.GetAsync("/api/v1/library"))).Data!;
        Assert.Equal(1, Assert.Single(afterDownload).DownloadCount);

        var blockedSecondDownload = await _client.GetAsync(
            $"/api/v1/library/{entitlement.EntitlementId}/download");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blockedSecondDownload.StatusCode);

        using var otherClient = _factory.CreateClient();
        var otherCustomer = await RegisterAsync(otherClient);
        otherClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", otherCustomer.AccessToken);
        var unauthorizedDownload = await otherClient.GetAsync(
            $"/api/v1/library/{entitlement.EntitlementId}/download");
        Assert.Equal(HttpStatusCode.NotFound, unauthorizedDownload.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
        Assert.Equal(1, await dbContext.DigitalDownloadEvents.CountAsync(
            item => item.DigitalEntitlementId == entitlement.EntitlementId && item.Succeeded));
        var seededFormats = await dbContext.BookDigitalAssets.AsNoTracking()
            .Select(item => item.FileFormat)
            .Distinct()
            .ToListAsync();
        Assert.Contains("PDF", seededFormats);
        Assert.Contains("EPUB", seededFormats);
        string epubStorageKey = await (
            from asset in dbContext.BookDigitalAssets.AsNoTracking()
            join variant in dbContext.BookVariants.AsNoTracking()
                on asset.BookVariantId equals variant.Id
            join book in dbContext.Books.AsNoTracking()
                on variant.BookId equals book.Id
            where book.Slug == "modern-dotnet-guide" &&
                variant.ProductType == ProductType.Digital &&
                asset.FileFormat == "EPUB"
            select asset.PrivateStorageKey)
            .FirstAsync();
        var privateBookStorage = scope.ServiceProvider.GetRequiredService<IPrivateBookStorage>();
        await using var epub = await privateBookStorage.OpenReadAsync(
            epubStorageKey,
            CancellationToken.None);
        byte[] zipHeader = new byte[4];
        Assert.Equal(4, await epub.ReadAsync(zipHeader));
        Assert.Equal(new byte[] { 0x50, 0x4b, 0x03, 0x04 }, zipHeader);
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
        if (Directory.Exists(_privateStorageRoot))
        {
            Directory.Delete(_privateStorageRoot, recursive: true);
        }
    }

    private async Task<AuthResult> RegisterAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new RegisterRequest(
                "Phase Seven User",
                $"phase7-{Guid.NewGuid():N}@example.test",
                TestPassword,
                TestPassword));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ReadResponseAsync<AuthResult>(response)).Data!;
    }

    private async Task<(Guid VariantId, Guid WarehouseId)> CreatePhysicalVariantAsync(int initialStock)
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
            Sku = $"PHASE7-{Guid.NewGuid():N}",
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

    private async Task<Guid> GetSeededDigitalVariantIdAsync(string slug)
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
        return await (
            from book in dbContext.Books.AsNoTracking()
            join variant in dbContext.BookVariants.AsNoTracking() on book.Id equals variant.BookId
            where book.Slug == slug && variant.ProductType == ProductType.Digital
            select variant.Id)
            .SingleAsync();
    }

    private async Task<OrderDetailsResponse> PlaceOrderAsync(HttpClient client, string key)
    {
        CheckoutRequest request = await CreateCheckoutRequestAsync();
        using var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/checkout/place-order")
        {
            Content = JsonContent.Create(request)
        };
        message.Headers.Add("Idempotency-Key", key);
        var response = await client.SendAsync(message);
        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            await response.Content.ReadAsStringAsync());
        return (await ReadResponseAsync<OrderDetailsResponse>(response)).Data!;
    }

    private async Task<CheckoutRequest> CreateCheckoutRequestAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
        Guid countryId = await dbContext.Countries.AsNoTracking()
            .Where(item => item.IsoAlpha2Code == "DE")
            .Select(item => item.Id)
            .SingleAsync();
        Guid regionId = await dbContext.Regions.AsNoTracking()
            .Where(item => item.CountryId == countryId && item.Code == "BE")
            .Select(item => item.Id)
            .SingleAsync();
        Guid shippingMethodId = await dbContext.ShippingMethods.AsNoTracking()
            .Where(item => item.Code == "STANDARD" && item.IsActive)
            .Select(item => item.Id)
            .SingleAsync();
        return new CheckoutRequest
        {
            CountryId = countryId,
            RegionId = regionId,
            RecipientName = "Phase Seven User",
            Phone = "+49 111 222333",
            City = "Berlin",
            PostalCode = "10115",
            AddressLine1 = "Test Street 7",
            ShippingMethodId = shippingMethodId
        };
    }

    private static async Task AddToCartAsync(HttpClient client, Guid variantId, int quantity)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/cart/items",
            new AddCartItemRequest(variantId, quantity));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<PaymentResponse> InitiatePaymentAsync(
        HttpClient client,
        Guid orderId,
        PaymentMethodType methodType)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payments/initiate")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest
            {
                OrderId = orderId,
                MethodType = methodType
            })
        };
        request.Headers.Add("Idempotency-Key", $"phase7-payment-{Guid.NewGuid():N}");
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadResponseAsync<PaymentResponse>(response)).Data!;
    }

    private static PaymentWebhookEvent CreateSucceededEvent(PaymentResponse payment) =>
        new(
            $"evt-{Guid.NewGuid():N}",
            payment.ProviderReferenceId!,
            "Succeeded",
            payment.Amount,
            payment.CurrencyCode,
            DateTimeOffset.UtcNow);

    private static async Task<HttpResponseMessage> SendWebhookAsync(
        HttpClient client,
        PaymentWebhookEvent webhookEvent,
        string signature)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(webhookEvent);
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/v1/payments/webhooks/development")
        {
            Content = new ByteArrayContent(body)
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Add("X-Bookia-Signature", signature);
        return await client.SendAsync(request);
    }

    private static string SignWebhook(PaymentWebhookEvent webhookEvent)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(webhookEvent);
        byte[] signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(WebhookSecret), body);
        return $"sha256={Convert.ToHexString(signature).ToLowerInvariant()}";
    }

    private static async Task<HttpResponseMessage> SendRefundAsync(
        HttpClient client,
        Guid paymentId,
        decimal amount,
        string idempotencyKey)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/payments/{paymentId}/refund")
        {
            Content = JsonContent.Create(new CreateRefundRequest
            {
                Amount = amount,
                Reason = "Phase seven integration test"
            })
        };
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        return await client.SendAsync(request);
    }

    private async Task<HttpClient> CreateAdminClientAsync(Guid userId, string email)
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByIdAsync(userId.ToString());
            Assert.NotNull(user);
            var result = await userManager.AddToRoleAsync(user, "Admin");
            Assert.True(result.Succeeded);
        }

        var client = _factory.CreateClient();
        var loginResponse = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest(email, TestPassword));
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        var auth = (await ReadResponseAsync<AuthResult>(loginResponse)).Data!;
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return client;
    }

    private static async Task<ApiResponse<T>> ReadResponseAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ApiResponse<T>>())!;
}

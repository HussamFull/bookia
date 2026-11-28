using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Bookia.Api.Controllers;
using Bookia.Application.Abstractions.Storage;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Auth.Models;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bookia.Api.IntegrationTests;

public sealed class Phase9AdminIntegrationTests : IAsyncLifetime
{
    private const string TestPassword = "Bookia!Pass123";
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public Phase9AdminIntegrationTests()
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
                    ["BackgroundJobs:Enabled"] = "false",
                    ["Seed:SuperAdmin:Email"] = null,
                    ["Seed:SuperAdmin:Password"] = null
                });
            });
        });
        _client = _factory.CreateClient();
    }

    [Fact]
    public async Task AdminWorkflowsEnforceRoleAndPersistCatalogInventoryOrderAndAuditChanges()
    {
        using var userScope = _factory.Services.CreateScope();
        var dbContext = userScope.ServiceProvider.GetRequiredService<BookiaDbContext>();
        var userManager = userScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = userScope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var user = await CreateCustomerAsync();
        Guid bookId = Guid.Empty;
        Guid variantId = Guid.Empty;
        Guid digitalVariantId = Guid.Empty;
        Guid imageId = Guid.Empty;
        Guid inventoryId = Guid.Empty;
        Guid orderId = Guid.Empty;
        Guid shipmentId = Guid.Empty;
        string? imageStorageKey = null;
        string? digitalStorageKey = null;

        try
        {
            var customerToken = await LoginAsync(user.Email!);
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await _client.GetAsync("/api/v1/admin/dashboard/summary")).StatusCode);

            if (!await roleManager.RoleExistsAsync("Admin"))
            {
                var roleResult = await roleManager.CreateAsync(new IdentityRole<Guid>("Admin"));
                Assert.True(roleResult.Succeeded);
            }

            var trackedUser = await userManager.FindByIdAsync(user.Id.ToString());
            Assert.NotNull(trackedUser);
            var roleAssignment = await userManager.AddToRoleAsync(trackedUser, "Admin");
            Assert.True(roleAssignment.Succeeded, string.Join("; ", roleAssignment.Errors.Select(error => error.Description)));
            _client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", await LoginAsync(user.Email!));

            Assert.Equal(HttpStatusCode.OK,
                (await _client.GetAsync("/api/v1/admin/dashboard/summary")).StatusCode);

            var createBook = await _client.PostAsJsonAsync("/api/v1/admin/books", new
            {
                slug = $"phase9-{Guid.NewGuid():N}",
                isbn13 = (string?)null,
                publisherId = (Guid?)null,
                categoryId = (Guid?)null,
                productType = "Physical",
                publicationDate = (DateOnly?)null,
                languageCode = "en",
                pageCount = (int?)null,
                isActive = true,
                isPublished = true,
                translations = new[] { new { languageCode = "en", title = "Phase 9 Test Book" } },
                authorIds = Array.Empty<Guid>()
            });
            Assert.Equal(HttpStatusCode.Created, createBook.StatusCode);
            bookId = (await ReadResponseAsync<AdminEntityResponse>(createBook)).Data!.Id;

            using (var imageForm = new MultipartFormDataContent())
            {
                var imageContent = new ByteArrayContent(Convert.FromBase64String(
                    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/l3sAAAAASUVORK5CYII="));
                imageContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
                imageForm.Add(imageContent, "file", "cover.png");
                imageForm.Add(new StringContent("Integration cover"), "altText");
                imageForm.Add(new StringContent("0"), "displayOrder");
                imageForm.Add(new StringContent("true"), "isCover");
                var imageUpload = await _client.PostAsync(
                    $"/api/v1/admin/books/{bookId}/images",
                    imageForm);
                Assert.Equal(HttpStatusCode.Created, imageUpload.StatusCode);
                var imageData = (await ReadResponseAsync<AdminBookImageResponse>(imageUpload)).Data!;
                imageId = imageData.Id;
                imageStorageKey = imageData.StorageKey;

                var publicImage = await _client.GetAsync($"/api/v1/books/{bookId}/images/{imageId}");
                Assert.Equal(HttpStatusCode.OK, publicImage.StatusCode);
                Assert.Equal("image/png", publicImage.Content.Headers.ContentType?.MediaType);
            }

            var createVariant = await _client.PostAsJsonAsync(
                $"/api/v1/admin/books/{bookId}/variants",
                new { sku = $"P9-{Guid.NewGuid():N}", format = "Paperback", productType = "Physical", isActive = true });
            Assert.Equal(HttpStatusCode.Created, createVariant.StatusCode);
            variantId = (await ReadResponseAsync<AdminEntityResponse>(createVariant)).Data!.Id;

            var setPrice = await _client.PutAsJsonAsync(
                $"/api/v1/admin/books/{bookId}/variants/{variantId}/prices/EUR",
                new { amount = 12.50m });
            Assert.Equal(HttpStatusCode.OK, setPrice.StatusCode);
            Assert.Equal(12.50m, (await ReadResponseAsync<AdminBookPriceResponse>(setPrice)).Data!.Amount);

            var createDigitalVariant = await _client.PostAsJsonAsync(
                $"/api/v1/admin/books/{bookId}/variants",
                new { sku = $"P9-DIGITAL-{Guid.NewGuid():N}", format = "Epub", productType = "Digital", isActive = true });
            Assert.Equal(HttpStatusCode.Created, createDigitalVariant.StatusCode);
            digitalVariantId = (await ReadResponseAsync<AdminEntityResponse>(createDigitalVariant)).Data!.Id;

            using (var digitalForm = new MultipartFormDataContent())
            {
                var digitalContent = new ByteArrayContent(System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\nBookia test PDF"));
                digitalContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
                digitalForm.Add(digitalContent, "file", "sample.pdf");
                var digitalUpload = await _client.PostAsync(
                    $"/api/v1/admin/books/{bookId}/variants/{digitalVariantId}/digital-assets",
                    digitalForm);
                Assert.Equal(HttpStatusCode.Created, digitalUpload.StatusCode);
                var assetData = (await ReadResponseAsync<AdminDigitalAssetResponse>(digitalUpload)).Data!;
                Assert.True(assetData.IsActive);
                Assert.Equal("PDF", assetData.FileFormat);

                using var assetScope = _factory.Services.CreateScope();
                var assetDb = assetScope.ServiceProvider.GetRequiredService<BookiaDbContext>();
                digitalStorageKey = await assetDb.BookDigitalAssets
                    .Where(item => item.Id == assetData.Id)
                    .Select(item => item.PrivateStorageKey)
                    .SingleAsync();
            }

            var warehouseId = await dbContext.Warehouses.Select(item => item.Id).FirstAsync();
            var inventory = new Inventory
            {
                BookVariantId = variantId,
                WarehouseId = warehouseId,
                QuantityOnHand = 10,
                QuantityReserved = 0,
                ReorderThreshold = 2
            };
            dbContext.Inventories.Add(inventory);
            await dbContext.SaveChangesAsync();
            inventoryId = inventory.Id;
            string rowVersion = Convert.ToBase64String(inventory.RowVersion);
            var adjustment = await _client.PostAsJsonAsync("/api/v1/admin/inventory/adjust", new
            {
                inventoryId,
                quantityDelta = 5,
                reason = "Phase 9 integration stock receipt",
                rowVersion
            });
            Assert.Equal(HttpStatusCode.OK, adjustment.StatusCode);
            Assert.Equal(15, (await ReadResponseAsync<AdminInventoryAdjustmentResponse>(adjustment)).Data!.QuantityOnHand);

            var order = new Order
            {
                OrderNumber = $"BK-P9-{Guid.NewGuid():N}",
                UserId = user.Id,
                Status = OrderStatus.Pending,
                CurrencyCode = "EUR",
                BillingAddressSnapshot = "{}",
                ShippingAddressSnapshot = "{}",
                GrandTotal = 12.50m
            };
            dbContext.Orders.Add(order);
            await dbContext.SaveChangesAsync();
            orderId = order.Id;

            var statusUpdate = await _client.PutAsJsonAsync(
                $"/api/v1/admin/orders/{orderId}/status",
                new { status = "Confirmed", reason = "Payment confirmed for integration test." });
            Assert.Equal(HttpStatusCode.OK, statusUpdate.StatusCode);

            var shipmentCreate = await _client.PostAsJsonAsync(
                $"/api/v1/admin/orders/{orderId}/shipments",
                new { carrier = "Test Carrier", trackingNumber = $"TRACK-{Guid.NewGuid():N}", trackingUrl = (string?)null });
            Assert.Equal(HttpStatusCode.Created, shipmentCreate.StatusCode);
            shipmentId = (await ReadResponseAsync<AdminShipmentResponse>(shipmentCreate)).Data!.Id;

            var shipmentUpdate = await _client.PutAsJsonAsync(
                $"/api/v1/admin/shipments/{shipmentId}",
                new { status = "Delivered", trackingNumber = (string?)null, trackingUrl = (string?)null });
            Assert.Equal(HttpStatusCode.OK, shipmentUpdate.StatusCode);

            var auditLogs = await dbContext.AuditLogs.AsNoTracking()
                .Where(log => log.ActorUserId == user.Id)
                .ToListAsync();
            Assert.Contains(auditLogs, log => log.Action == "Book.Created" && log.AfterJson != null);
            Assert.Contains(auditLogs, log => log.Action == "BookVariantPrice.Set");
            Assert.Contains(auditLogs, log => log.Action == "Inventory.Adjust" &&
                log.BeforeJson != null && log.AfterJson != null && log.CorrelationId != null);
            Assert.Contains(auditLogs, log => log.Action == "Order.StatusChanged");
            Assert.Contains(auditLogs, log => log.Action == "Shipment.Created");
            Assert.Contains(auditLogs, log => log.Action == "Shipment.Updated");
        }
        finally
        {
            _client.DefaultRequestHeaders.Authorization = null;
            dbContext.ChangeTracker.Clear();
            dbContext.AuditLogs.RemoveRange(dbContext.AuditLogs.Where(log => log.ActorUserId == user.Id));
            dbContext.Notifications.RemoveRange(dbContext.Notifications.Where(item => item.UserId == user.Id));
            if (orderId != Guid.Empty)
            {
                dbContext.Shipments.RemoveRange(dbContext.Shipments.Where(item => item.Id == shipmentId));
                dbContext.OrderStatusHistories.RemoveRange(dbContext.OrderStatusHistories.Where(item => item.OrderId == orderId));
                dbContext.Orders.RemoveRange(dbContext.Orders.Where(item => item.Id == orderId));
            }

            if (inventoryId != Guid.Empty)
            {
                dbContext.InventoryTransactions.RemoveRange(dbContext.InventoryTransactions.Where(item =>
                    item.ReferenceId == inventoryId && item.ReferenceType == "AdminAdjustment"));
                dbContext.Inventories.RemoveRange(dbContext.Inventories.Where(item => item.Id == inventoryId));
            }

            if (variantId != Guid.Empty)
            {
                dbContext.BookVariantPrices.RemoveRange(dbContext.BookVariantPrices.Where(item => item.BookVariantId == variantId));
                dbContext.BookDigitalAssets.RemoveRange(dbContext.BookDigitalAssets.Where(item => item.BookVariantId == variantId));
                dbContext.BookVariants.RemoveRange(dbContext.BookVariants.Where(item => item.Id == variantId));
            }

            if (digitalVariantId != Guid.Empty)
            {
                dbContext.BookDigitalAssets.RemoveRange(dbContext.BookDigitalAssets.Where(item => item.BookVariantId == digitalVariantId));
                dbContext.BookVariants.RemoveRange(dbContext.BookVariants.Where(item => item.Id == digitalVariantId));
            }

            if (bookId != Guid.Empty)
            {
                dbContext.BookImages.RemoveRange(dbContext.BookImages.Where(item => item.BookId == bookId));
                dbContext.BookTranslations.RemoveRange(dbContext.BookTranslations.Where(item => item.BookId == bookId));
                dbContext.BookAuthors.RemoveRange(dbContext.BookAuthors.Where(item => item.BookId == bookId));
                dbContext.Books.RemoveRange(dbContext.Books.Where(item => item.Id == bookId));
            }

            await dbContext.SaveChangesAsync();
            using (var storageScope = _factory.Services.CreateScope())
            {
                if (imageStorageKey is not null)
                {
                    await storageScope.ServiceProvider.GetRequiredService<IBookImageStorage>()
                        .DeleteAsync(imageStorageKey, CancellationToken.None);
                }

                if (digitalStorageKey is not null)
                {
                    await storageScope.ServiceProvider.GetRequiredService<IPrivateBookStorage>()
                        .DeleteAsync(digitalStorageKey, CancellationToken.None);
                }
            }

            var trackedUser = await userManager.FindByIdAsync(user.Id.ToString());
            if (trackedUser is not null)
            {
                var deleteResult = await userManager.DeleteAsync(trackedUser);
                Assert.True(deleteResult.Succeeded, string.Join("; ", deleteResult.Errors.Select(error => error.Description)));
            }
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
        await _factory.DisposeAsync();
    }

    private async Task<ApplicationUser> CreateCustomerAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        string email = $"phase9-{Guid.NewGuid():N}@example.test";
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "Phase 9 Admin Integration User",
            EmailConfirmed = true
        };
        var result = await userManager.CreateAsync(user, TestPassword);
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
        return user;
    }

    private async Task<string> LoginAsync(string email)
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest(email, TestPassword));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ReadResponseAsync<AuthResult>(response)).Data!.AccessToken;
    }

    private static async Task<ApiResponse<T>> ReadResponseAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ApiResponse<T>>())!;
}

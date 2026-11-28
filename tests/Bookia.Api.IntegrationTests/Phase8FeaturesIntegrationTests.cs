using System.Net;
using Bookia.Application.Abstractions.Email;
using Bookia.Application.Abstractions.Time;
using Bookia.Application.Features.Content;
using Bookia.Application.Features.Notifications;
using Bookia.Application.Features.Reviews;
using Bookia.Application.Features.Returns;
using Bookia.Application.Features.Support;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.BackgroundJobs;
using Bookia.Infrastructure.Email;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bookia.Api.IntegrationTests;

public sealed class Phase8FeaturesIntegrationTests : IAsyncLifetime
{
    private const string TestPassword = "Bookia!Pass123";
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public Phase8FeaturesIntegrationTests()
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
                    ["Returns:ReturnWindowDays"] = "14"
                });
            });
        });
        _client = _factory.CreateClient();
    }

    [Fact]
    public async Task Phase8RoutesArePublishedAndPrivateNotificationsRequireAuthentication()
    {
        using var document = System.Text.Json.JsonDocument.Parse(
            await (await _client.GetAsync("/openapi/v1.json")).Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/api/v1/notifications", out _));
        Assert.True(paths.TryGetProperty("/api/v1/books/{bookId}/reviews", out _));
        Assert.True(paths.TryGetProperty("/api/v1/reviews/{reviewId}", out _));
        Assert.True(paths.TryGetProperty("/api/v1/support/faqs", out _));
        Assert.True(paths.TryGetProperty("/api/v1/support/contact", out _));
        Assert.True(paths.TryGetProperty("/api/v1/content/{slug}", out _));
        Assert.True(paths.TryGetProperty("/api/v1/orders/{orderId}/returns", out _));
        Assert.True(paths.TryGetProperty("/api/v1/returns", out _));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/v1/notifications")).StatusCode);
    }

    [Fact]
    public async Task NotificationsAreScopedAndReadStateAndPreferencesPersistInSqlServer()
    {
        var user = await CreateUserAsync();
        try
        {
            using var scope = _factory.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            var notification = new Notification
            {
                UserId = user.Id,
                Type = NotificationType.OrderUpdate,
                Title = "Order received",
                Message = "Your order is being processed."
            };
            dbContext.Notifications.Add(notification);
            await dbContext.SaveChangesAsync();

            var service = scope.ServiceProvider.GetRequiredService<INotificationService>();
            var page = await service.GetAsync(user.Id, new NotificationQuery(), CancellationToken.None);
            Assert.Equal(1, page.UnreadCount);
            Assert.Single(page.Items);
            Assert.False(await service.MarkReadAsync(Guid.NewGuid(), notification.Id, CancellationToken.None));
            Assert.True(await service.MarkReadAsync(user.Id, notification.Id, CancellationToken.None));
            Assert.Equal(0, (await service.GetAsync(user.Id, new NotificationQuery(), CancellationToken.None)).UnreadCount);

            var updated = await service.UpdatePreferencesAsync(
                user.Id,
                new UpdateNotificationPreferencesRequest
                {
                    Preferences =
                    [
                        new NotificationPreferenceRequest(
                            NotificationChannel.Email,
                            NotificationType.Promotion,
                            false)
                    ]
                },
                CancellationToken.None);
            Assert.Contains(updated, item =>
                item.Channel == NotificationChannel.Email &&
                item.Type == NotificationType.Promotion &&
                !item.IsEnabled);

            dbContext.Notifications.Remove(notification);
            dbContext.NotificationPreferences.RemoveRange(
                dbContext.NotificationPreferences.Where(item => item.UserId == user.Id));
            await dbContext.SaveChangesAsync();
        }
        finally
        {
            await DeleteUserAsync(user);
        }
    }

    [Fact]
    public async Task ReviewSubmissionDetectsPurchasesAndKeepsUnapprovedReviewsPrivate()
    {
        var user = await CreateUserAsync();
        Guid bookId = Guid.Empty;
        Guid variantId = Guid.Empty;
        Guid orderId = Guid.Empty;
        Guid reviewId = Guid.Empty;
        try
        {
            using var scope = _factory.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            var book = CreateBook();
            var variant = CreateVariant(book.Id);
            var order = CreateOrder(user.Id, OrderStatus.Delivered);
            var orderItem = CreateOrderItem(order.Id, variant.Id, variant.Sku, quantity: 1);
            dbContext.AddRange(book, variant, order, orderItem);
            await dbContext.SaveChangesAsync();
            bookId = book.Id;
            variantId = variant.Id;
            orderId = order.Id;

            var service = scope.ServiceProvider.GetRequiredService<IReviewService>();
            var review = await service.CreateAsync(
                user.Id,
                bookId,
                new CreateReviewRequest { Rating = 5, Title = "Great", Body = "A great book." },
                CancellationToken.None);
            reviewId = review.Id;
            Assert.True(review.IsVerifiedPurchase);
            var visible = await service.GetBookReviewsAsync(bookId, new ReviewQuery(), CancellationToken.None);
            Assert.Equal(1, visible.ReviewsCount);
            Assert.Equal(5m, visible.AverageRating);
            await Assert.ThrowsAsync<ConflictException>(() => service.CreateAsync(
                user.Id,
                bookId,
                new CreateReviewRequest { Rating = 4 },
                CancellationToken.None));
            await service.DeleteAsync(user.Id, reviewId, CancellationToken.None);
            var afterDelete = await service.GetBookReviewsAsync(bookId, new ReviewQuery(), CancellationToken.None);
            Assert.Equal(0, afterDelete.ReviewsCount);
            Assert.Equal(0, (await dbContext.Books.SingleAsync(item => item.Id == bookId)).ReviewCount);
        }
        finally
        {
            using var scope = _factory.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            dbContext.BookReviews.RemoveRange(dbContext.BookReviews.Where(item => item.BookId == bookId));
            dbContext.OrderItems.RemoveRange(dbContext.OrderItems.Where(item => item.OrderId == orderId));
            dbContext.OrderStatusHistories.RemoveRange(dbContext.OrderStatusHistories.Where(item => item.OrderId == orderId));
            dbContext.Orders.RemoveRange(dbContext.Orders.Where(item => item.Id == orderId));
            dbContext.BookVariants.RemoveRange(dbContext.BookVariants.Where(item => item.Id == variantId));
            dbContext.Books.RemoveRange(dbContext.Books.Where(item => item.Id == bookId));
            await dbContext.SaveChangesAsync();
            await DeleteUserAsync(user);
        }
    }

    [Fact]
    public async Task ReturnRequestsEnforceDeliveredStatusWindowAndRemainingQuantities()
    {
        var user = await CreateUserAsync();
        Guid orderId = Guid.Empty;
        try
        {
            using var scope = _factory.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            var order = CreateOrder(user.Id, OrderStatus.Delivered);
            var item = CreateOrderItem(order.Id, null, $"SKU-{Guid.NewGuid():N}", quantity: 2);
            dbContext.AddRange(order, item);
            await dbContext.SaveChangesAsync();
            orderId = order.Id;

            var service = scope.ServiceProvider.GetRequiredService<IReturnService>();
            var result = await service.CreateAsync(
                user.Id,
                orderId,
                new CreateReturnRequest
                {
                    Reason = "Item arrived damaged",
                    Items = [new CreateReturnItemRequest { OrderItemId = item.Id, Quantity = 1 }]
                },
                CancellationToken.None);
            Assert.Equal("Requested", result.Status);
            var returnPage = await service.GetAsync(user.Id, new ReturnQuery(), CancellationToken.None);
            Assert.Single(returnPage.Items);

            await Assert.ThrowsAsync<DomainValidationException>(() => service.CreateAsync(
                user.Id,
                orderId,
                new CreateReturnRequest
                {
                    Reason = "Returning too many",
                    Items = [new CreateReturnItemRequest { OrderItemId = item.Id, Quantity = 2 }]
                },
                CancellationToken.None));

            DateTimeOffset expiredAt = DateTimeOffset.UtcNow.AddDays(-15);
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE [Orders] SET [CreatedAtUtc] = {expiredAt}, [UpdatedAtUtc] = {expiredAt} WHERE [Id] = {orderId}");
            dbContext.ChangeTracker.Clear();
            await Assert.ThrowsAsync<ConflictException>(() => service.CreateAsync(
                user.Id,
                orderId,
                new CreateReturnRequest
                {
                    Reason = "Outside the return window",
                    Items = [new CreateReturnItemRequest { OrderItemId = item.Id, Quantity = 1 }]
                },
                CancellationToken.None));
        }
        finally
        {
            using var scope = _factory.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            var order = await dbContext.Orders.SingleOrDefaultAsync(item => item.Id == orderId);
            if (order is not null)
            {
            var returnIds = await dbContext.Returns
                .Where(item => item.OrderId == orderId)
                .Select(item => item.Id)
                .ToArrayAsync();
            dbContext.ReturnItems.RemoveRange(
                dbContext.ReturnItems.Where(item => returnIds.Contains(item.ReturnId)));
                dbContext.Returns.RemoveRange(dbContext.Returns.Where(item => item.OrderId == orderId));
                dbContext.OrderStatusHistories.RemoveRange(
                    dbContext.OrderStatusHistories.Where(item => item.OrderId == orderId));
                dbContext.OrderItems.RemoveRange(dbContext.OrderItems.Where(item => item.OrderId == orderId));
                dbContext.Orders.Remove(order);
                await dbContext.SaveChangesAsync();
            }

            await DeleteUserAsync(user);
        }
    }

    [Fact]
    public async Task SeededSupportContentIsLocalizedAndContactMessagesPersist()
    {
        using var scope = _factory.Services.CreateScope();
        var support = scope.ServiceProvider.GetRequiredService<ISupportService>();
        var content = scope.ServiceProvider.GetRequiredService<IContentService>();
        var arabicFaqs = await support.GetFaqsAsync("ar", CancellationToken.None);
        Assert.NotEmpty(arabicFaqs);
        Assert.Contains(arabicFaqs, item => item.Question.Contains("كيف"));
        var terms = await content.GetPublishedPageAsync("terms-and-conditions", "ar", CancellationToken.None);
        Assert.NotNull(terms);
        Assert.Equal("ar", terms.LanguageCode);

        var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
        var response = await support.CreateContactMessageAsync(
            null,
            new CreateContactMessageRequest
            {
                Name = "Integration Test",
                Email = $"contact-{Guid.NewGuid():N}@example.test",
                Subject = "Test support message",
                Message = "This is a test contact request."
            },
            CancellationToken.None);
        Assert.True(await dbContext.ContactMessages.AnyAsync(item => item.Id == response.Id));
        var saved = await dbContext.ContactMessages.SingleAsync(item => item.Id == response.Id);
        dbContext.ContactMessages.Remove(saved);
        await dbContext.SaveChangesAsync();
    }

    [Fact]
    public async Task DatabaseOutboxDispatcherSendsAndMarksMessagesUsingSqlServer()
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var sender = new DatabaseOutboxEmailSender(dbContext, clock);
        var to = $"outbox-{Guid.NewGuid():N}@example.test";
        await sender.SendAsync(new EmailMessage(to, "Test", "Outbox message."), CancellationToken.None);

        var transport = new RecordingEmailTransport();
        var job = new OutboxEmailDispatcherJob(
            dbContext,
            transport,
            clock,
            NullLogger<OutboxEmailDispatcherJob>.Instance);
        int processed = await job.ExecuteAsync(CancellationToken.None);
        Assert.True(processed >= 1);
        Assert.Contains(transport.Messages, item => item.To == to && item.Subject == "Test");
        var saved = await dbContext.EmailOutboxMessages.SingleAsync(item => item.Recipient == to);
        Assert.NotNull(saved.SentAtUtc);
        dbContext.EmailOutboxMessages.Remove(saved);
        await dbContext.SaveChangesAsync();
    }

    [Fact]
    public async Task ExpiredUnpaidOrderReleasesReservedInventoryAndUpdatesItsState()
    {
        var user = await CreateUserAsync();
        Guid orderId = Guid.Empty;
        Guid bookId = Guid.Empty;
        Guid variantId = Guid.Empty;
        Guid warehouseId = Guid.Empty;
        try
        {
            using var scope = _factory.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            var book = CreateBook();
            var variant = CreateVariant(book.Id);
            var order = CreateOrder(user.Id, OrderStatus.Pending);
            var orderItem = CreateOrderItem(order.Id, variant.Id, variant.Sku, quantity: 1);
            var countryId = await dbContext.Countries
                .Where(item => item.IsoAlpha2Code == "DE")
                .Select(item => item.Id)
                .SingleAsync();
            var warehouse = new Warehouse
            {
                Name = $"Phase 8 {Guid.NewGuid():N}",
                CountryId = countryId,
                Address = "Integration test warehouse"
            };
            var inventory = new Inventory
            {
                BookVariantId = variant.Id,
                WarehouseId = warehouse.Id,
                QuantityOnHand = 3,
                QuantityReserved = 1,
                ReorderThreshold = 0
            };
            var reservation = new InventoryTransaction
            {
                BookVariantId = variant.Id,
                WarehouseId = warehouse.Id,
                Type = InventoryTransactionType.Reservation,
                QuantityDelta = -1,
                ReferenceType = "Order",
                ReferenceId = order.Id,
                OccurredAtUtc = DateTimeOffset.UtcNow
            };
            dbContext.AddRange(book, variant, order, orderItem, warehouse, inventory, reservation);
            await dbContext.SaveChangesAsync();
            orderId = order.Id;
            bookId = book.Id;
            variantId = variant.Id;
            warehouseId = warehouse.Id;
            DateTimeOffset expiredAt = DateTimeOffset.UtcNow.AddHours(-1);
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE [Orders] SET [CreatedAtUtc] = {expiredAt} WHERE [Id] = {orderId}");
            dbContext.ChangeTracker.Clear();

            var cleanup = scope.ServiceProvider.GetRequiredService<ExpiredInventoryReservationsCleanupJob>();
            int processed = await cleanup.ExecuteAsync(CancellationToken.None);
            Assert.True(processed >= 1);
            Assert.Equal(OrderStatus.Failed, (await dbContext.Orders.SingleAsync(item => item.Id == orderId)).Status);
            Assert.Equal(0, (await dbContext.Inventories.SingleAsync(
                item => item.BookVariantId == variantId && item.WarehouseId == warehouseId)).QuantityReserved);
            Assert.True(await dbContext.InventoryTransactions.AnyAsync(item =>
                item.ReferenceType == "Order" &&
                item.ReferenceId == orderId &&
                item.Type == InventoryTransactionType.ReservationRelease &&
                item.QuantityDelta == 1));
        }
        finally
        {
            using var scope = _factory.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            dbContext.InventoryTransactions.RemoveRange(dbContext.InventoryTransactions.Where(item =>
                item.ReferenceType == "Order" && item.ReferenceId == orderId));
            dbContext.OrderStatusHistories.RemoveRange(dbContext.OrderStatusHistories.Where(item => item.OrderId == orderId));
            dbContext.OrderItems.RemoveRange(dbContext.OrderItems.Where(item => item.OrderId == orderId));
            dbContext.Orders.RemoveRange(dbContext.Orders.Where(item => item.Id == orderId));
            dbContext.Inventories.RemoveRange(dbContext.Inventories.Where(item =>
                item.BookVariantId == variantId && item.WarehouseId == warehouseId));
            dbContext.Warehouses.RemoveRange(dbContext.Warehouses.Where(item => item.Id == warehouseId));
            dbContext.BookVariants.RemoveRange(dbContext.BookVariants.Where(item => item.Id == variantId));
            dbContext.Books.RemoveRange(dbContext.Books.Where(item => item.Id == bookId));
            await dbContext.SaveChangesAsync();
            await DeleteUserAsync(user);
        }
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<ApplicationUser> CreateUserAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        string email = $"phase8-{Guid.NewGuid():N}@example.test";
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "Phase 8 Integration User",
            EmailConfirmed = true
        };
        var result = await userManager.CreateAsync(user, TestPassword);
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(item => item.Description)));
        return user;
    }

    private async Task DeleteUserAsync(ApplicationUser user)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var trackedUser = await userManager.FindByIdAsync(user.Id.ToString());
        if (trackedUser is not null)
        {
            var result = await userManager.DeleteAsync(trackedUser);
            Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(item => item.Description)));
        }
    }

    private static Book CreateBook() => new()
    {
        Slug = $"phase8-{Guid.NewGuid():N}",
        ProductType = ProductType.Physical,
        LanguageCode = "en",
        IsActive = true,
        IsPublished = true
    };

    private static BookVariant CreateVariant(Guid bookId) => new()
    {
        BookId = bookId,
        Sku = $"P8-{Guid.NewGuid():N}",
        Format = BookFormat.Paperback,
        ProductType = ProductType.Physical,
        IsActive = true
    };

    private static Order CreateOrder(Guid userId, OrderStatus status) => new()
    {
        OrderNumber = $"BK-P8-{Guid.NewGuid():N}",
        UserId = userId,
        Status = status,
        CurrencyCode = "EUR",
        BillingAddressSnapshot = "{}",
        ShippingAddressSnapshot = "{}"
    };

    private static OrderItem CreateOrderItem(Guid orderId, Guid? variantId, string sku, int quantity) => new()
    {
        OrderId = orderId,
        BookVariantId = variantId,
        ProductTitleSnapshot = "Phase 8 integration book",
        SkuSnapshot = sku,
        FormatSnapshot = "Paperback",
        ProductTypeSnapshot = "Physical",
        Quantity = quantity,
        UnitPrice = 10m,
        LineTotal = quantity * 10m
    };

    private sealed class RecordingEmailTransport : IEmailTransport
    {
        public List<EmailMessage> Messages { get; } = [];

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Messages.Add(message);
            return Task.CompletedTask;
        }
    }
}

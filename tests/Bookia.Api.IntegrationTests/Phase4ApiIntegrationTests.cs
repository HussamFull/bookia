using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Auth.Models;
using Bookia.Application.Features.Catalog;
using Bookia.Application.Features.Profile;
using Bookia.Application.Abstractions.Storage;
using Bookia.Domain.Entities;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Api.IntegrationTests;

public sealed class Phase4ApiIntegrationTests : IAsyncLifetime
{
    private const string TestPassword = "Bookia!Pass123";
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public Phase4ApiIntegrationTests()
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
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IAvatarStorage>();
                services.AddSingleton<TestAvatarStorage>();
                services.AddSingleton<IAvatarStorage>(provider =>
                    provider.GetRequiredService<TestAvatarStorage>());
            });
        });
        _client = _factory.CreateClient();
    }

    [Fact]
    public async Task ProfileUpdateAndPasswordChange_RevokeExistingRefreshSessions()
    {
        var auth = await RegisterAsync();
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        var update = await _client.PutAsJsonAsync(
            "/api/v1/profile",
            new UpdateProfileRequest(
                "Updated Bookia User",
                "+963 911 123456",
                null,
                "SYP",
                "ar",
                "Damascus",
                "Al Hamra Street"));
        Assert.True(update.IsSuccessStatusCode, await update.Content.ReadAsStringAsync());
        var profile = (await ReadResponseAsync<UserProfileResponse>(update)).Data!;
        Assert.Equal("Updated Bookia User", profile.FullName);
        Assert.Equal("SYP", profile.PreferredCurrencyCode);
        Assert.Equal("Damascus", profile.City);
        var preferredHome = (await ReadResponseAsync<HomeResponse>(
            await _client.GetAsync("/api/v1/home"))).Data!;
        Assert.Equal("SYP", preferredHome.CurrencyCode);

        using var avatarForm = new MultipartFormDataContent();
        using var avatarImage = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        avatarImage.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        avatarForm.Add(avatarImage, "file", "avatar.png");
        var avatarUpload = await _client.PostAsync("/api/v1/profile/avatar", avatarForm);
        Assert.Equal(HttpStatusCode.OK, avatarUpload.StatusCode);
        Assert.StartsWith(
            "avatars/",
            (await ReadResponseAsync<AvatarUploadResponse>(avatarUpload)).Data!.AvatarKey);

        using var invalidAvatarForm = new MultipartFormDataContent();
        using var invalidAvatar = new ByteArrayContent("not an image"u8.ToArray());
        invalidAvatar.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        invalidAvatarForm.Add(invalidAvatar, "file", "avatar.png");
        var invalidAvatarResponse = await _client.PostAsync("/api/v1/profile/avatar", invalidAvatarForm);
        Assert.Equal(HttpStatusCode.BadRequest, invalidAvatarResponse.StatusCode);

        var otherSessionResponse = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest(auth.User.Email, TestPassword));
        var otherSession = (await ReadResponseAsync<AuthResult>(otherSessionResponse)).Data!;
        var passwordChange = await _client.PutAsJsonAsync(
            "/api/v1/profile/password",
            new ChangePasswordRequest(
                TestPassword,
                "Another!Pass456",
                "Another!Pass456",
                auth.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, passwordChange.StatusCode);

        var otherRefresh = await _client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new RefreshRequest(otherSession.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, otherRefresh.StatusCode);

        var currentRefresh = await _client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new RefreshRequest(auth.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, currentRefresh.StatusCode);

        var oldPassword = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest(auth.User.Email, TestPassword));
        Assert.Equal(HttpStatusCode.Unauthorized, oldPassword.StatusCode);
        var newPassword = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest(auth.User.Email, "Another!Pass456"));
        Assert.Equal(HttpStatusCode.OK, newPassword.StatusCode);
    }

    [Fact]
    public async Task Addresses_AreOwnedAndRejectRegionFromAnotherCountry()
    {
        var auth = await RegisterAsync();
        var countriesResponse = await _client.GetAsync("/api/v1/localization/countries");
        var countries = (await ReadResponseAsync<IReadOnlyList<CountryResponse>>(countriesResponse)).Data!;
        var syria = Assert.Single(countries, country => country.Code == "SY");
        var germany = Assert.Single(countries, country => country.Code == "DE");
        var regionsResponse = await _client.GetAsync("/api/v1/localization/countries/SY/regions");
        var regions = (await ReadResponseAsync<IReadOnlyList<RegionResponse>>(regionsResponse)).Data!;
        var damascus = Assert.Single(regions, region => region.Code == "DI");

        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var create = await _client.PostAsJsonAsync(
            "/api/v1/addresses",
            new UserAddressRequest(
                "Bookia Customer",
                "+963 911 111111",
                syria.Id,
                damascus.Id,
                "Damascus",
                null,
                "Street 1",
                null,
                null,
                false));
        Assert.True(create.StatusCode == HttpStatusCode.Created, await create.Content.ReadAsStringAsync());
        var address = (await ReadResponseAsync<UserAddressResponse>(create)).Data!;
        Assert.True(address.IsDefault);
        Assert.Equal("Damascus", address.RegionName);

        var secondCreate = await _client.PostAsJsonAsync(
            "/api/v1/addresses",
            new UserAddressRequest(
                "Bookia Customer",
                "+963 911 222222",
                syria.Id,
                damascus.Id,
                "Aleppo",
                null,
                "Street 2",
                null,
                null,
                false));
        Assert.Equal(HttpStatusCode.Created, secondCreate.StatusCode);
        var secondAddress = (await ReadResponseAsync<UserAddressResponse>(secondCreate)).Data!;
        Assert.False(secondAddress.IsDefault);

        var setDefault = await _client.PutAsync(
            $"/api/v1/addresses/{secondAddress.Id}/default",
            content: null);
        Assert.Equal(HttpStatusCode.OK, setDefault.StatusCode);
        Assert.True((await ReadResponseAsync<UserAddressResponse>(setDefault)).Data!.IsDefault);
        var savedAddresses = (await ReadResponseAsync<IReadOnlyList<UserAddressResponse>>(
            await _client.GetAsync("/api/v1/addresses"))).Data!;
        Assert.False(savedAddresses.Single(item => item.Id == address.Id).IsDefault);
        Assert.True(savedAddresses.Single(item => item.Id == secondAddress.Id).IsDefault);

        var otherUser = await RegisterAsync();
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", otherUser.AccessToken);
        var foreignAddress = await _client.PutAsJsonAsync(
            $"/api/v1/addresses/{address.Id}",
            new UserAddressRequest(
                "Intruder",
                "+1 111 111111",
                syria.Id,
                damascus.Id,
                "Damascus",
                null,
                "Street 1",
                null,
                null,
                true));
        Assert.Equal(HttpStatusCode.NotFound, foreignAddress.StatusCode);

        var invalidRegion = await _client.PostAsJsonAsync(
            "/api/v1/addresses",
            new UserAddressRequest(
                "Bookia Customer",
                "+49 111 111111",
                germany.Id,
                damascus.Id,
                "Berlin",
                null,
                "Street 2",
                null,
                null,
                false));
        Assert.Equal(HttpStatusCode.BadRequest, invalidRegion.StatusCode);

        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var deleteDefault = await _client.DeleteAsync($"/api/v1/addresses/{secondAddress.Id}");
        Assert.Equal(HttpStatusCode.OK, deleteDefault.StatusCode);
        var remaining = (await ReadResponseAsync<IReadOnlyList<UserAddressResponse>>(
            await _client.GetAsync("/api/v1/addresses"))).Data!;
        Assert.True(Assert.Single(remaining).IsDefault);
        var delete = await _client.DeleteAsync($"/api/v1/addresses/{address.Id}");
        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);
        var addresses = (await ReadResponseAsync<IReadOnlyList<UserAddressResponse>>(
            await _client.GetAsync("/api/v1/addresses"))).Data!;
        Assert.Empty(addresses);
    }

    [Fact]
    public async Task CatalogAndHome_RespectLanguageCurrencyAndSearchFilters()
    {
        _client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("ar");
        _client.DefaultRequestHeaders.Add("X-Currency", "SYP");
        var homeResponse = await _client.GetAsync("/api/v1/home");
        Assert.Equal(HttpStatusCode.OK, homeResponse.StatusCode);
        var home = (await ReadResponseAsync<HomeResponse>(homeResponse)).Data!;
        Assert.Equal("ar", home.LanguageCode);
        Assert.Equal("SYP", home.CurrencyCode);
        Assert.Contains(home.Banners, banner => banner.Title.Contains("اكتشف", StringComparison.Ordinal));
        Assert.All(home.BestSellers, book => Assert.Equal("SYP", book.CurrencyCode));
        Assert.True(home.Categories.Count > 0, System.Text.Json.JsonSerializer.Serialize(home));

        _client.DefaultRequestHeaders.AcceptLanguage.Clear();
        _client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en");
        _client.DefaultRequestHeaders.Remove("X-Currency");
        _client.DefaultRequestHeaders.Add("X-Currency", "USD");
        var booksResponse = await _client.GetAsync(
            "/api/v1/books?search=Code&format=Pdf&minPrice=1&maxPrice=20&sort=PriceAsc&page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, booksResponse.StatusCode);
        var page = (await ReadResponseAsync<BookPageResponse>(booksResponse)).Data!.Page;
        Assert.NotEmpty(page.Items);
        Assert.All(page.Items, item => Assert.Equal("USD", item.CurrencyCode));
        Assert.Contains(page.Items, item => item.Title.Contains("Code", StringComparison.Ordinal));

        var bookResponse = await _client.GetAsync($"/api/v1/books/{page.Items[0].Slug}");
        Assert.Equal(HttpStatusCode.OK, bookResponse.StatusCode);
        var details = (await ReadResponseAsync<BookDetailsResponse>(bookResponse)).Data!;
        Assert.Contains(details.Translations, translation => translation.LanguageCode == "ar");
        Assert.Contains(details.Variants, variant => variant.Price.HasValue);

        string convertedSlug = $"exchange-rate-{Guid.NewGuid():N}";
        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            var book = new Book
            {
                Slug = convertedSlug,
                ProductType = Bookia.Domain.Enums.ProductType.Digital,
                LanguageCode = "en",
                IsActive = true,
                IsPublished = true
            };
            dbContext.Books.Add(book);
            await dbContext.SaveChangesAsync();
            var variant = new BookVariant
            {
                BookId = book.Id,
                Sku = $"TEST-{Guid.NewGuid():N}",
                Format = Bookia.Domain.Enums.BookFormat.Ebook,
                ProductType = Bookia.Domain.Enums.ProductType.Digital,
                IsActive = true
            };
            dbContext.BookTranslations.Add(new BookTranslation
            {
                BookId = book.Id,
                LanguageCode = "en",
                Title = "Exchange Rate Sample",
                Description = "A sample book priced through an active exchange rate."
            });
            dbContext.BookVariants.Add(variant);
            await dbContext.SaveChangesAsync();
            dbContext.BookVariantPrices.Add(new BookVariantPrice
            {
                BookVariantId = variant.Id,
                CurrencyCode = "EUR",
                Amount = 10
            });
            dbContext.ExchangeRates.Add(new ExchangeRate
            {
                BaseCurrencyCode = "EUR",
                QuoteCurrencyCode = "USD",
                Rate = 1.25m,
                Provider = "IntegrationTest",
                EffectiveAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
                FetchedAtUtc = DateTimeOffset.UtcNow,
                IsActive = true
            });
            await dbContext.SaveChangesAsync();
        }

        var convertedBookResponse = await _client.GetAsync($"/api/v1/books/{convertedSlug}");
        Assert.Equal(HttpStatusCode.OK, convertedBookResponse.StatusCode);
        var convertedBook = (await ReadResponseAsync<BookDetailsResponse>(convertedBookResponse)).Data!;
        Assert.Equal(12.5m, Assert.Single(convertedBook.Variants).Price);
    }

    public async Task InitializeAsync()
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<BookiaDbContext>().Database.MigrateAsync();
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        _factory.Dispose();
        return Task.CompletedTask;
    }

    private async Task<AuthResult> RegisterAsync()
    {
        string email = $"phase4-{Guid.NewGuid():N}@example.test";
        var response = await _client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new RegisterRequest("Phase Four User", email, TestPassword, TestPassword));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ReadResponseAsync<AuthResult>(response)).Data!;
    }

    private static async Task<ApiResponse<T>> ReadResponseAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ApiResponse<T>>())!;

    private sealed class TestAvatarStorage : IAvatarStorage
    {
        public async Task<string> SaveAsync(
            Stream content,
            string contentType,
            CancellationToken cancellationToken)
        {
            await content.CopyToAsync(Stream.Null, cancellationToken);
            return $"avatars/{Guid.CreateVersion7():N}.png";
        }

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}

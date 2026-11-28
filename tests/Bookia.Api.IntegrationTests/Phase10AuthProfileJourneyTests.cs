using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Auth.Models;
using Bookia.Application.Features.Profile;
using Bookia.Domain.Entities;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Api.IntegrationTests;

public sealed class Phase10AuthProfileJourneyTests : IAsyncLifetime
{
    private const string TestPassword = "Bookia!Pass123";
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public Phase10AuthProfileJourneyTests()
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
                    ["BackgroundJobs:Enabled"] = "false"
                });
            });
        });
        _client = _factory.CreateClient();
    }

    [Fact]
    public async Task RegistrationLoginAndProfileReadbackPersistAndRequireAuthentication()
    {
        string email = $"phase10-{Guid.NewGuid():N}@example.test";
        try
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/v1/profile")).StatusCode);

            var registration = await _client.PostAsJsonAsync(
                "/api/v1/auth/register",
                new RegisterRequest("Phase Ten Flutter Reader", email, TestPassword, TestPassword));
            Assert.Equal(HttpStatusCode.OK, registration.StatusCode);

            var login = await _client.PostAsJsonAsync(
                "/api/v1/auth/login",
                new LoginRequest(email, TestPassword));
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            var tokens = (await login.Content.ReadFromJsonAsync<ApiResponse<AuthResult>>())!.Data!;
            Assert.NotEmpty(tokens.AccessToken);
            Assert.NotEmpty(tokens.RefreshToken);

            _client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
            var profileResponse = await _client.GetAsync("/api/v1/profile");
            Assert.Equal(HttpStatusCode.OK, profileResponse.StatusCode);
            var profile = (await profileResponse.Content.ReadFromJsonAsync<ApiResponse<UserProfileResponse>>())!.Data!;
            Assert.Equal(email, profile.Email);
            Assert.Equal("Phase Ten Flutter Reader", profile.FullName);

            using var scope = _factory.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();
            var persistedUser = await dbContext.Users.FindAsync(profile.Id);
            Assert.NotNull(persistedUser);
            Assert.Equal(email, persistedUser.Email);
        }
        finally
        {
            _client.DefaultRequestHeaders.Authorization = null;
            using var scope = _factory.Services.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var userToDelete = await userManager.FindByEmailAsync(email);
            if (userToDelete is not null)
            {
                var result = await userManager.DeleteAsync(userToDelete);
                Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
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
}

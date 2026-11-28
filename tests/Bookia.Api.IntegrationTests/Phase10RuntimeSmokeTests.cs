using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bookia.Api.IntegrationTests;

public sealed class Phase10RuntimeSmokeTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public Phase10RuntimeSmokeTests()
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
                    ["OpenApi:Enabled"] = "true"
                });
            });
        });
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true
        });
    }

    [Fact]
    public async Task RuntimeEndpointsAndSecurityPoliciesRespondAsDocumented()
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/health/ready")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/scalar")).StatusCode);

        var openApi = await _client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        Assert.True(openApi.GetProperty("paths").EnumerateObject().Count() >= 100);
        Assert.True(openApi.GetProperty("components").GetProperty("securitySchemes").TryGetProperty("Bearer", out _));

        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/api/v1/home")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/api/v1/books?page=1&pageSize=1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/v1/orders")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await _client.GetAsync("/api/v1/admin/dashboard/summary")).StatusCode);

        var login = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = "phase10-no-such-user@example.test", password = "NotARealPassword!123" });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    public async Task InitializeAsync()
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider
            .GetRequiredService<Bookia.Infrastructure.Persistence.BookiaDbContext>()
            .Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }
}

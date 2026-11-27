using Bookia.Domain.Entities;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bookia.Api.IntegrationTests;

public sealed class PersistenceIntegrationTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly WebApplicationFactory<Program> _factory;

    public PersistenceIntegrationTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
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

        using var client = _factory.CreateClient();
    }

    [Fact]
    public async Task SqlServerMigrationSeederAndAuditing_PersistRows()
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();

        Assert.True(await dbContext.Database.CanConnectAsync());
        Assert.Contains("Customer", await dbContext.Roles.Select(role => role.Name).ToListAsync());
        Assert.Contains("SuperAdmin", await dbContext.Roles.Select(role => role.Name).ToListAsync());
        Assert.Contains("EUR", await dbContext.Currencies.Select(currency => currency.Code).ToListAsync());
        Assert.Contains("SYP", await dbContext.Currencies.Select(currency => currency.Code).ToListAsync());

        var key = $"integration-test-{Guid.NewGuid():N}";
        var setting = new AppSetting { Key = key, Value = "before" };
        dbContext.AppSettings.Add(setting);
        await dbContext.SaveChangesAsync();

        Assert.NotEqual(default, setting.CreatedAtUtc);
        Assert.Null(setting.UpdatedAtUtc);
        Assert.True(await dbContext.AppSettings.AnyAsync(item => item.Key == key));

        setting.Value = "after";
        await dbContext.SaveChangesAsync();
        Assert.NotNull(setting.UpdatedAtUtc);

        dbContext.AppSettings.Remove(setting);
        await dbContext.SaveChangesAsync();
    }

    [Fact]
    public void ModelConfiguresSqlServerPrecisionRelationshipsAndInventoryConcurrency()
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BookiaDbContext>();

        var inventoryVersion = dbContext.Model.FindEntityType(typeof(Bookia.Domain.Entities.Inventory))!
            .FindProperty(nameof(Bookia.Domain.Entities.Inventory.RowVersion))!;
        var variantAmount = dbContext.Model.FindEntityType(typeof(BookVariantPrice))!
            .FindProperty(nameof(BookVariantPrice.Amount))!;

        Assert.True(inventoryVersion.IsConcurrencyToken);
        Assert.Equal(18, variantAmount.GetPrecision());
        Assert.Equal(2, variantAmount.GetScale());
        Assert.NotEmpty(dbContext.Model.GetEntityTypes());
    }

    public void Dispose() => _factory.Dispose();
}

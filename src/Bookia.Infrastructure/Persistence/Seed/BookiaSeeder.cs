using System.Data;
using Bookia.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Infrastructure.Persistence.Seed;

public sealed class BookiaSeeder(
    BookiaDbContext dbContext,
    RoleManager<IdentityRole<Guid>> roleManager)
{
    private static readonly string[] Roles = ["SuperAdmin", "Admin", "Customer"];

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);

            foreach (var roleName in Roles)
            {
                if (await roleManager.RoleExistsAsync(roleName))
                {
                    continue;
                }

                var result = await roleManager.CreateAsync(new IdentityRole<Guid>(roleName));
                if (!result.Succeeded)
                {
                    var errors = string.Join("; ", result.Errors.Select(error => $"{error.Code}: {error.Description}"));
                    throw new InvalidOperationException($"Could not seed the '{roleName}' role. {errors}");
                }
            }

            await SeedCurrenciesAsync(cancellationToken);
            await SeedCountriesAndRegionsAsync(cancellationToken);
            await SeedSettingsAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
    }

    private async Task SeedCurrenciesAsync(CancellationToken cancellationToken)
    {
        var currencies = new[]
        {
            new Currency { Code = "EUR", DisplayName = "Euro", Symbol = "€", DecimalDigits = 2 },
            new Currency { Code = "USD", DisplayName = "US Dollar", Symbol = "$", DecimalDigits = 2 },
            new Currency { Code = "SYP", DisplayName = "Syrian Pound", Symbol = "ل.س", DecimalDigits = 2 }
        };

        foreach (var currency in currencies)
        {
            if (!await dbContext.Currencies.AnyAsync(item => item.Code == currency.Code, cancellationToken))
            {
                dbContext.Currencies.Add(currency);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedCountriesAndRegionsAsync(CancellationToken cancellationToken)
    {
        var countries = new[]
        {
            new Country
            {
                IsoAlpha2Code = "DE", IsoAlpha3Code = "DEU", Name = "Germany",
                DefaultCurrencyCode = "EUR", PhonePrefix = "+49"
            },
            new Country
            {
                IsoAlpha2Code = "US", IsoAlpha3Code = "USA", Name = "United States",
                DefaultCurrencyCode = "USD", PhonePrefix = "+1"
            },
            new Country
            {
                IsoAlpha2Code = "SY", IsoAlpha3Code = "SYR", Name = "Syria",
                DefaultCurrencyCode = "SYP", PhonePrefix = "+963"
            }
        };

        foreach (var country in countries)
        {
            if (!await dbContext.Countries.AnyAsync(
                    item => item.IsoAlpha2Code == country.IsoAlpha2Code,
                    cancellationToken))
            {
                dbContext.Countries.Add(country);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var countryIds = await dbContext.Countries
            .Where(country => country.IsoAlpha2Code == "DE"
                || country.IsoAlpha2Code == "US"
                || country.IsoAlpha2Code == "SY")
            .ToDictionaryAsync(country => country.IsoAlpha2Code, country => country.Id, cancellationToken);

        var regions = new[]
        {
            (Country: "DE", Code: "BE", Name: "Berlin"),
            (Country: "US", Code: "CA", Name: "California"),
            (Country: "SY", Code: "DI", Name: "Damascus"),
            (Country: "SY", Code: "HL", Name: "Aleppo"),
            (Country: "SY", Code: "HM", Name: "Homs")
        };

        foreach (var region in regions)
        {
            var countryId = countryIds[region.Country];
            if (!await dbContext.Regions.AnyAsync(
                    item => item.CountryId == countryId && item.Code == region.Code,
                    cancellationToken))
            {
                dbContext.Regions.Add(new Region
                {
                    CountryId = countryId,
                    Code = region.Code,
                    Name = region.Name
                });
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedSettingsAsync(CancellationToken cancellationToken)
    {
        var settings = new[]
        {
            new AppSetting
            {
                Key = "catalog.default-currency",
                Value = "EUR",
                Description = "Default catalog currency.",
                IsPublic = true
            },
            new AppSetting
            {
                Key = "localization.default-language",
                Value = "en",
                Description = "Default content language.",
                IsPublic = true
            }
        };

        foreach (var setting in settings)
        {
            if (!await dbContext.AppSettings.AnyAsync(item => item.Key == setting.Key, cancellationToken))
            {
                dbContext.AppSettings.Add(setting);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}

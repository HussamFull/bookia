using System.Data;
using System.Security.Cryptography;
using Bookia.Application.Abstractions.Storage;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Bookia.Infrastructure.Persistence.Seed;

public sealed class BookiaSeeder(
    BookiaDbContext dbContext,
    RoleManager<IdentityRole<Guid>> roleManager,
    IPrivateBookStorage privateBookStorage,
    UserManager<ApplicationUser> userManager,
    IConfiguration configuration)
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

            await SeedSuperAdminAsync(cancellationToken);
            await SeedCurrenciesAsync(cancellationToken);
            await SeedCountriesAndRegionsAsync(cancellationToken);
            await SeedShippingAndTaxRulesAsync(cancellationToken);
            await SeedCatalogAsync(cancellationToken);
            await SeedCouponsAsync(cancellationToken);
            await SeedSettingsAsync(cancellationToken);
            await SeedSupportContentAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
    }

    private async Task SeedSuperAdminAsync(CancellationToken cancellationToken)
    {
        string? email = configuration["Seed:SuperAdmin:Email"]?.Trim();
        string? password = configuration["Seed:SuperAdmin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = "Bookia Super Administrator",
                IsActive = true
            };
            var createResult = await userManager.CreateAsync(user, password);
            if (!createResult.Succeeded)
            {
                string errors = string.Join("; ", createResult.Errors.Select(error => $"{error.Code}: {error.Description}"));
                throw new InvalidOperationException($"Could not create the configured SuperAdmin account. {errors}");
            }
        }

        if (!await userManager.IsInRoleAsync(user, "SuperAdmin"))
        {
            var roleResult = await userManager.AddToRoleAsync(user, "SuperAdmin");
            if (!roleResult.Succeeded)
            {
                string errors = string.Join("; ", roleResult.Errors.Select(error => $"{error.Code}: {error.Description}"));
                throw new InvalidOperationException($"Could not assign the SuperAdmin role. {errors}");
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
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
                LocalizedNamesJson = """{"ar":"ألمانيا","en":"Germany"}""",
                DefaultCurrencyCode = "EUR", PhonePrefix = "+49"
            },
            new Country
            {
                IsoAlpha2Code = "US", IsoAlpha3Code = "USA", Name = "United States",
                LocalizedNamesJson = """{"ar":"الولايات المتحدة","en":"United States"}""",
                DefaultCurrencyCode = "USD", PhonePrefix = "+1"
            },
            new Country
            {
                IsoAlpha2Code = "SY", IsoAlpha3Code = "SYR", Name = "Syria",
                LocalizedNamesJson = """{"ar":"سوريا","en":"Syria"}""",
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
        var countryNames = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["DE"] = "ألمانيا",
            ["US"] = "الولايات المتحدة",
            ["SY"] = "سوريا"
        };
        var storedCountries = await dbContext.Countries
            .Where(country => countryIds.Values.Contains(country.Id))
            .ToListAsync(cancellationToken);
        foreach (var country in storedCountries.Where(country => country.LocalizedNamesJson is null))
        {
            country.LocalizedNamesJson = System.Text.Json.JsonSerializer.Serialize(
                new Dictionary<string, string>
                {
                    ["en"] = country.Name,
                    ["ar"] = countryNames[country.IsoAlpha2Code]
                });
        }

        var regions = new[]
        {
            (Country: "DE", Code: "BE", Name: "Berlin", ArabicName: "برلين"),
            (Country: "US", Code: "CA", Name: "California", ArabicName: "كاليفورنيا"),
            (Country: "SY", Code: "DI", Name: "Damascus", ArabicName: "دمشق"),
            (Country: "SY", Code: "HL", Name: "Aleppo", ArabicName: "حلب"),
            (Country: "SY", Code: "HM", Name: "Homs", ArabicName: "حمص")
        };

        foreach (var region in regions)
        {
            var countryId = countryIds[region.Country];
            var storedRegion = await dbContext.Regions.SingleOrDefaultAsync(
                item => item.CountryId == countryId && item.Code == region.Code,
                cancellationToken);
            if (storedRegion is null)
            {
                dbContext.Regions.Add(new Region
                {
                    CountryId = countryId,
                    Code = region.Code,
                    Name = region.Name,
                    LocalizedNamesJson = System.Text.Json.JsonSerializer.Serialize(
                        new Dictionary<string, string> { ["en"] = region.Name, ["ar"] = region.ArabicName })
                });
            }
            else if (storedRegion.LocalizedNamesJson is null)
            {
                storedRegion.LocalizedNamesJson = System.Text.Json.JsonSerializer.Serialize(
                    new Dictionary<string, string>
                    {
                        ["en"] = region.Name,
                        ["ar"] = region.ArabicName
                    });
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedShippingAndTaxRulesAsync(CancellationToken cancellationToken)
    {
        var countryIds = await dbContext.Countries.AsNoTracking()
            .Where(country => country.IsoAlpha2Code == "DE" ||
                country.IsoAlpha2Code == "US" ||
                country.IsoAlpha2Code == "SY")
            .ToDictionaryAsync(country => country.IsoAlpha2Code, country => country.Id, cancellationToken);
        var zones = new[]
        {
            (Code: "DE", Name: "Germany Zone"),
            (Code: "US", Name: "United States Zone"),
            (Code: "SY", Name: "Syria Zone")
        };
        foreach (var seed in zones)
        {
            var zone = await dbContext.ShippingZones
                .SingleOrDefaultAsync(item => item.Name == seed.Name, cancellationToken);
            if (zone is null)
            {
                zone = new ShippingZone
                {
                    Name = seed.Name,
                    CountryCodesJson = System.Text.Json.JsonSerializer.Serialize(new[] { seed.Code }),
                    IsActive = true
                };
                dbContext.ShippingZones.Add(zone);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            var standard = await GetOrCreateShippingMethodAsync(
                "STANDARD",
                "Standard",
                "Standard delivery service.",
                5,
                10,
                cancellationToken);
            var express = await GetOrCreateShippingMethodAsync(
                "EXPRESS",
                "Express",
                "Express delivery service.",
                1,
                3,
                cancellationToken);

            var rates = new[]
            {
                (MethodId: standard.Id, Currency: "EUR", Base: 4.99m, PerKg: 1.50m, FreeMinimum: 50m),
                (MethodId: express.Id, Currency: "EUR", Base: 11.99m, PerKg: 2.50m, FreeMinimum: (decimal?)null),
                (MethodId: standard.Id, Currency: "USD", Base: 5.49m, PerKg: 1.75m, FreeMinimum: 55m),
                (MethodId: express.Id, Currency: "USD", Base: 13.49m, PerKg: 2.75m, FreeMinimum: (decimal?)null),
                (MethodId: standard.Id, Currency: "SYP", Base: 65000m, PerKg: 20000m, FreeMinimum: 750000m),
                (MethodId: express.Id, Currency: "SYP", Base: 150000m, PerKg: 35000m, FreeMinimum: (decimal?)null)
            };
            foreach (var rate in rates)
            {
                if (!await dbContext.ShippingRates.AnyAsync(
                        item => item.ShippingZoneId == zone.Id &&
                            item.ShippingMethodId == rate.MethodId &&
                            item.CurrencyCode == rate.Currency,
                        cancellationToken))
                {
                    dbContext.ShippingRates.Add(new ShippingRate
                    {
                        ShippingZoneId = zone.Id,
                        ShippingMethodId = rate.MethodId,
                        CurrencyCode = rate.Currency,
                        BaseRate = rate.Base,
                        PerKilogramRate = rate.PerKg,
                        FreeShippingMinimumOrder = rate.FreeMinimum
                    });
                }
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        foreach (var countryEntry in countryIds)
        {
            await AddInactiveTaxPlaceholderAsync(countryEntry.Value, null, cancellationToken);
            var regions = await dbContext.Regions.AsNoTracking()
                .Where(region => region.CountryId == countryEntry.Value)
                .Select(region => region.Id)
                .ToListAsync(cancellationToken);
            foreach (var regionId in regions)
            {
                await AddInactiveTaxPlaceholderAsync(countryEntry.Value, regionId, cancellationToken);
            }
        }
    }

    private async Task<ShippingMethod> GetOrCreateShippingMethodAsync(
        string code,
        string name,
        string description,
        int minimumDays,
        int maximumDays,
        CancellationToken cancellationToken)
    {
        var method = await dbContext.ShippingMethods
            .SingleOrDefaultAsync(item => item.Code == code, cancellationToken);
        if (method is not null)
        {
            return method;
        }

        method = new ShippingMethod
        {
            Code = code,
            Name = name,
            Description = description,
            EstimatedDeliveryMinDays = minimumDays,
            EstimatedDeliveryMaxDays = maximumDays,
            IsActive = true
        };
        dbContext.ShippingMethods.Add(method);
        await dbContext.SaveChangesAsync(cancellationToken);
        return method;
    }

    private async Task AddInactiveTaxPlaceholderAsync(
        Guid countryId,
        Guid? regionId,
        CancellationToken cancellationToken)
    {
        bool exists = await dbContext.TaxRules.AnyAsync(
            rule => rule.CountryId == countryId &&
                rule.RegionId == regionId &&
                rule.ProductType == null &&
                rule.CalculationType == TaxCalculationType.Exempt &&
                !rule.IsActive,
            cancellationToken);
        if (exists)
        {
            return;
        }

        dbContext.TaxRules.Add(new TaxRule
        {
            CountryId = countryId,
            RegionId = regionId,
            CalculationType = TaxCalculationType.Exempt,
            Value = 0m,
            IsInclusive = false,
            IsActive = false
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedCatalogAsync(CancellationToken cancellationToken)
    {
        var categorySeeds = new[]
        {
            new CategorySeed("fiction", "Fiction", "الأدب والرواية", null, 1),
            new CategorySeed("technology", "Technology", "التقنية", null, 2),
            new CategorySeed("children", "Children", "كتب الأطفال", null, 3),
            new CategorySeed("history", "History", "التاريخ", null, 4),
            new CategorySeed("literature", "Literature", "الأدب", "fiction", 1),
            new CategorySeed("programming", "Programming", "البرمجة", "technology", 1)
        };

        foreach (var seed in categorySeeds)
        {
            var category = await dbContext.Categories
                .SingleOrDefaultAsync(item => item.Slug == seed.Slug, cancellationToken);
            if (category is null)
            {
                var parent = seed.ParentSlug is null
                    ? null
                    : await dbContext.Categories.SingleAsync(
                        item => item.Slug == seed.ParentSlug,
                        cancellationToken);
                category = new Category
                {
                    Slug = seed.Slug,
                    ParentCategoryId = parent?.Id,
                    DisplayOrder = seed.DisplayOrder,
                    IsActive = true
                };
                dbContext.Categories.Add(category);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            await AddCategoryTranslationAsync(category.Id, "en", seed.EnglishName, cancellationToken);
            await AddCategoryTranslationAsync(category.Id, "ar", seed.ArabicName, cancellationToken);
        }

        var authors = new[]
        {
            new Author { Slug = "layla-haddad", Name = "Layla Haddad" },
            new Author { Slug = "samir-khalil", Name = "Samir Khalil" },
            new Author { Slug = "nora-mansour", Name = "Nora Mansour" }
        };
        foreach (var author in authors)
        {
            if (!await dbContext.Authors.AnyAsync(item => item.Slug == author.Slug, cancellationToken))
            {
                dbContext.Authors.Add(author);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        var countries = await dbContext.Countries
            .ToDictionaryAsync(country => country.IsoAlpha2Code, cancellationToken);
        var publisherSeeds = new[]
        {
            new Publisher { Name = "Bookia Press", CountryId = countries["DE"].Id },
            new Publisher { Name = "Cedar House Publishing", CountryId = countries["SY"].Id }
        };
        foreach (var publisher in publisherSeeds)
        {
            if (!await dbContext.Publishers.AnyAsync(item => item.Name == publisher.Name, cancellationToken))
            {
                dbContext.Publishers.Add(publisher);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        var categoryIds = await dbContext.Categories
            .ToDictionaryAsync(category => category.Slug, category => category.Id, cancellationToken);
        var authorIds = await dbContext.Authors
            .ToDictionaryAsync(author => author.Slug, author => author.Id, cancellationToken);
        var publisherIds = await dbContext.Publishers
            .ToDictionaryAsync(publisher => publisher.Name, publisher => publisher.Id, cancellationToken);
        var books = new[]
        {
            new BookSeed(
                "quiet-page", "The Quiet Page", "الصفحة الهادئة", "9780000000001", "literature",
                "layla-haddad", "Cedar House Publishing", ProductType.Physical, BookFormat.Paperback,
                14.99m, 16.49m, 175000m, 24, 184, 4.7m, 256),
            new BookSeed(
                "city-of-letters", "City of Letters", "مدينة الرسائل", "9780000000002", "literature",
                "samir-khalil", "Cedar House Publishing", ProductType.Physical, BookFormat.Hardcover,
                22m, 24m, 260000m, 12, 132, 4.5m, 384),
            new BookSeed(
                "first-steps-in-code", "First Steps in Code", "خطواتك الأولى في البرمجة", "9780000000003", "programming",
                "nora-mansour", "Bookia Press", ProductType.Digital, BookFormat.Pdf,
                9.5m, 10.5m, 110000m, 0, 211, 4.8m, 198),
            new BookSeed(
                "stories-under-the-moon", "Stories Under the Moon", "حكايات تحت القمر", "9780000000004", "children",
                "layla-haddad", "Cedar House Publishing", ProductType.Physical, BookFormat.Paperback,
                11m, 12m, 125000m, 35, 91, 4.6m, 96),
            new BookSeed(
                "world-history-illustrated", "World History Illustrated", "تاريخ العالم المصور", "9780000000005", "history",
                "samir-khalil", "Bookia Press", ProductType.Physical, BookFormat.Hardcover,
                27m, 29m, 315000m, 8, 77, 4.4m, 512),
            new BookSeed(
                "modern-dotnet-guide", "Modern .NET Guide", "دليل دوت نت الحديث", "9780000000006", "programming",
                "nora-mansour", "Bookia Press", ProductType.Digital, BookFormat.Epub,
                12m, 13m, 140000m, 0, 65, 4.9m, 320)
        };

        var warehouse = await dbContext.Warehouses
            .SingleOrDefaultAsync(item => item.Name == "Bookia Main Warehouse", cancellationToken);
        if (warehouse is null)
        {
            warehouse = new Warehouse
            {
                Name = "Bookia Main Warehouse",
                CountryId = countries["DE"].Id,
                Address = "Berlin, Germany",
                IsActive = true
            };
            dbContext.Warehouses.Add(warehouse);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        foreach (var seed in books)
        {
            var book = await dbContext.Books
                .SingleOrDefaultAsync(item => item.Slug == seed.Slug, cancellationToken);
            if (book is not null)
            {
                continue;
            }

            book = new Book
            {
                Slug = seed.Slug,
                Isbn13 = seed.Isbn13,
                PublisherId = publisherIds[seed.PublisherName],
                CategoryId = categoryIds[seed.CategorySlug],
                ProductType = seed.ProductType,
                PublicationDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-seed.SalesCount % 90)),
                LanguageCode = "en",
                PageCount = seed.PageCount,
                AverageRating = seed.Rating,
                ReviewCount = Math.Max(1, (int)(seed.SalesCount / 3)),
                SalesCount = seed.SalesCount,
                IsActive = true,
                IsPublished = true
            };
            dbContext.Books.Add(book);
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.BookTranslations.AddRange(
                new BookTranslation
                {
                    BookId = book.Id,
                    LanguageCode = "en",
                    Title = seed.EnglishTitle,
                    Description = $"A sample Bookia catalog title: {seed.EnglishTitle}."
                },
                new BookTranslation
                {
                    BookId = book.Id,
                    LanguageCode = "ar",
                    Title = seed.ArabicTitle,
                    Description = $"عنوان تجريبي من كتالوج بوكية: {seed.ArabicTitle}."
                });
            dbContext.BookAuthors.Add(new BookAuthor
            {
                BookId = book.Id,
                AuthorId = authorIds[seed.AuthorSlug],
                SortOrder = 0
            });
            dbContext.BookImages.Add(new BookImage
            {
                BookId = book.Id,
                StorageKey = $"catalog/covers/{seed.Slug}.jpg",
                AltText = seed.EnglishTitle,
                DisplayOrder = 0,
                IsCover = true
            });
            var variant = new BookVariant
            {
                BookId = book.Id,
                Sku = $"BOOKIA-{seed.Slug.ToUpperInvariant()}",
                Format = seed.Format,
                ProductType = seed.ProductType,
                IsActive = true
            };
            dbContext.BookVariants.Add(variant);
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.BookVariantPrices.AddRange(
                new BookVariantPrice { BookVariantId = variant.Id, CurrencyCode = "EUR", Amount = seed.EurPrice },
                new BookVariantPrice { BookVariantId = variant.Id, CurrencyCode = "USD", Amount = seed.UsdPrice },
                new BookVariantPrice { BookVariantId = variant.Id, CurrencyCode = "SYP", Amount = seed.SypPrice });
            if (seed.ProductType == ProductType.Physical)
            {
                dbContext.Inventories.Add(new Inventory
                {
                    BookVariantId = variant.Id,
                    WarehouseId = warehouse.Id,
                    QuantityOnHand = seed.Stock,
                    QuantityReserved = 0,
                    ReorderThreshold = 5
                });
            }

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await SeedDigitalAssetsAsync(cancellationToken);

        var banner = await dbContext.Banners
            .SingleOrDefaultAsync(item => item.Title == "Discover your next favorite", cancellationToken);
        if (banner is null)
        {
            banner = new Banner
            {
                Title = "Discover your next favorite",
                ImageStorageKey = "catalog/banners/home-discover.jpg",
                TargetType = BannerTargetType.Category,
                TargetId = categoryIds["literature"],
                DisplayOrder = 1,
                IsActive = true
            };
            dbContext.Banners.Add(banner);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        if (!await dbContext.BannerTranslations.AnyAsync(
                item => item.BannerId == banner.Id && item.LanguageCode == "en",
                cancellationToken))
        {
            dbContext.BannerTranslations.AddRange(
                new BannerTranslation
                {
                    BannerId = banner.Id,
                    LanguageCode = "en",
                    Title = "Discover your next favorite"
                },
                new BannerTranslation
                {
                    BannerId = banner.Id,
                    LanguageCode = "ar",
                    Title = "اكتشف كتابك المفضل القادم"
                });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedDigitalAssetsAsync(CancellationToken cancellationToken)
    {
        var variants = await dbContext.BookVariants.AsNoTracking()
            .Where(item => item.ProductType == ProductType.Digital ||
                item.ProductType == ProductType.PhysicalAndDigital)
            .Where(item => item.Format == BookFormat.Pdf || item.Format == BookFormat.Epub)
            .Select(item => new { item.Id, item.Format })
            .ToListAsync(cancellationToken);

        foreach (var variant in variants)
        {
            string format = variant.Format == BookFormat.Pdf ? "PDF" : "EPUB";
            string storageKey = $"books/{variant.Id:N}/v1.{format.ToLowerInvariant()}";
            var asset = await dbContext.BookDigitalAssets.SingleOrDefaultAsync(
                item => item.BookVariantId == variant.Id && item.Version == 1,
                cancellationToken);
            if (asset is not null)
            {
                await privateBookStorage.EnsureSampleAssetAsync(
                    asset.PrivateStorageKey,
                    asset.FileFormat,
                    cancellationToken);
                continue;
            }

            await privateBookStorage.EnsureSampleAssetAsync(storageKey, format, cancellationToken);
            await using var stream = await privateBookStorage.OpenReadAsync(storageKey, cancellationToken);
            string checksum = Convert.ToHexString(
                await SHA256.HashDataAsync(stream, cancellationToken)).ToLowerInvariant();
            dbContext.BookDigitalAssets.Add(new BookDigitalAsset
            {
                BookVariantId = variant.Id,
                PrivateStorageKey = storageKey,
                FileFormat = format,
                FileSizeBytes = stream.Length,
                Checksum = checksum,
                Version = 1,
                UploadedAtUtc = DateTimeOffset.UtcNow,
                IsActive = true
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedCouponsAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var coupons = new[]
        {
            new Coupon
            {
                Code = "WELCOME10",
                Description = "10% off eligible cart totals.",
                DiscountType = DiscountType.Percentage,
                Value = 10m,
                StartsAtUtc = now.AddDays(-1),
                EndsAtUtc = now.AddYears(2),
                MinimumSubtotal = 20m,
                MaximumDiscount = 15m,
                TotalUsageLimit = 10000,
                PerUserUsageLimit = 1,
                IsActive = true
            },
            new Coupon
            {
                Code = "SAVE5",
                Description = "Save EUR 5 on your order.",
                DiscountType = DiscountType.FixedAmount,
                Value = 5m,
                CurrencyCode = "EUR",
                StartsAtUtc = now.AddDays(-1),
                EndsAtUtc = now.AddYears(2),
                TotalUsageLimit = 10000,
                PerUserUsageLimit = 2,
                IsActive = true
            }
        };

        foreach (var coupon in coupons)
        {
            if (!await dbContext.Coupons.AnyAsync(item => item.Code == coupon.Code, cancellationToken))
            {
                dbContext.Coupons.Add(coupon);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task AddCategoryTranslationAsync(
        Guid categoryId,
        string languageCode,
        string name,
        CancellationToken cancellationToken)
    {
        if (!await dbContext.CategoryTranslations.AnyAsync(
                item => item.CategoryId == categoryId && item.LanguageCode == languageCode,
                cancellationToken))
        {
            dbContext.CategoryTranslations.Add(new CategoryTranslation
            {
                CategoryId = categoryId,
                LanguageCode = languageCode,
                Name = name
            });
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private sealed record CategorySeed(
        string Slug,
        string EnglishName,
        string ArabicName,
        string? ParentSlug,
        int DisplayOrder);

    private sealed record BookSeed(
        string Slug,
        string EnglishTitle,
        string ArabicTitle,
        string Isbn13,
        string CategorySlug,
        string AuthorSlug,
        string PublisherName,
        ProductType ProductType,
        BookFormat Format,
        decimal EurPrice,
        decimal UsdPrice,
        decimal SypPrice,
        int Stock,
        long SalesCount,
        decimal Rating,
        int PageCount);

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

    private async Task SeedSupportContentAsync(CancellationToken cancellationToken)
    {
        var faqs = new[]
        {
            new Faq
            {
                LanguageCode = "en",
                Question = "How can I track my order?",
                Answer = "Sign in and open your order history to see the latest order and shipment status.",
                DisplayOrder = 1
            },
            new Faq
            {
                LanguageCode = "ar",
                Question = "كيف يمكنني تتبع طلبي؟",
                Answer = "سجّل الدخول وافتح سجل الطلبات للاطلاع على أحدث حالة للطلب والشحنة.",
                DisplayOrder = 1
            },
            new Faq
            {
                LanguageCode = "en",
                Question = "How do I request a return?",
                Answer = "Open a delivered order and submit a return request for eligible item quantities within the configured return period.",
                DisplayOrder = 2
            },
            new Faq
            {
                LanguageCode = "ar",
                Question = "كيف أطلب إرجاع منتج؟",
                Answer = "افتح طلبًا تم تسليمه وأرسل طلب إرجاع للكميات المؤهلة خلال فترة الإرجاع المضبوطة.",
                DisplayOrder = 2
            }
        };
        foreach (var faq in faqs)
        {
            bool exists = await dbContext.Faqs.AnyAsync(
                item => item.LanguageCode == faq.LanguageCode &&
                    item.Question == faq.Question,
                cancellationToken);
            if (!exists)
            {
                dbContext.Faqs.Add(faq);
            }
        }

        var pages = new[]
        {
            new ContentPage
            {
                Slug = "privacy-policy",
                LanguageCode = "en",
                Title = "Privacy Policy",
                Body = "Development draft: describe the personal data Bookia collects, how it is used and protected, retention periods, and customer privacy rights. Replace this draft with counsel-reviewed policy text before production.",
                PublishedAtUtc = DateTimeOffset.UtcNow
            },
            new ContentPage
            {
                Slug = "privacy-policy",
                LanguageCode = "ar",
                Title = "سياسة الخصوصية",
                Body = "مسودة تطوير: وضّح البيانات الشخصية التي تجمعها Bookia وكيفية استخدامها وحمايتها وفترات الاحتفاظ بها وحقوق العملاء. استبدل هذه المسودة بنص تراجعه جهة قانونية قبل الإنتاج.",
                PublishedAtUtc = DateTimeOffset.UtcNow
            },
            new ContentPage
            {
                Slug = "terms-and-conditions",
                LanguageCode = "en",
                Title = "Terms and Conditions",
                Body = "Development draft: describe account, ordering, payment, delivery, returns, and acceptable-use terms. Replace this draft with jurisdiction-specific, counsel-reviewed terms before production.",
                PublishedAtUtc = DateTimeOffset.UtcNow
            },
            new ContentPage
            {
                Slug = "terms-and-conditions",
                LanguageCode = "ar",
                Title = "الشروط والأحكام",
                Body = "مسودة تطوير: وضّح شروط الحساب والطلبات والدفع والتوصيل والإرجاع والاستخدام المقبول. استبدل هذه المسودة بشروط خاصة بالاختصاص القضائي تراجعها جهة قانونية قبل الإنتاج.",
                PublishedAtUtc = DateTimeOffset.UtcNow
            }
        };
        foreach (var page in pages)
        {
            bool exists = await dbContext.ContentPages.AnyAsync(
                item => item.Slug == page.Slug &&
                    item.LanguageCode == page.LanguageCode &&
                    item.Version == page.Version,
                cancellationToken);
            if (!exists)
            {
                dbContext.ContentPages.Add(page);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}

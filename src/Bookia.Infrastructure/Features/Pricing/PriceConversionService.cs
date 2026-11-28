using Bookia.Application.Abstractions.Pricing;
using Bookia.Application.Abstractions.Time;
using Bookia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Infrastructure.Features.Pricing;

public sealed class PriceConversionService(
    BookiaDbContext dbContext,
    IDateTimeProvider dateTimeProvider) : IPriceConversionService
{
    public async Task<IReadOnlyDictionary<Guid, decimal?>> GetVariantPricesAsync(
        IReadOnlyCollection<Guid> variantIds,
        string currencyCode,
        CancellationToken cancellationToken)
    {
        if (variantIds.Count == 0)
        {
            return new Dictionary<Guid, decimal?>();
        }

        string targetCode = currencyCode.Trim().ToUpperInvariant();
        int decimalDigits = await dbContext.Currencies.AsNoTracking()
            .Where(currency => currency.Code == targetCode && currency.IsEnabled)
            .Select(currency => (int?)currency.DecimalDigits)
            .SingleOrDefaultAsync(cancellationToken) ?? 2;
        var priceRows = await dbContext.BookVariantPrices.AsNoTracking()
            .Where(price => variantIds.Contains(price.BookVariantId))
            .OrderBy(price => price.CurrencyCode)
            .ToListAsync(cancellationToken);
        var rates = await dbContext.ExchangeRates.AsNoTracking()
            .Where(rate => rate.QuoteCurrencyCode == targetCode &&
                rate.IsActive &&
                rate.EffectiveAtUtc <= dateTimeProvider.UtcNow)
            .OrderByDescending(rate => rate.EffectiveAtUtc)
            .ToListAsync(cancellationToken);
        var rateByBaseCurrency = rates.GroupBy(rate => rate.BaseCurrencyCode)
            .ToDictionary(group => group.Key, group => group.First().Rate);

        return priceRows.GroupBy(price => price.BookVariantId)
            .ToDictionary(
                group => group.Key,
                group =>
                {
                    var exact = group.FirstOrDefault(price => price.CurrencyCode == targetCode);
                    if (exact is not null)
                    {
                        return (decimal?)exact.Amount;
                    }

                    var convertible = group
                        .Where(price => rateByBaseCurrency.ContainsKey(price.CurrencyCode))
                        .Select(price => price.Amount * rateByBaseCurrency[price.CurrencyCode])
                        .Cast<decimal?>()
                        .FirstOrDefault();
                    return convertible.HasValue
                        ? decimal.Round(convertible.Value, decimalDigits, MidpointRounding.AwayFromZero)
                        : null;
                });
    }

    public async Task<decimal?> ConvertAsync(
        decimal amount,
        string sourceCurrencyCode,
        string targetCurrencyCode,
        CancellationToken cancellationToken)
    {
        string sourceCode = sourceCurrencyCode.Trim().ToUpperInvariant();
        string targetCode = targetCurrencyCode.Trim().ToUpperInvariant();
        if (sourceCode == targetCode)
        {
            return amount;
        }

        var target = await dbContext.Currencies.AsNoTracking()
            .Where(currency => currency.Code == targetCode && currency.IsEnabled)
            .Select(currency => new { currency.Code, currency.DecimalDigits })
            .SingleOrDefaultAsync(cancellationToken);
        if (target is null)
        {
            return null;
        }

        var rate = await dbContext.ExchangeRates.AsNoTracking()
            .Where(item => item.BaseCurrencyCode == sourceCode &&
                item.QuoteCurrencyCode == targetCode &&
                item.IsActive &&
                item.EffectiveAtUtc <= dateTimeProvider.UtcNow)
            .OrderByDescending(item => item.EffectiveAtUtc)
            .Select(item => (decimal?)item.Rate)
            .FirstOrDefaultAsync(cancellationToken);
        return rate.HasValue
            ? decimal.Round(amount * rate.Value, target.DecimalDigits, MidpointRounding.AwayFromZero)
            : null;
    }
}

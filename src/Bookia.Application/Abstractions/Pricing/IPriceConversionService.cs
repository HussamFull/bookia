namespace Bookia.Application.Abstractions.Pricing;

public interface IPriceConversionService
{
    Task<IReadOnlyDictionary<Guid, decimal?>> GetVariantPricesAsync(
        IReadOnlyCollection<Guid> variantIds,
        string currencyCode,
        CancellationToken cancellationToken);

    Task<decimal?> ConvertAsync(
        decimal amount,
        string sourceCurrencyCode,
        string targetCurrencyCode,
        CancellationToken cancellationToken);
}

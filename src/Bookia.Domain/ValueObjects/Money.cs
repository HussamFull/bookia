using Bookia.Domain.Common;
using Bookia.Domain.Exceptions;

namespace Bookia.Domain.ValueObjects;

/// <summary>
/// Represents a monetary amount paired with an ISO 4217 currency code.
/// </summary>
public sealed record Money
{
    private Money(decimal amount, string currencyCode)
    {
        Amount = amount;
        CurrencyCode = currencyCode;
    }

    /// <summary>
    /// Gets the decimal monetary amount.
    /// </summary>
    public decimal Amount { get; }

    /// <summary>
    /// Gets the normalized 3-letter ISO 4217 currency code (e.g. EUR, USD, SYP).
    /// </summary>
    public string CurrencyCode { get; }

    /// <summary>
    /// Creates a validated non-negative <see cref="Money"/> instance rounded using away-from-zero midpoint rounding.
    /// </summary>
    public static Money Of(decimal amount, string currencyCode, int decimalDigits = 2)
    {
        var normalizedCode = Guard.AgainstInvalidCurrencyCode(currencyCode);
        Guard.AgainstNegative(amount, nameof(amount));

        if (decimalDigits is < 0 or > 4)
        {
            throw new DomainValidationException(
                nameof(decimalDigits),
                "Currency decimal digits must be between 0 and 4.",
                "Validation.InvalidCurrencyScale");
        }

        decimal rounded = decimal.Round(amount, decimalDigits, MidpointRounding.AwayFromZero);
        return new Money(rounded, normalizedCode);
    }

    /// <summary>
    /// Creates a zero-amount <see cref="Money"/> instance in the specified currency.
    /// </summary>
    public static Money Zero(string currencyCode) => Of(0m, currencyCode);

    /// <summary>
    /// Adds two monetary values of the same currency.
    /// </summary>
    public Money Add(Money other, int decimalDigits = 2)
    {
        ArgumentNullException.ThrowIfNull(other);
        EnsureSameCurrency(other);
        return Of(Amount + other.Amount, CurrencyCode, decimalDigits);
    }

    /// <summary>
    /// Subtracts another monetary value of the same currency without allowing negative results.
    /// </summary>
    public Money Subtract(Money other, int decimalDigits = 2)
    {
        ArgumentNullException.ThrowIfNull(other);
        EnsureSameCurrency(other);

        decimal result = Amount - other.Amount;
        if (result < 0m)
        {
            throw new BusinessRuleViolationException(
                "Money.InsufficientAmount",
                $"Cannot subtract {other.Amount} {other.CurrencyCode} from {Amount} {CurrencyCode}.");
        }

        return Of(result, CurrencyCode, decimalDigits);
    }

    /// <summary>
    /// Multiplies this monetary value by a non-negative quantity.
    /// </summary>
    public Money Multiply(int quantity, int decimalDigits = 2)
    {
        if (quantity < 0)
        {
            throw new DomainValidationException(
                nameof(quantity),
                "Quantity multiplier cannot be negative.",
                "Validation.NegativeQuantity");
        }

        return Of(Amount * quantity, CurrencyCode, decimalDigits);
    }

    private void EnsureSameCurrency(Money other)
    {
        if (!string.Equals(CurrencyCode, other.CurrencyCode, StringComparison.Ordinal))
        {
            throw new BusinessRuleViolationException(
                "Money.CurrencyMismatch",
                $"Cannot combine amounts in '{CurrencyCode}' and '{other.CurrencyCode}'.");
        }
    }
}

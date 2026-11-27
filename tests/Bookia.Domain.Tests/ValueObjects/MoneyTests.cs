using Bookia.Domain.Exceptions;
using Bookia.Domain.ValueObjects;

namespace Bookia.Domain.Tests.ValueObjects;

public sealed class MoneyTests
{
    [Fact]
    public void Of_RoundsAwayFromZeroAndNormalizesCurrency()
    {
        Money price = Money.Of(19.995m, "eur");

        Assert.Equal(20.00m, price.Amount);
        Assert.Equal("EUR", price.CurrencyCode);
    }

    [Fact]
    public void Of_SupportsZeroDecimalCurrencies()
    {
        Money syp = Money.Of(25000.6m, "SYP", decimalDigits: 0);

        Assert.Equal(25001m, syp.Amount);
        Assert.Equal("SYP", syp.CurrencyCode);
    }

    [Fact]
    public void Add_SameCurrency_ReturnsSum()
    {
        var a = Money.Of(12.50m, "USD");
        var b = Money.Of(7.25m, "USD");

        Money total = a.Add(b);

        Assert.Equal(19.75m, total.Amount);
        Assert.Equal("USD", total.CurrencyCode);
    }

    [Fact]
    public void Add_DifferentCurrencies_ThrowsBusinessRuleViolation()
    {
        var eur = Money.Of(10m, "EUR");
        var usd = Money.Of(10m, "USD");

        var ex = Assert.Throws<BusinessRuleViolationException>(() => eur.Add(usd));

        Assert.Equal("Money.CurrencyMismatch", ex.ErrorCode);
    }

    [Fact]
    public void Subtract_WhenResultWouldBeNegative_ThrowsBusinessRuleViolation()
    {
        var small = Money.Of(5m, "EUR");
        var large = Money.Of(10m, "EUR");

        var ex = Assert.Throws<BusinessRuleViolationException>(() => small.Subtract(large));

        Assert.Equal("Money.InsufficientAmount", ex.ErrorCode);
    }

    [Fact]
    public void Multiply_ComputesExactLineTotal()
    {
        var unitPrice = Money.Of(14.99m, "USD");

        Money lineTotal = unitPrice.Multiply(3);

        Assert.Equal(44.97m, lineTotal.Amount);
        Assert.Equal("USD", lineTotal.CurrencyCode);
    }
}

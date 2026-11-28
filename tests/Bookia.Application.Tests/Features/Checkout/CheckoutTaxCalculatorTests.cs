using Bookia.Application.Features.Checkout;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;

namespace Bookia.Application.Tests.Features.Checkout;

public sealed class CheckoutTaxCalculatorTests
{
    [Fact]
    public void PercentageTax_WhenInclusive_ExtractsTaxFromTheTaxableTotal()
    {
        var result = CheckoutTaxCalculator.Calculate(
            120m,
            quantity: 1,
            new TaxRule
            {
                CalculationType = TaxCalculationType.Percentage,
                Value = 20m,
                IsInclusive = true
            },
            decimalDigits: 2);

        Assert.Equal(20m, result.Amount);
        Assert.True(result.IsIncludedInPrice);
    }

    [Fact]
    public void FixedTax_IsCalculatedPerQuantity()
    {
        var result = CheckoutTaxCalculator.Calculate(
            30m,
            quantity: 3,
            new TaxRule
            {
                CalculationType = TaxCalculationType.FixedAmount,
                Value = 2m
            },
            decimalDigits: 2);

        Assert.Equal(6m, result.Amount);
        Assert.False(result.IsIncludedInPrice);
    }
}

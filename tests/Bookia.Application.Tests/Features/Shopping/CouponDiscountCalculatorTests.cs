using Bookia.Application.Features.Shopping;

namespace Bookia.Application.Tests.Features.Shopping;

public sealed class CouponDiscountCalculatorTests
{
    [Fact]
    public void PercentageDiscount_RespectsMaximumAndCurrencyPrecision()
    {
        var discount = CouponDiscountCalculator.CalculatePercentageDiscount(
            subtotal: 100m,
            percentage: 25m,
            maximumDiscount: 12.345m,
            decimalDigits: 2);

        Assert.Equal(12.35m, discount);
    }

    [Fact]
    public void FixedDiscount_IsCappedAtSubtotal()
    {
        var discount = CouponDiscountCalculator.CalculateFixedDiscount(
            subtotal: 4.25m,
            convertedAmount: 5m,
            decimalDigits: 2);

        Assert.Equal(4.25m, discount);
    }
}

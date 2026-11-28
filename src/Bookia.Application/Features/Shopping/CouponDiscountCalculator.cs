namespace Bookia.Application.Features.Shopping;

public static class CouponDiscountCalculator
{
    public static decimal CalculatePercentageDiscount(
        decimal subtotal,
        decimal percentage,
        decimal? maximumDiscount,
        int decimalDigits)
    {
        decimal discount = subtotal * percentage / 100m;
        if (maximumDiscount.HasValue)
        {
            discount = Math.Min(discount, maximumDiscount.Value);
        }

        return decimal.Round(Math.Min(discount, subtotal), decimalDigits, MidpointRounding.AwayFromZero);
    }

    public static decimal CalculateFixedDiscount(
        decimal subtotal,
        decimal convertedAmount,
        int decimalDigits) =>
        decimal.Round(Math.Min(convertedAmount, subtotal), decimalDigits, MidpointRounding.AwayFromZero);
}

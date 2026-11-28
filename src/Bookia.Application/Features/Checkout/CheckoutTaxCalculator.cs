using Bookia.Domain.Entities;
using Bookia.Domain.Enums;

namespace Bookia.Application.Features.Checkout;

public readonly record struct TaxCalculation(decimal Amount, bool IsIncludedInPrice);

public static class CheckoutTaxCalculator
{
    public static TaxCalculation Calculate(decimal taxableAmount, int quantity, TaxRule? rule, int decimalDigits)
    {
        if (rule is null || rule.CalculationType == TaxCalculationType.Exempt)
        {
            return new TaxCalculation(0m, false);
        }

        decimal tax = rule.CalculationType switch
        {
            TaxCalculationType.Percentage when rule.IsInclusive =>
                taxableAmount * rule.Value / (100m + rule.Value),
            TaxCalculationType.Percentage => taxableAmount * rule.Value / 100m,
            TaxCalculationType.FixedAmount => rule.Value * quantity,
            _ => 0m
        };
        return new TaxCalculation(
            decimal.Round(tax, decimalDigits, MidpointRounding.AwayFromZero),
            rule.IsInclusive);
    }
}

namespace Bookia.Domain.Enums;

/// <summary>Defines how tax is calculated for a tax rule.</summary>
public enum TaxCalculationType
{
    Percentage = 0,
    FixedAmount = 1,
    Exempt = 2
}

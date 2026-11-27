using Bookia.Domain.Common;
using Bookia.Domain.Exceptions;

namespace Bookia.Domain.Tests.Common;

public sealed class GuardTests
{
    [Fact]
    public void AgainstNullOrWhiteSpace_TrimsValidInput()
    {
        string result = Guard.AgainstNullOrWhiteSpace("  Clean Code  ", "Title");

        Assert.Equal("Clean Code", result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AgainstNullOrWhiteSpace_ThrowsDomainValidationException(string? invalid)
    {
        var ex = Assert.Throws<DomainValidationException>(() => Guard.AgainstNullOrWhiteSpace(invalid, "Title"));

        Assert.Single(ex.Errors);
        Assert.Equal("Title", ex.Errors[0].Field);
        Assert.Equal("Validation.TitleEmpty", ex.Errors[0].Code);
    }

    [Theory]
    [InlineData("eur", "EUR")]
    [InlineData(" usd ", "USD")]
    [InlineData("SYP", "SYP")]
    public void AgainstInvalidCurrencyCode_NormalizesValidIsoCodes(string input, string expected)
    {
        string actual = Guard.AgainstInvalidCurrencyCode(input);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("EU")]
    [InlineData("EURO")]
    [InlineData("12A")]
    [InlineData("")]
    public void AgainstInvalidCurrencyCode_RejectsInvalidCodes(string invalid)
    {
        Assert.Throws<DomainValidationException>(() => Guard.AgainstInvalidCurrencyCode(invalid));
    }

    [Fact]
    public void AgainstNegative_ThrowsOnNegativeAmount()
    {
        Assert.Throws<DomainValidationException>(() => Guard.AgainstNegative(-0.01m, "Price"));
    }
}

using Bookia.Application.Features.Catalog;

namespace Bookia.Application.Tests.Features.Catalog;

public sealed class BookQueryValidatorTests
{
    private readonly BookQueryValidator _validator = new();

    [Fact]
    public void Validate_AcceptsSupportedFiltersAndCaseInsensitiveFormat()
    {
        var query = new BookQuery(
            "novel",
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "ePub",
            5,
            25,
            true,
            "toprated",
            1,
            20);

        var result = _validator.Validate(query);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_RejectsOutOfRangePaginationAndInvalidSortAndFormat()
    {
        var query = new BookQuery(
            null,
            null,
            null,
            null,
            "Unknown",
            null,
            null,
            null,
            "Random",
            0,
            101);

        var result = _validator.Validate(query);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.PropertyName == nameof(BookQuery.Page));
        Assert.Contains(result.Errors, error => error.PropertyName == nameof(BookQuery.PageSize));
        Assert.Contains(result.Errors, error => error.PropertyName == nameof(BookQuery.Format));
        Assert.Contains(result.Errors, error => error.PropertyName == nameof(BookQuery.Sort));
    }

    [Fact]
    public void Validate_RejectsNegativeOrInvertedPriceRanges()
    {
        var negative = new BookQuery(null, null, null, null, null, -1, null, null, null);
        var inverted = new BookQuery(null, null, null, null, null, 20, 10, null, null);

        Assert.False(_validator.Validate(negative).IsValid);
        Assert.False(_validator.Validate(inverted).IsValid);
    }
}

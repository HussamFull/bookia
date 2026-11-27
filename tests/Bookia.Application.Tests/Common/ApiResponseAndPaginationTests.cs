using Bookia.Application.Common.Models;

namespace Bookia.Application.Tests.Common;

public sealed class ApiResponseAndPaginationTests
{
    [Fact]
    public void ApiResponse_Ok_SetsExpectedContractFields()
    {
        var response = ApiResponse<string>.Ok("payload", "Done", "trace-123");

        Assert.True(response.Success);
        Assert.Equal("Done", response.Message);
        Assert.Equal("payload", response.Data);
        Assert.Null(response.Errors);
        Assert.Equal("trace-123", response.TraceId);
    }

    [Fact]
    public void PagedResult_Create_CalculatesPagesCorrectly()
    {
        var result = PagedResult<int>.Create([1, 2, 3], page: 1, pageSize: 20, totalCount: 45);

        Assert.Equal(3, result.TotalPages);
        Assert.False(result.HasPreviousPage);
        Assert.True(result.HasNextPage);
    }

    [Fact]
    public void PaginationQueryValidator_RejectsOutOfBoundsPageSize()
    {
        var validator = new PaginationQueryValidator();
        var invalid = new PaginationQuery { Page = 0, PageSize = 101 };

        var validationResult = validator.Validate(invalid);

        Assert.False(validationResult.IsValid);
        Assert.Equal(2, validationResult.Errors.Count);
    }
}

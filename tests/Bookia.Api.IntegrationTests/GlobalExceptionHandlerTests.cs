using System.Net;
using System.Text.Json;
using Bookia.Api.Middleware;
using Bookia.Domain.Exceptions;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bookia.Api.IntegrationTests;

public sealed class GlobalExceptionHandlerTests
{
    private sealed class FakeHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Bookia.Api";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Fact]
    public async Task TryHandleAsync_MapsDomainValidationExceptionTo400WithErrors()
    {
        var handler = new GlobalExceptionHandler(
            NullLogger<GlobalExceptionHandler>.Instance,
            new FakeHostEnvironment(Environments.Production));

        var context = new DefaultHttpContext
        {
            TraceIdentifier = "trace-val-1"
        };
        context.Response.Body = new MemoryStream();

        var exception = new DomainValidationException("email", "Invalid email format.", "Validation.InvalidEmail");

        bool handled = await handler.TryHandleAsync(context, exception, CancellationToken.None);

        Assert.True(handled);
        Assert.Equal((int)HttpStatusCode.BadRequest, context.Response.StatusCode);

        context.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.False(doc.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("trace-val-1", doc.RootElement.GetProperty("traceId").GetString());
        Assert.Equal("Validation.InvalidEmail", doc.RootElement.GetProperty("errors")[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task TryHandleAsync_MapsFluentValidationExceptionTo400CamelCaseField()
    {
        var handler = new GlobalExceptionHandler(
            NullLogger<GlobalExceptionHandler>.Instance,
            new FakeHostEnvironment(Environments.Production));

        var context = new DefaultHttpContext { TraceIdentifier = "trace-fv-1" };
        context.Response.Body = new MemoryStream();

        var failure = new ValidationFailure("PageSize", "PageSize must be <= 100.")
        {
            ErrorCode = "Validation.InvalidPageSize"
        };
        var exception = new ValidationException([failure]);

        await handler.TryHandleAsync(context, exception, CancellationToken.None);

        Assert.Equal((int)HttpStatusCode.BadRequest, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal("pageSize", doc.RootElement.GetProperty("errors")[0].GetProperty("field").GetString());
    }

    [Fact]
    public async Task TryHandleAsync_HidesInternalExceptionMessageInProduction()
    {
        var handler = new GlobalExceptionHandler(
            NullLogger<GlobalExceptionHandler>.Instance,
            new FakeHostEnvironment(Environments.Production));

        var context = new DefaultHttpContext { TraceIdentifier = "trace-500-1" };
        context.Response.Body = new MemoryStream();

        var exception = new InvalidOperationException("Sensitive SQL connection string leak");

        await handler.TryHandleAsync(context, exception, CancellationToken.None);

        Assert.Equal((int)HttpStatusCode.InternalServerError, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        string body = await new StreamReader(context.Response.Body).ReadToEndAsync();
        Assert.DoesNotContain("Sensitive SQL", body);
    }

    [Theory]
    [InlineData("notfound", HttpStatusCode.NotFound)]
    [InlineData("conflict", HttpStatusCode.Conflict)]
    [InlineData("forbidden", HttpStatusCode.Forbidden)]
    [InlineData("unauthorized", HttpStatusCode.Unauthorized)]
    [InlineData("business", HttpStatusCode.UnprocessableEntity)]
    public async Task TryHandleAsync_MapsKnownDomainExceptionsToExpectedStatusCodes(
        string kind,
        HttpStatusCode expectedStatus)
    {
        var handler = new GlobalExceptionHandler(
            NullLogger<GlobalExceptionHandler>.Instance,
            new FakeHostEnvironment(Environments.Production));

        var context = new DefaultHttpContext { TraceIdentifier = "trace-map" };
        context.Response.Body = new MemoryStream();

        Exception exception = kind switch
        {
            "notfound" => new NotFoundException("Book", Guid.Empty),
            "conflict" => new ConflictException("Catalog.DuplicateSku", "Duplicate SKU."),
            "forbidden" => new ForbiddenException(),
            "unauthorized" => new UnauthorizedException(),
            _ => new BusinessRuleViolationException("Money.CurrencyMismatch", "Currency mismatch.")
        };

        await handler.TryHandleAsync(context, exception, CancellationToken.None);

        Assert.Equal((int)expectedStatus, context.Response.StatusCode);
    }
}

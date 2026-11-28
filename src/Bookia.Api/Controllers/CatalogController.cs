using System.Security.Claims;
using Bookia.Api.Extensions;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Catalog;
using Bookia.Application.Features.Profile;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookia.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/v1")]
[Produces("application/json")]
public sealed class CatalogController(
    ICatalogService catalogService,
    IProfileService profileService) : ControllerBase
{
    [HttpGet("categories")]
    [Tags("Categories")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<CategoryResponse>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<CategoryResponse>>>> GetCategories(
        CancellationToken cancellationToken)
    {
        var categories = await catalogService.GetCategoriesAsync(
            Request.GetRequestLanguageCode(),
            cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<CategoryResponse>>.Ok(
            categories,
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpGet("categories/{categoryId:guid}")]
    [Tags("Categories")]
    [ProducesResponseType(typeof(ApiResponse<CategoryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<CategoryResponse>>> GetCategory(
        Guid categoryId,
        CancellationToken cancellationToken)
    {
        var category = await catalogService.GetCategoryAsync(
            categoryId,
            Request.GetRequestLanguageCode(),
            cancellationToken);
        return Ok(ApiResponse<CategoryResponse>.Ok(category, traceId: HttpContext.TraceIdentifier));
    }

    [HttpGet("books")]
    [Tags("Books")]
    [ProducesResponseType(typeof(ApiResponse<BookPageResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiResponse<BookPageResponse>>> GetBooks(
        [FromQuery] BookQuery query,
        IValidator<BookQuery> validator,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(query, cancellationToken);
        if (!validation.IsValid)
        {
            var errors = validation.Errors
                .Select(error => new ErrorDetail(
                    string.IsNullOrWhiteSpace(error.ErrorCode) ? "Validation.Failed" : error.ErrorCode,
                    string.IsNullOrWhiteSpace(error.PropertyName)
                        ? null
                        : char.ToLowerInvariant(error.PropertyName[0]) + error.PropertyName[1..],
                    error.ErrorMessage))
                .ToArray();
            return BadRequest(ApiResponse<BookPageResponse>.Fail(
                "Validation failed.",
                errors,
                HttpContext.TraceIdentifier));
        }

        string currency = await ResolveCurrencyAsync(cancellationToken);
        var books = await catalogService.GetBooksAsync(
            query,
            Request.GetRequestLanguageCode(),
            currency,
            cancellationToken);
        return Ok(ApiResponse<BookPageResponse>.Ok(books, traceId: HttpContext.TraceIdentifier));
    }

    [HttpGet("books/{idOrSlug}")]
    [Tags("Books")]
    [ProducesResponseType(typeof(ApiResponse<BookDetailsResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<BookDetailsResponse>>> GetBook(
        string idOrSlug,
        CancellationToken cancellationToken)
    {
        string currency = await ResolveCurrencyAsync(cancellationToken);
        var book = await catalogService.GetBookAsync(
            idOrSlug,
            Request.GetRequestLanguageCode(),
            currency,
            cancellationToken);
        return Ok(ApiResponse<BookDetailsResponse>.Ok(book, traceId: HttpContext.TraceIdentifier));
    }

    [HttpGet("localization/countries")]
    [Tags("Localization")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<CountryResponse>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<CountryResponse>>>> GetCountries(
        CancellationToken cancellationToken)
    {
        var countries = await catalogService.GetCountriesAsync(
            Request.GetRequestLanguageCode(),
            cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<CountryResponse>>.Ok(
            countries,
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpGet("localization/currencies")]
    [Tags("Localization")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<CurrencyResponse>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<CurrencyResponse>>>> GetCurrencies(
        CancellationToken cancellationToken)
    {
        var currencies = await catalogService.GetCurrenciesAsync(cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<CurrencyResponse>>.Ok(
            currencies,
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpGet("localization/countries/{countryCode}/regions")]
    [Tags("Localization")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<RegionResponse>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<RegionResponse>>>> GetRegions(
        string countryCode,
        CancellationToken cancellationToken)
    {
        var regions = await catalogService.GetRegionsAsync(
            countryCode,
            Request.GetRequestLanguageCode(),
            cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<RegionResponse>>.Ok(
            regions,
            traceId: HttpContext.TraceIdentifier));
    }

    private async Task<string> ResolveCurrencyAsync(CancellationToken cancellationToken)
    {
        var requested = Request.Headers["X-Currency"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(requested))
        {
            return requested;
        }

        var subject = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(subject, out var userId)
            ? (await profileService.GetProfileAsync(userId, cancellationToken)).PreferredCurrencyCode
            : "EUR";
    }
}

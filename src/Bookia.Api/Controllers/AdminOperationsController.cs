using System.ComponentModel.DataAnnotations;
using Bookia.Api.Extensions;
using Bookia.Application.Common.Models;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Api.Controllers;

[ApiController]
[Authorize(Policy = SecurityExtensions.AdminPolicyName)]
[Route("api/v1/admin")]
[Produces("application/json")]
[Tags("Admin operations")]
public sealed class AdminOperationsController : AdminAuditControllerBase
{
    private static readonly HashSet<string> EditableSettings =
        new(StringComparer.Ordinal)
        {
            "catalog.default-currency",
            "localization.default-language"
        };

    private readonly BookiaDbContext _dbContext;

    public AdminOperationsController(BookiaDbContext dbContext) : base(dbContext) =>
        _dbContext = dbContext;

    [HttpGet("coupons")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminCouponResponse>>>> GetCoupons(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        ValidatePage(page, pageSize);
        int total = await _dbContext.Coupons.CountAsync(cancellationToken);
        var couponEntities = await _dbContext.Coupons.AsNoTracking()
            .OrderByDescending(item => item.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        var coupons = couponEntities.Select(ToCouponResponse).ToArray();
        return Ok(ApiResponse<PagedResult<AdminCouponResponse>>.Ok(
            PagedResult<AdminCouponResponse>.Create(coupons, page, pageSize, total),
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPost("coupons")]
    public async Task<ActionResult<ApiResponse<AdminEntityResponse>>> CreateCoupon(
        AdminCouponRequest request,
        CancellationToken cancellationToken)
    {
        ValidateCoupon(request);
        var coupon = new Coupon();
        ApplyCoupon(coupon, request);
        _dbContext.Coupons.Add(coupon);
        AddAudit(GetActorUserId(), "Coupon.Created", nameof(Coupon), coupon.Id.ToString(), null,
            new { coupon.Code, coupon.DiscountType, coupon.Value, coupon.IsActive });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<AdminEntityResponse>.Ok(new AdminEntityResponse(coupon.Id), "Coupon created.", HttpContext.TraceIdentifier));
    }

    [HttpPut("coupons/{id:guid}")]
    public async Task<ActionResult<ApiResponse<AdminEntityResponse>>> UpdateCoupon(
        Guid id,
        AdminCouponRequest request,
        CancellationToken cancellationToken)
    {
        ValidateCoupon(request);
        var coupon = await _dbContext.Coupons.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Coupon", id);
        var before = new { coupon.Code, coupon.DiscountType, coupon.Value, coupon.IsActive };
        ApplyCoupon(coupon, request);
        AddAudit(GetActorUserId(), "Coupon.Updated", nameof(Coupon), id.ToString(), before,
            new { coupon.Code, coupon.DiscountType, coupon.Value, coupon.IsActive });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse<AdminEntityResponse>.Ok(new AdminEntityResponse(id), "Coupon updated.", HttpContext.TraceIdentifier));
    }

    [HttpDelete("coupons/{id:guid}")]
    public async Task<ActionResult<ApiResponse<object?>>> DeleteCoupon(Guid id, CancellationToken cancellationToken)
    {
        var coupon = await _dbContext.Coupons.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Coupon", id);
        coupon.IsActive = false;
        AddAudit(GetActorUserId(), "Coupon.Deactivated", nameof(Coupon), id.ToString(),
            new { IsActive = true }, new { coupon.IsActive });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse.Ok("Coupon deactivated.", HttpContext.TraceIdentifier));
    }

    [HttpGet("reviews")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminReviewResponse>>>> GetReviews(
        [FromQuery] string? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        ValidatePage(page, pageSize);
        var reviews = _dbContext.BookReviews.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<ReviewStatus>(status, true, out var reviewStatus) || !Enum.IsDefined(reviewStatus))
            {
                throw new DomainValidationException("status", "The review status is invalid.", "Reviews.StatusInvalid");
            }

            reviews = reviews.Where(item => item.Status == reviewStatus);
        }

        int total = await reviews.CountAsync(cancellationToken);
        var rows = await reviews.OrderByDescending(item => item.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(item => new AdminReviewResponse(
                item.Id,
                item.BookId,
                item.UserId,
                item.Rating,
                item.Title,
                item.Body,
                item.Status.ToString(),
                item.CreatedAtUtc))
            .ToListAsync(cancellationToken);
        return Ok(ApiResponse<PagedResult<AdminReviewResponse>>.Ok(
            PagedResult<AdminReviewResponse>.Create(rows, page, pageSize, total),
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPut("reviews/{id:guid}/moderation")]
    public async Task<ActionResult<ApiResponse<AdminReviewResponse>>> ModerateReview(
        Guid id,
        AdminReviewModerationRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ReviewStatus>(request.Decision, true, out var status) ||
            status is not (ReviewStatus.Approved or ReviewStatus.Rejected))
        {
            throw new DomainValidationException("decision", "Decision must be Approved or Rejected.", "Reviews.DecisionInvalid");
        }

        var review = await _dbContext.BookReviews.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Review", id);
        string before = review.Status.ToString();
        review.Status = status;
        var book = await _dbContext.Books.SingleAsync(item => item.Id == review.BookId, cancellationToken);
        var approved = _dbContext.BookReviews.Where(item => item.BookId == book.Id && item.Status == ReviewStatus.Approved);
        book.ReviewCount = await approved.CountAsync(cancellationToken);
        book.AverageRating = book.ReviewCount == 0
            ? 0m
            : await approved.AverageAsync(item => (decimal)item.Rating, cancellationToken);
        AddAudit(GetActorUserId(), $"Review.{status}", nameof(BookReview), id.ToString(),
            new { Status = before }, new { Status = status.ToString() });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse<AdminReviewResponse>.Ok(
            new AdminReviewResponse(
                review.Id, review.BookId, review.UserId, review.Rating, review.Title, review.Body, review.Status.ToString(), review.CreatedAtUtc),
            "Review moderated.",
            HttpContext.TraceIdentifier));
    }

    [HttpGet("contact-messages")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminContactMessageResponse>>>> GetContactMessages(
        [FromQuery] string? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        ValidatePage(page, pageSize);
        var messages = _dbContext.ContactMessages.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<ContactMessageStatus>(status, true, out var messageStatus) || !Enum.IsDefined(messageStatus))
            {
                throw new DomainValidationException("status", "The contact message status is invalid.", "Support.StatusInvalid");
            }

            messages = messages.Where(item => item.Status == messageStatus);
        }

        int total = await messages.CountAsync(cancellationToken);
        var items = await messages.OrderByDescending(item => item.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(item => new AdminContactMessageResponse(
                item.Id,
                item.UserId,
                item.Name,
                item.Email,
                item.Subject,
                item.Message,
                item.Status.ToString(),
                item.AdminResponse,
                item.CreatedAtUtc))
            .ToListAsync(cancellationToken);
        return Ok(ApiResponse<PagedResult<AdminContactMessageResponse>>.Ok(
            PagedResult<AdminContactMessageResponse>.Create(items, page, pageSize, total),
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPut("contact-messages/{id:guid}")]
    public async Task<ActionResult<ApiResponse<object?>>> UpdateContactMessage(
        Guid id,
        AdminContactMessageUpdateRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ContactMessageStatus>(request.Status, true, out var status) ||
            !Enum.IsDefined(status) ||
            request.AdminResponse?.Length > 4000)
        {
            throw new DomainValidationException("status", "A valid status and response are required.", "Support.UpdateInvalid");
        }

        var message = await _dbContext.ContactMessages.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Contact message", id);
        var before = new { Status = message.Status.ToString(), message.AdminResponse };
        message.Status = status;
        message.AdminResponse = request.AdminResponse?.Trim();
        message.RespondedBy = GetActorUserId().ToString();
        message.RespondedAtUtc = DateTimeOffset.UtcNow;
        AddAudit(GetActorUserId(), "ContactMessage.Updated", nameof(ContactMessage), id.ToString(), before,
            new { Status = status.ToString(), message.AdminResponse });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse.Ok("Contact message updated.", HttpContext.TraceIdentifier));
    }

    [HttpGet("faqs")]
    public async Task<ActionResult<ApiResponse<PagedResult<Faq>>>> GetFaqs(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        ValidatePage(page, pageSize);
        int total = await _dbContext.Faqs.CountAsync(cancellationToken);
        var items = await _dbContext.Faqs.AsNoTracking()
            .OrderBy(item => item.DisplayOrder)
            .ThenBy(item => item.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return Ok(ApiResponse<PagedResult<Faq>>.Ok(
            PagedResult<Faq>.Create(items, page, pageSize, total),
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPost("faqs")]
    public async Task<ActionResult<ApiResponse<AdminEntityResponse>>> CreateFaq(
        AdminFaqRequest request,
        CancellationToken cancellationToken)
    {
        ValidateFaq(request);
        var faq = new Faq
        {
            LanguageCode = request.LanguageCode.Trim().ToLowerInvariant(),
            Question = request.Question.Trim(),
            Answer = request.Answer.Trim(),
            DisplayOrder = request.DisplayOrder,
            IsActive = request.IsActive
        };
        _dbContext.Faqs.Add(faq);
        AddAudit(GetActorUserId(), "Faq.Created", nameof(Faq), faq.Id.ToString(), null,
            new { faq.LanguageCode, faq.Question, faq.IsActive });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<AdminEntityResponse>.Ok(new AdminEntityResponse(faq.Id), "FAQ created.", HttpContext.TraceIdentifier));
    }

    [HttpPut("faqs/{id:guid}")]
    public async Task<ActionResult<ApiResponse<object?>>> UpdateFaq(
        Guid id,
        AdminFaqRequest request,
        CancellationToken cancellationToken)
    {
        ValidateFaq(request);
        var faq = await _dbContext.Faqs.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("FAQ", id);
        var before = new { faq.LanguageCode, faq.Question, faq.Answer, faq.IsActive };
        faq.LanguageCode = request.LanguageCode.Trim().ToLowerInvariant();
        faq.Question = request.Question.Trim();
        faq.Answer = request.Answer.Trim();
        faq.DisplayOrder = request.DisplayOrder;
        faq.IsActive = request.IsActive;
        AddAudit(GetActorUserId(), "Faq.Updated", nameof(Faq), id.ToString(), before,
            new { faq.LanguageCode, faq.Question, faq.Answer, faq.IsActive });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse.Ok("FAQ updated.", HttpContext.TraceIdentifier));
    }

    [HttpDelete("faqs/{id:guid}")]
    public async Task<ActionResult<ApiResponse<object?>>> DeleteFaq(Guid id, CancellationToken cancellationToken)
    {
        var faq = await _dbContext.Faqs.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("FAQ", id);
        _dbContext.Faqs.Remove(faq);
        AddAudit(GetActorUserId(), "Faq.Deleted", nameof(Faq), id.ToString(), new { faq.Question }, null);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse.Ok("FAQ deleted.", HttpContext.TraceIdentifier));
    }

    [HttpGet("content-pages")]
    public async Task<ActionResult<ApiResponse<PagedResult<ContentPage>>>> GetContentPages(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        ValidatePage(page, pageSize);
        int total = await _dbContext.ContentPages.CountAsync(cancellationToken);
        var items = await _dbContext.ContentPages.AsNoTracking()
            .OrderBy(item => item.Slug).ThenBy(item => item.LanguageCode).ThenByDescending(item => item.Version)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return Ok(ApiResponse<PagedResult<ContentPage>>.Ok(
            PagedResult<ContentPage>.Create(items, page, pageSize, total),
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPost("content-pages")]
    public async Task<ActionResult<ApiResponse<AdminEntityResponse>>> CreateContentPage(
        AdminContentPageRequest request,
        CancellationToken cancellationToken)
    {
        ValidateContentPage(request);
        string slug = request.Slug.Trim().ToLowerInvariant();
        string language = request.LanguageCode.Trim().ToLowerInvariant();
        if (await _dbContext.ContentPages.AnyAsync(item => item.Slug == slug && item.LanguageCode == language, cancellationToken))
        {
            throw new ConflictException("ContentPages.AlreadyExists", "A page with this slug and language already exists.");
        }

        var page = new ContentPage
        {
            Slug = slug,
            LanguageCode = language,
            Title = request.Title.Trim(),
            Body = request.Body,
            Version = 1,
            PublishedAtUtc = request.IsPublished ? DateTimeOffset.UtcNow : null,
            IsActive = request.IsActive
        };
        _dbContext.ContentPages.Add(page);
        AddAudit(GetActorUserId(), "ContentPage.Created", nameof(ContentPage), page.Id.ToString(), null,
            new { page.Slug, page.LanguageCode, page.Version, page.IsActive, IsPublished = request.IsPublished });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<AdminEntityResponse>.Ok(new AdminEntityResponse(page.Id), "Content page created.", HttpContext.TraceIdentifier));
    }

    [HttpPut("content-pages/{id:guid}")]
    public async Task<ActionResult<ApiResponse<AdminEntityResponse>>> UpdateContentPage(
        Guid id,
        AdminContentPageRequest request,
        CancellationToken cancellationToken)
    {
        ValidateContentPage(request);
        var page = await _dbContext.ContentPages.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Content page", id);
        var before = new { page.Version, page.IsActive, PublishedAtUtc = page.PublishedAtUtc };
        page.Version = checked(page.Version + 1);
        page.Title = request.Title.Trim();
        page.Body = request.Body;
        page.IsActive = request.IsActive;
        page.PublishedAtUtc = request.IsPublished ? DateTimeOffset.UtcNow : null;
        AddAudit(GetActorUserId(), "ContentPage.Updated", nameof(ContentPage), id.ToString(), before,
            new { page.Version, page.IsActive, PublishedAtUtc = page.PublishedAtUtc });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse<AdminEntityResponse>.Ok(new AdminEntityResponse(id), "Content page updated.", HttpContext.TraceIdentifier));
    }

    [HttpDelete("content-pages/{id:guid}")]
    public async Task<ActionResult<ApiResponse<object?>>> DeleteContentPage(Guid id, CancellationToken cancellationToken)
    {
        var page = await _dbContext.ContentPages.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Content page", id);
        page.IsActive = false;
        AddAudit(GetActorUserId(), "ContentPage.Deactivated", nameof(ContentPage), id.ToString(),
            new { IsActive = true }, new { page.IsActive });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse.Ok("Content page deactivated.", HttpContext.TraceIdentifier));
    }

    [HttpGet("settings")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AppSetting>>>> GetSettings(CancellationToken cancellationToken)
    {
        var settings = await _dbContext.AppSettings.AsNoTracking()
            .Where(item => item.IsPublic || EditableSettings.Contains(item.Key))
            .OrderBy(item => item.Key)
            .ToListAsync(cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<AppSetting>>.Ok(settings, traceId: HttpContext.TraceIdentifier));
    }

    [HttpPut("settings/{key}")]
    public async Task<ActionResult<ApiResponse<object?>>> UpdateSetting(
        string key,
        AdminSettingUpdateRequest request,
        CancellationToken cancellationToken)
    {
        if (!EditableSettings.Contains(key) || string.IsNullOrWhiteSpace(request.Value) || request.Value.Length > 4000)
        {
            throw new ForbiddenException("Settings.KeyNotEditable", "This setting is not on the administrator allow-list.");
        }

        var setting = await _dbContext.AppSettings.SingleOrDefaultAsync(item => item.Key == key, cancellationToken)
            ?? throw new NotFoundException("App setting", key);
        string before = setting.Value;
        setting.Value = request.Value.Trim();
        AddAudit(GetActorUserId(), "AppSetting.Updated", nameof(AppSetting), key,
            new { Value = before }, new { Value = setting.Value });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse.Ok("Setting updated.", HttpContext.TraceIdentifier));
    }

    [HttpGet("exchange-rates")]
    public async Task<ActionResult<ApiResponse<PagedResult<ExchangeRate>>>> GetExchangeRates(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        ValidatePage(page, pageSize);
        int total = await _dbContext.ExchangeRates.CountAsync(cancellationToken);
        var rates = await _dbContext.ExchangeRates.AsNoTracking()
            .OrderByDescending(item => item.EffectiveAtUtc)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return Ok(ApiResponse<PagedResult<ExchangeRate>>.Ok(
            PagedResult<ExchangeRate>.Create(rates, page, pageSize, total),
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPost("exchange-rates")]
    public async Task<ActionResult<ApiResponse<AdminEntityResponse>>> CreateExchangeRate(
        AdminExchangeRateRequest request,
        CancellationToken cancellationToken)
    {
        ValidateExchangeRate(request);
        var rate = new ExchangeRate
        {
            BaseCurrencyCode = request.BaseCurrencyCode.Trim().ToUpperInvariant(),
            QuoteCurrencyCode = request.QuoteCurrencyCode.Trim().ToUpperInvariant(),
            Rate = request.Rate,
            Provider = request.Provider.Trim(),
            EffectiveAtUtc = request.EffectiveAtUtc,
            FetchedAtUtc = DateTimeOffset.UtcNow,
            IsActive = request.IsActive
        };
        _dbContext.ExchangeRates.Add(rate);
        AddAudit(GetActorUserId(), "ExchangeRate.Created", nameof(ExchangeRate), rate.Id.ToString(), null,
            new { rate.BaseCurrencyCode, rate.QuoteCurrencyCode, rate.Rate, rate.IsActive });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<AdminEntityResponse>.Ok(new AdminEntityResponse(rate.Id), "Exchange rate created.", HttpContext.TraceIdentifier));
    }

    [HttpPut("exchange-rates/{id:guid}")]
    public async Task<ActionResult<ApiResponse<object?>>> UpdateExchangeRate(
        Guid id,
        AdminExchangeRateRequest request,
        CancellationToken cancellationToken)
    {
        ValidateExchangeRate(request);
        var rate = await _dbContext.ExchangeRates.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Exchange rate", id);
        var before = new { rate.Rate, rate.IsActive, rate.EffectiveAtUtc };
        rate.BaseCurrencyCode = request.BaseCurrencyCode.Trim().ToUpperInvariant();
        rate.QuoteCurrencyCode = request.QuoteCurrencyCode.Trim().ToUpperInvariant();
        rate.Rate = request.Rate;
        rate.Provider = request.Provider.Trim();
        rate.EffectiveAtUtc = request.EffectiveAtUtc;
        rate.FetchedAtUtc = DateTimeOffset.UtcNow;
        rate.IsActive = request.IsActive;
        AddAudit(GetActorUserId(), "ExchangeRate.Updated", nameof(ExchangeRate), id.ToString(), before,
            new { rate.Rate, rate.IsActive, rate.EffectiveAtUtc });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse.Ok("Exchange rate updated.", HttpContext.TraceIdentifier));
    }

    private static AdminCouponResponse ToCouponResponse(Coupon item) =>
        new(item.Id, item.Code, item.Description, item.DiscountType.ToString(), item.Value,
            item.CurrencyCode, item.StartsAtUtc, item.EndsAtUtc, item.IsActive, item.UsageCount);

    private static void ApplyCoupon(Coupon coupon, AdminCouponRequest request)
    {
        if (!Enum.TryParse<DiscountType>(request.DiscountType, true, out var discountType) || !Enum.IsDefined(discountType))
        {
            throw new DomainValidationException("discountType", "The discount type is invalid.", "Coupons.DiscountTypeInvalid");
        }

        coupon.Code = request.Code.Trim().ToUpperInvariant();
        coupon.Description = request.Description?.Trim();
        coupon.DiscountType = discountType;
        coupon.Value = request.Value;
        coupon.CurrencyCode = string.IsNullOrWhiteSpace(request.CurrencyCode) ? null : request.CurrencyCode.Trim().ToUpperInvariant();
        coupon.StartsAtUtc = request.StartsAtUtc;
        coupon.EndsAtUtc = request.EndsAtUtc;
        coupon.MinimumSubtotal = request.MinimumSubtotal;
        coupon.MaximumDiscount = request.MaximumDiscount;
        coupon.TotalUsageLimit = request.TotalUsageLimit;
        coupon.PerUserUsageLimit = request.PerUserUsageLimit;
        coupon.EligibilityJson = request.EligibilityJson;
        coupon.IsActive = request.IsActive;
    }

    private static void ValidateCoupon(AdminCouponRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Code) ||
            request.Code.Length > 80 ||
            request.Value <= 0m ||
            request.StartsAtUtc >= request.EndsAtUtc ||
            request.MinimumSubtotal < 0m ||
            request.MaximumDiscount < 0m ||
            request.TotalUsageLimit < 1 ||
            request.PerUserUsageLimit < 1 ||
            request.Description?.Length > 1000 ||
            request.EligibilityJson?.Length > 10000)
        {
            throw new DomainValidationException("coupon", "Coupon values and validity period are invalid.", "Coupons.RequestInvalid");
        }
    }

    private static void ValidateFaq(AdminFaqRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.LanguageCode) ||
            string.IsNullOrWhiteSpace(request.Question) ||
            string.IsNullOrWhiteSpace(request.Answer))
        {
            throw new DomainValidationException("faq", "Language, question, and answer are required.", "Faqs.RequestInvalid");
        }
    }

    private static void ValidateContentPage(AdminContentPageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Slug) ||
            string.IsNullOrWhiteSpace(request.LanguageCode) ||
            string.IsNullOrWhiteSpace(request.Title) ||
            string.IsNullOrWhiteSpace(request.Body) ||
            request.Body.Length > 100000)
        {
            throw new DomainValidationException("page", "Slug, language, title, and page body are required.", "ContentPages.RequestInvalid");
        }
    }

    private static void ValidateExchangeRate(AdminExchangeRateRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.BaseCurrencyCode) ||
            string.IsNullOrWhiteSpace(request.QuoteCurrencyCode) ||
            string.IsNullOrWhiteSpace(request.Provider) ||
            request.BaseCurrencyCode.Length != 3 ||
            request.QuoteCurrencyCode.Length != 3 ||
            request.Provider.Length > 100 ||
            request.BaseCurrencyCode.Equals(request.QuoteCurrencyCode, StringComparison.OrdinalIgnoreCase) ||
            request.Rate <= 0m ||
            request.EffectiveAtUtc == default)
        {
            throw new DomainValidationException("rate", "The exchange rate details are invalid.", "ExchangeRates.RequestInvalid");
        }
    }

    private static void ValidatePage(int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            throw new DomainValidationException("page", "Page must be positive and page size must be between 1 and 100.", "Validation.InvalidPagination");
        }
    }
}

public sealed record AdminCouponRequest(
    [Required, MaxLength(80)] string Code,
    [MaxLength(1000)] string? Description,
    [Required, MaxLength(40)] string DiscountType,
    [Range(typeof(decimal), "0.0001", "9999999999999999")] decimal Value,
    [MaxLength(3)] string? CurrencyCode,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc,
    decimal? MinimumSubtotal,
    decimal? MaximumDiscount,
    int? TotalUsageLimit,
    int? PerUserUsageLimit,
    [MaxLength(10000)] string? EligibilityJson,
    bool IsActive);

public sealed record AdminCouponResponse(
    Guid Id,
    string Code,
    string? Description,
    string DiscountType,
    decimal Value,
    string? CurrencyCode,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc,
    bool IsActive,
    int UsageCount);

public sealed record AdminReviewResponse(
    Guid Id,
    Guid BookId,
    Guid UserId,
    int Rating,
    string? Title,
    string? Body,
    string Status,
    DateTimeOffset CreatedAtUtc);

public sealed record AdminReviewModerationRequest([Required, MaxLength(40)] string Decision);

public sealed record AdminContactMessageResponse(
    Guid Id,
    Guid? UserId,
    string Name,
    string Email,
    string Subject,
    string Message,
    string Status,
    string? AdminResponse,
    DateTimeOffset CreatedAtUtc);

public sealed record AdminContactMessageUpdateRequest(
    [Required, MaxLength(40)] string Status,
    [MaxLength(4000)] string? AdminResponse);

public sealed record AdminFaqRequest(
    [Required, MaxLength(10)] string LanguageCode,
    [Required, MaxLength(1000)] string Question,
    [Required, MaxLength(6000)] string Answer,
    int DisplayOrder,
    bool IsActive);

public sealed record AdminContentPageRequest(
    [Required, MaxLength(180)] string Slug,
    [Required, MaxLength(10)] string LanguageCode,
    [Required, MaxLength(300)] string Title,
    [Required] string Body,
    bool IsPublished,
    bool IsActive);

public sealed record AdminSettingUpdateRequest([Required, MaxLength(4000)] string Value);

public sealed record AdminExchangeRateRequest(
    [Required, MaxLength(3)] string BaseCurrencyCode,
    [Required, MaxLength(3)] string QuoteCurrencyCode,
    [Range(typeof(decimal), "0.00000001", "9999999999")] decimal Rate,
    [Required, MaxLength(100)] string Provider,
    DateTimeOffset EffectiveAtUtc,
    bool IsActive);

using System.ComponentModel.DataAnnotations;
using System.IO.Compression;
using Bookia.Api.Extensions;
using Bookia.Application.Abstractions.Storage;
using Bookia.Application.Common.Models;
using Bookia.Application.Configuration;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bookia.Api.Controllers;

[ApiController]
[Authorize(Policy = SecurityExtensions.AdminPolicyName)]
[Route("api/v1/admin")]
[Produces("application/json")]
[Tags("Admin catalog")]
public sealed class AdminCatalogController : AdminAuditControllerBase
{
    private readonly BookiaDbContext _dbContext;
    private readonly IBookImageStorage _bookImageStorage;
    private readonly IPrivateBookStorage _privateBookStorage;
    private readonly StorageOptions _storageOptions;

    public AdminCatalogController(
        BookiaDbContext dbContext,
        IBookImageStorage bookImageStorage,
        IPrivateBookStorage privateBookStorage,
        IOptions<StorageOptions> storageOptions) : base(dbContext)
    {
        _dbContext = dbContext;
        _bookImageStorage = bookImageStorage;
        _privateBookStorage = privateBookStorage;
        _storageOptions = storageOptions.Value;
    }

    [HttpPost("categories")]
    [ProducesResponseType(typeof(ApiResponse<AdminEntityResponse>), StatusCodes.Status201Created)]
    public async Task<ActionResult<ApiResponse<AdminEntityResponse>>> CreateCategory(
        AdminCategoryRequest request,
        CancellationToken cancellationToken)
    {
        ValidateTranslations(request.Translations);
        var category = new Category
        {
            ParentCategoryId = request.ParentCategoryId,
            Slug = request.Slug.Trim().ToLowerInvariant(),
            IsActive = request.IsActive,
            DisplayOrder = request.DisplayOrder
        };
        if (category.ParentCategoryId.HasValue &&
            !await _dbContext.Categories.AnyAsync(item => item.Id == category.ParentCategoryId, cancellationToken))
        {
            throw new NotFoundException("Parent category", category.ParentCategoryId.Value);
        }

        _dbContext.Categories.Add(category);
        _dbContext.CategoryTranslations.AddRange(request.Translations.Select(item =>
            new CategoryTranslation
            {
                CategoryId = category.Id,
                LanguageCode = item.LanguageCode.Trim().ToLowerInvariant(),
                Name = item.Name.Trim(),
                Description = item.Description?.Trim()
            }));
        Guid actorId = GetActorUserId();
        AddAudit(actorId, "Category.Created", nameof(Category), category.Id.ToString(), null, new
        {
            category.Slug,
            request.IsActive,
            Translations = request.Translations.Select(item => new { item.LanguageCode, item.Name })
        });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(
            nameof(GetCategory),
            new { id = category.Id },
            ApiResponse<AdminEntityResponse>.Ok(new AdminEntityResponse(category.Id), "Category created.", HttpContext.TraceIdentifier));
    }

    [HttpGet("categories/{id:guid}", Name = nameof(GetCategory))]
    [ProducesResponseType(typeof(ApiResponse<AdminCategoryResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<AdminCategoryResponse>>> GetCategory(
        Guid id,
        CancellationToken cancellationToken)
    {
        var entity = await _dbContext.Categories.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Category", id);
        var translations = await _dbContext.CategoryTranslations.AsNoTracking()
            .Where(translation => translation.CategoryId == id)
            .Select(translation => new AdminCategoryTranslationResponse(
                translation.LanguageCode,
                translation.Name,
                translation.Description))
            .ToListAsync(cancellationToken);
        var category = new AdminCategoryResponse(
            entity.Id,
            entity.ParentCategoryId,
            entity.Slug,
            entity.IsActive,
            entity.DisplayOrder,
            translations);
        return Ok(ApiResponse<AdminCategoryResponse>.Ok(category, traceId: HttpContext.TraceIdentifier));
    }

    [HttpGet("categories")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminCategoryListItem>>>> GetCategories(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        ValidatePage(page, pageSize);
        int total = await _dbContext.Categories.CountAsync(cancellationToken);
        var categories = await _dbContext.Categories.AsNoTracking()
            .OrderBy(item => item.DisplayOrder)
            .ThenBy(item => item.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(item => new AdminCategoryListItem(item.Id, item.ParentCategoryId, item.Slug, item.IsActive, item.DisplayOrder))
            .ToListAsync(cancellationToken);
        return Ok(ApiResponse<PagedResult<AdminCategoryListItem>>.Ok(
            PagedResult<AdminCategoryListItem>.Create(categories, page, pageSize, total),
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPut("categories/{id:guid}")]
    public async Task<ActionResult<ApiResponse<AdminEntityResponse>>> UpdateCategory(
        Guid id,
        AdminCategoryRequest request,
        CancellationToken cancellationToken)
    {
        ValidateTranslations(request.Translations);
        var category = await _dbContext.Categories.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Category", id);
        var before = new { category.Slug, category.ParentCategoryId, category.IsActive, category.DisplayOrder };
        category.ParentCategoryId = request.ParentCategoryId;
        category.Slug = request.Slug.Trim().ToLowerInvariant();
        category.IsActive = request.IsActive;
        category.DisplayOrder = request.DisplayOrder;
        var translations = await _dbContext.CategoryTranslations
            .Where(item => item.CategoryId == id)
            .ToListAsync(cancellationToken);
        _dbContext.CategoryTranslations.RemoveRange(translations);
        _dbContext.CategoryTranslations.AddRange(request.Translations.Select(item => new CategoryTranslation
        {
            CategoryId = id,
            LanguageCode = item.LanguageCode.Trim().ToLowerInvariant(),
            Name = item.Name.Trim(),
            Description = item.Description?.Trim()
        }));
        AddAudit(GetActorUserId(), "Category.Updated", nameof(Category), id.ToString(), before, new
        {
            category.Slug,
            category.ParentCategoryId,
            category.IsActive,
            Translations = request.Translations.Select(item => new { item.LanguageCode, item.Name })
        });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse<AdminEntityResponse>.Ok(new AdminEntityResponse(id), "Category updated.", HttpContext.TraceIdentifier));
    }

    [HttpDelete("categories/{id:guid}")]
    public async Task<ActionResult<ApiResponse<object?>>> DeleteCategory(Guid id, CancellationToken cancellationToken)
    {
        var category = await _dbContext.Categories.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Category", id);
        category.IsActive = false;
        AddAudit(GetActorUserId(), "Category.Deactivated", nameof(Category), id.ToString(),
            new { IsActive = true }, new { category.IsActive });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse.Ok("Category deactivated.", HttpContext.TraceIdentifier));
    }

    [HttpPost("authors")]
    public async Task<ActionResult<ApiResponse<AdminEntityResponse>>> CreateAuthor(
        AdminAuthorRequest request,
        CancellationToken cancellationToken)
    {
        var author = new Author
        {
            Slug = request.Slug.Trim().ToLowerInvariant(),
            Name = request.Name?.Trim(),
            Biography = request.Biography?.Trim()
        };
        _dbContext.Authors.Add(author);
        AddAudit(GetActorUserId(), "Author.Created", nameof(Author), author.Id.ToString(), null,
            new { author.Slug, author.Name });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<AdminEntityResponse>.Ok(new AdminEntityResponse(author.Id), "Author created.", HttpContext.TraceIdentifier));
    }

    [HttpPut("authors/{id:guid}")]
    public async Task<ActionResult<ApiResponse<AdminEntityResponse>>> UpdateAuthor(
        Guid id,
        AdminAuthorRequest request,
        CancellationToken cancellationToken)
    {
        var author = await _dbContext.Authors.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Author", id);
        var before = new { author.Slug, author.Name };
        author.Slug = request.Slug.Trim().ToLowerInvariant();
        author.Name = request.Name?.Trim();
        author.Biography = request.Biography?.Trim();
        AddAudit(GetActorUserId(), "Author.Updated", nameof(Author), id.ToString(), before, new { author.Slug, author.Name });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse<AdminEntityResponse>.Ok(new AdminEntityResponse(id), "Author updated.", HttpContext.TraceIdentifier));
    }

    [HttpDelete("authors/{id:guid}")]
    public async Task<ActionResult<ApiResponse<object?>>> DeleteAuthor(Guid id, CancellationToken cancellationToken)
    {
        var author = await _dbContext.Authors.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Author", id);
        if (await _dbContext.BookAuthors.AnyAsync(item => item.AuthorId == id, cancellationToken))
        {
            throw new ConflictException("Authors.InUse", "An author assigned to a book cannot be deleted.");
        }

        _dbContext.Authors.Remove(author);
        AddAudit(GetActorUserId(), "Author.Deleted", nameof(Author), id.ToString(), new { author.Slug, author.Name }, null);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse.Ok("Author deleted.", HttpContext.TraceIdentifier));
    }

        [HttpGet("authors")]
        public async Task<ActionResult<ApiResponse<PagedResult<AdminAuthorResponse>>>> GetAuthors(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            CancellationToken cancellationToken = default)
        {
            ValidatePage(page, pageSize);
            int total = await _dbContext.Authors.CountAsync(cancellationToken);
            var items = await _dbContext.Authors.AsNoTracking()
                .OrderBy(item => item.Name).ThenBy(item => item.Id)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(item => new AdminAuthorResponse(item.Id, item.Slug, item.Name, item.Biography))
                .ToListAsync(cancellationToken);
            return Ok(ApiResponse<PagedResult<AdminAuthorResponse>>.Ok(
                PagedResult<AdminAuthorResponse>.Create(items, page, pageSize, total),
                traceId: HttpContext.TraceIdentifier));
        }

    [HttpPost("publishers")]
    public async Task<ActionResult<ApiResponse<AdminEntityResponse>>> CreatePublisher(
        AdminPublisherRequest request,
        CancellationToken cancellationToken)
    {
        var publisher = new Publisher
        {
            Name = request.Name.Trim(),
            Website = request.Website?.Trim(),
            CountryId = request.CountryId
        };
        _dbContext.Publishers.Add(publisher);
        AddAudit(GetActorUserId(), "Publisher.Created", nameof(Publisher), publisher.Id.ToString(), null,
            new { publisher.Name, publisher.CountryId });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<AdminEntityResponse>.Ok(new AdminEntityResponse(publisher.Id), "Publisher created.", HttpContext.TraceIdentifier));
    }

    [HttpPut("publishers/{id:guid}")]
    public async Task<ActionResult<ApiResponse<AdminEntityResponse>>> UpdatePublisher(
        Guid id,
        AdminPublisherRequest request,
        CancellationToken cancellationToken)
    {
        var publisher = await _dbContext.Publishers.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Publisher", id);
        var before = new { publisher.Name, publisher.Website, publisher.CountryId };
        publisher.Name = request.Name.Trim();
        publisher.Website = request.Website?.Trim();
        publisher.CountryId = request.CountryId;
        AddAudit(GetActorUserId(), "Publisher.Updated", nameof(Publisher), id.ToString(), before,
            new { publisher.Name, publisher.Website, publisher.CountryId });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse<AdminEntityResponse>.Ok(new AdminEntityResponse(id), "Publisher updated.", HttpContext.TraceIdentifier));
    }

    [HttpDelete("publishers/{id:guid}")]
    public async Task<ActionResult<ApiResponse<object?>>> DeletePublisher(Guid id, CancellationToken cancellationToken)
    {
        var publisher = await _dbContext.Publishers.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Publisher", id);
        if (await _dbContext.Books.AnyAsync(item => item.PublisherId == id, cancellationToken))
        {
            throw new ConflictException("Publishers.InUse", "A publisher assigned to a book cannot be deleted.");
        }

        _dbContext.Publishers.Remove(publisher);
        AddAudit(GetActorUserId(), "Publisher.Deleted", nameof(Publisher), id.ToString(), new { publisher.Name }, null);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse.Ok("Publisher deleted.", HttpContext.TraceIdentifier));
    }

        [HttpGet("publishers")]
        public async Task<ActionResult<ApiResponse<PagedResult<AdminPublisherResponse>>>> GetPublishers(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            CancellationToken cancellationToken = default)
        {
            ValidatePage(page, pageSize);
            int total = await _dbContext.Publishers.CountAsync(cancellationToken);
            var items = await _dbContext.Publishers.AsNoTracking()
                .OrderBy(item => item.Name).ThenBy(item => item.Id)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(item => new AdminPublisherResponse(item.Id, item.Name, item.Website, item.CountryId))
                .ToListAsync(cancellationToken);
            return Ok(ApiResponse<PagedResult<AdminPublisherResponse>>.Ok(
                PagedResult<AdminPublisherResponse>.Create(items, page, pageSize, total),
                traceId: HttpContext.TraceIdentifier));
        }

        [HttpPost("banners")]
        public async Task<ActionResult<ApiResponse<AdminEntityResponse>>> CreateBanner(
            AdminBannerRequest request,
            CancellationToken cancellationToken)
        {
            ValidateBanner(request);
            if (!Enum.TryParse<BannerTargetType>(request.TargetType, true, out var targetType) ||
                !Enum.IsDefined(targetType))
            {
                throw new DomainValidationException("targetType", "The banner target type is invalid.", "Banners.TargetInvalid");
            }

            var banner = new Banner
            {
                Title = request.Title.Trim(),
                ImageStorageKey = request.ImageStorageKey.Trim(),
                TargetType = targetType,
                TargetId = request.TargetId,
                TargetUrl = request.TargetUrl?.Trim(),
                DisplayOrder = request.DisplayOrder,
                StartsAtUtc = request.StartsAtUtc,
                EndsAtUtc = request.EndsAtUtc,
                IsActive = request.IsActive
            };
            _dbContext.Banners.Add(banner);
            _dbContext.BannerTranslations.AddRange(request.Translations.Select(item => new BannerTranslation
            {
                BannerId = banner.Id,
                LanguageCode = item.LanguageCode.Trim().ToLowerInvariant(),
                Title = item.Title.Trim()
            }));
            AddAudit(GetActorUserId(), "Banner.Created", nameof(Banner), banner.Id.ToString(), null,
                new { banner.Title, banner.TargetType, banner.TargetId, banner.IsActive });
            await _dbContext.SaveChangesAsync(cancellationToken);
            return StatusCode(StatusCodes.Status201Created,
                ApiResponse<AdminEntityResponse>.Ok(new AdminEntityResponse(banner.Id), "Banner created.", HttpContext.TraceIdentifier));
        }

        [HttpGet("banners")]
        public async Task<ActionResult<ApiResponse<PagedResult<Banner>>>> GetBanners(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            CancellationToken cancellationToken = default)
        {
            ValidatePage(page, pageSize);
            int total = await _dbContext.Banners.CountAsync(cancellationToken);
            var items = await _dbContext.Banners.AsNoTracking()
                .OrderBy(item => item.DisplayOrder).ThenBy(item => item.Id)
                .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
            return Ok(ApiResponse<PagedResult<Banner>>.Ok(
                PagedResult<Banner>.Create(items, page, pageSize, total),
                traceId: HttpContext.TraceIdentifier));
        }

        [HttpPut("banners/{id:guid}")]
        public async Task<ActionResult<ApiResponse<object?>>> UpdateBanner(
            Guid id,
            AdminBannerRequest request,
            CancellationToken cancellationToken)
        {
            ValidateBanner(request);
            if (!Enum.TryParse<BannerTargetType>(request.TargetType, true, out var targetType) || !Enum.IsDefined(targetType))
            {
                throw new DomainValidationException("targetType", "The banner target type is invalid.", "Banners.TargetInvalid");
            }

            var banner = await _dbContext.Banners.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
                ?? throw new NotFoundException("Banner", id);
            var before = new { banner.Title, banner.ImageStorageKey, TargetType = banner.TargetType.ToString(), banner.TargetId, banner.IsActive };
            banner.Title = request.Title.Trim();
            banner.ImageStorageKey = request.ImageStorageKey.Trim();
            banner.TargetType = targetType;
            banner.TargetId = request.TargetId;
            banner.TargetUrl = request.TargetUrl?.Trim();
            banner.DisplayOrder = request.DisplayOrder;
            banner.StartsAtUtc = request.StartsAtUtc;
            banner.EndsAtUtc = request.EndsAtUtc;
            banner.IsActive = request.IsActive;
            var translations = await _dbContext.BannerTranslations.Where(item => item.BannerId == id).ToListAsync(cancellationToken);
            _dbContext.BannerTranslations.RemoveRange(translations);
            _dbContext.BannerTranslations.AddRange(request.Translations.Select(item => new BannerTranslation
            {
                BannerId = id,
                LanguageCode = item.LanguageCode.Trim().ToLowerInvariant(),
                Title = item.Title.Trim()
            }));
            AddAudit(GetActorUserId(), "Banner.Updated", nameof(Banner), id.ToString(), before,
                new { banner.Title, banner.ImageStorageKey, TargetType = targetType.ToString(), banner.TargetId, banner.IsActive });
            await _dbContext.SaveChangesAsync(cancellationToken);
            return Ok(ApiResponse.Ok("Banner updated.", HttpContext.TraceIdentifier));
        }

        [HttpDelete("banners/{id:guid}")]
        public async Task<ActionResult<ApiResponse<object?>>> DeleteBanner(Guid id, CancellationToken cancellationToken)
        {
            var banner = await _dbContext.Banners.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
                ?? throw new NotFoundException("Banner", id);
            banner.IsActive = false;
            AddAudit(GetActorUserId(), "Banner.Deactivated", nameof(Banner), id.ToString(),
                new { IsActive = true }, new { banner.IsActive });
            await _dbContext.SaveChangesAsync(cancellationToken);
            return Ok(ApiResponse.Ok("Banner deactivated.", HttpContext.TraceIdentifier));
        }

        [HttpGet("books")]
        public async Task<ActionResult<ApiResponse<PagedResult<AdminBookListItem>>>> GetBooks(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            CancellationToken cancellationToken = default)
        {
            ValidatePage(page, pageSize);
            int total = await _dbContext.Books.CountAsync(cancellationToken);
            var items = await _dbContext.Books.AsNoTracking()
                .OrderByDescending(item => item.CreatedAtUtc)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(item => new AdminBookListItem(
                    item.Id, item.Slug, item.Isbn13, item.CategoryId, item.PublisherId, item.ProductType.ToString(), item.IsActive, item.IsPublished))
                .ToListAsync(cancellationToken);
            return Ok(ApiResponse<PagedResult<AdminBookListItem>>.Ok(
                PagedResult<AdminBookListItem>.Create(items, page, pageSize, total),
                traceId: HttpContext.TraceIdentifier));
        }

        [HttpGet("books/{id:guid}")]
        public async Task<ActionResult<ApiResponse<AdminBookDetailsResponse>>> GetBook(
            Guid id,
            CancellationToken cancellationToken)
        {
            var book = await _dbContext.Books.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
                ?? throw new NotFoundException("Book", id);
            var translations = await _dbContext.BookTranslations.AsNoTracking()
                .Where(item => item.BookId == id)
                .OrderBy(item => item.LanguageCode)
                .Select(item => new AdminBookTranslationResponse(
                    item.LanguageCode, item.Title, item.Description, item.SeoTitle, item.SeoDescription))
                .ToListAsync(cancellationToken);
            var authorIds = await _dbContext.BookAuthors.AsNoTracking()
                .Where(item => item.BookId == id)
                .OrderBy(item => item.SortOrder)
                .Select(item => item.AuthorId)
                .ToListAsync(cancellationToken);
            return Ok(ApiResponse<AdminBookDetailsResponse>.Ok(
                new AdminBookDetailsResponse(
                    book.Id,
                    book.Slug,
                    book.Isbn13,
                    book.PublisherId,
                    book.CategoryId,
                    book.ProductType.ToString(),
                    book.LanguageCode,
                    book.PublicationDate,
                    book.PageCount,
                    book.IsActive,
                    book.IsPublished,
                    translations,
                    authorIds),
                traceId: HttpContext.TraceIdentifier));
        }

    [HttpPost("books")]
    [ProducesResponseType(typeof(ApiResponse<AdminEntityResponse>), StatusCodes.Status201Created)]
    public async Task<ActionResult<ApiResponse<AdminEntityResponse>>> CreateBook(
        AdminBookRequest request,
        CancellationToken cancellationToken)
    {
        ValidateBookRequest(request);
        if (!Enum.TryParse<ProductType>(request.ProductType, true, out var productType) ||
            !Enum.IsDefined(productType))
        {
            throw new DomainValidationException("productType", "The product type is invalid.", "Catalog.ProductTypeInvalid");
        }

        await ValidateBookReferencesAsync(request, cancellationToken);
        var book = new Book
        {
            Slug = request.Slug.Trim().ToLowerInvariant(),
            Isbn13 = request.Isbn13?.Trim(),
            PublisherId = request.PublisherId,
            CategoryId = request.CategoryId,
            ProductType = productType,
            PublicationDate = request.PublicationDate,
            LanguageCode = request.LanguageCode.Trim().ToLowerInvariant(),
            PageCount = request.PageCount,
            IsActive = request.IsActive,
            IsPublished = request.IsPublished
        };
        _dbContext.Books.Add(book);
        _dbContext.BookTranslations.AddRange(request.Translations.Select(item => ToBookTranslation(book.Id, item)));
        _dbContext.BookAuthors.AddRange(request.AuthorIds.Distinct().Select(authorId => new BookAuthor
        {
            BookId = book.Id,
            AuthorId = authorId
        }));
        AddAudit(GetActorUserId(), "Book.Created", nameof(Book), book.Id.ToString(), null,
            new { book.Slug, book.Isbn13, request.ProductType, request.Translations });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<AdminEntityResponse>.Ok(new AdminEntityResponse(book.Id), "Book created.", HttpContext.TraceIdentifier));
    }

    [HttpPut("books/{id:guid}")]
    public async Task<ActionResult<ApiResponse<AdminEntityResponse>>> UpdateBook(
        Guid id,
        AdminBookRequest request,
        CancellationToken cancellationToken)
    {
        ValidateBookRequest(request);
        if (!Enum.TryParse<ProductType>(request.ProductType, true, out var productType) ||
            !Enum.IsDefined(productType))
        {
            throw new DomainValidationException("productType", "The product type is invalid.", "Catalog.ProductTypeInvalid");
        }

        await ValidateBookReferencesAsync(request, cancellationToken);
        var book = await _dbContext.Books.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Book", id);
        var before = new { book.Slug, book.Isbn13, book.ProductType, book.IsActive, book.IsPublished };
        book.Slug = request.Slug.Trim().ToLowerInvariant();
        book.Isbn13 = request.Isbn13?.Trim();
        book.PublisherId = request.PublisherId;
        book.CategoryId = request.CategoryId;
        book.ProductType = productType;
        book.PublicationDate = request.PublicationDate;
        book.LanguageCode = request.LanguageCode.Trim().ToLowerInvariant();
        book.PageCount = request.PageCount;
        book.IsActive = request.IsActive;
        book.IsPublished = request.IsPublished;
        var oldTranslations = await _dbContext.BookTranslations.Where(item => item.BookId == id).ToListAsync(cancellationToken);
        _dbContext.BookTranslations.RemoveRange(oldTranslations);
        _dbContext.BookTranslations.AddRange(request.Translations.Select(item => ToBookTranslation(id, item)));
        var oldAuthors = await _dbContext.BookAuthors.Where(item => item.BookId == id).ToListAsync(cancellationToken);
        _dbContext.BookAuthors.RemoveRange(oldAuthors);
        _dbContext.BookAuthors.AddRange(request.AuthorIds.Distinct().Select(authorId => new BookAuthor
        {
            BookId = id,
            AuthorId = authorId
        }));
        AddAudit(GetActorUserId(), "Book.Updated", nameof(Book), id.ToString(), before,
            new { book.Slug, book.Isbn13, ProductType = productType.ToString(), book.IsActive, book.IsPublished });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse<AdminEntityResponse>.Ok(new AdminEntityResponse(id), "Book updated.", HttpContext.TraceIdentifier));
    }

    [HttpDelete("books/{id:guid}")]
    public async Task<ActionResult<ApiResponse<object?>>> DeleteBook(Guid id, CancellationToken cancellationToken)
    {
        var book = await _dbContext.Books.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Book", id);
        book.IsActive = false;
        book.IsPublished = false;
        AddAudit(GetActorUserId(), "Book.Unpublished", nameof(Book), id.ToString(),
            new { IsActive = true, IsPublished = true }, new { book.IsActive, book.IsPublished });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse.Ok("Book unpublished.", HttpContext.TraceIdentifier));
    }

    [HttpPost("books/{bookId:guid}/variants")]
    public async Task<ActionResult<ApiResponse<AdminEntityResponse>>> CreateVariant(
        Guid bookId,
        AdminBookVariantRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<BookFormat>(request.Format, true, out var format) || !Enum.IsDefined(format) ||
            !Enum.TryParse<ProductType>(request.ProductType, true, out var productType) || !Enum.IsDefined(productType) ||
            string.IsNullOrWhiteSpace(request.Sku))
        {
            throw new DomainValidationException("variant", "A SKU, valid format, and valid product type are required.", "Catalog.VariantInvalid");
        }

        if (!await _dbContext.Books.AnyAsync(item => item.Id == bookId, cancellationToken))
        {
            throw new NotFoundException("Book", bookId);
        }

        var variant = new BookVariant
        {
            BookId = bookId,
            Sku = request.Sku.Trim(),
            Format = format,
            ProductType = productType,
            IsActive = request.IsActive
        };
        _dbContext.BookVariants.Add(variant);
        AddAudit(GetActorUserId(), "BookVariant.Created", nameof(BookVariant), variant.Id.ToString(), null,
            new { variant.BookId, variant.Sku, Format = format.ToString(), ProductType = productType.ToString() });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<AdminEntityResponse>.Ok(new AdminEntityResponse(variant.Id), "Book variant created.", HttpContext.TraceIdentifier));
    }

    [HttpGet("books/{bookId:guid}/variants")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminBookVariantResponse>>>> GetVariants(
        Guid bookId,
        CancellationToken cancellationToken)
    {
        if (!await _dbContext.Books.AnyAsync(item => item.Id == bookId, cancellationToken))
        {
            throw new NotFoundException("Book", bookId);
        }

        var variants = await _dbContext.BookVariants.AsNoTracking()
            .Where(item => item.BookId == bookId)
            .OrderBy(item => item.Sku)
            .Select(item => new AdminBookVariantResponse(
                item.Id, item.BookId, item.Sku, item.Format.ToString(), item.ProductType.ToString(), item.IsActive))
            .ToListAsync(cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<AdminBookVariantResponse>>.Ok(
            variants,
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPost("books/{bookId:guid}/images")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(524_353_536)]
    [ProducesResponseType(typeof(ApiResponse<AdminBookImageResponse>), StatusCodes.Status201Created)]
    public async Task<ActionResult<ApiResponse<AdminBookImageResponse>>> UploadBookImage(
        Guid bookId,
        IFormFile file,
        [FromForm] string? altText,
        [FromForm] int displayOrder,
        [FromForm] bool isCover,
        CancellationToken cancellationToken)
    {
        if (file is null ||
            file.Length is <= 0 ||
            file.Length > _storageOptions.MaxUploadSizeBytes ||
            altText?.Length > 300)
        {
            throw new DomainValidationException("file", "The image is empty or exceeds the configured upload limit.", "Catalog.ImageInvalid");
        }

        string contentType = file.ContentType.ToLowerInvariant();
        string extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!IsSupportedImage(contentType, extension))
        {
            throw new DomainValidationException("file", "Only JPEG, PNG, and WebP images are supported.", "Catalog.ImageTypeInvalid");
        }

        var book = await _dbContext.Books.SingleOrDefaultAsync(item => item.Id == bookId, cancellationToken)
            ?? throw new NotFoundException("Book", bookId);
        await using var memory = new MemoryStream();
        await file.CopyToAsync(memory, cancellationToken);
        memory.Position = 0;
        if (!HasValidImageSignature(memory, contentType))
        {
            throw new DomainValidationException("file", "The image content does not match its declared type.", "Catalog.ImageContentInvalid");
        }

        memory.Position = 0;
        string storageKey = await _bookImageStorage.SaveAsync(memory, contentType, cancellationToken);
        var image = new BookImage
        {
            BookId = bookId,
            StorageKey = storageKey,
            AltText = altText?.Trim(),
            DisplayOrder = displayOrder,
            IsCover = isCover
        };
        if (isCover)
        {
            var previousCovers = await _dbContext.BookImages
                .Where(item => item.BookId == bookId && item.IsCover)
                .ToListAsync(cancellationToken);
            foreach (var previousCover in previousCovers)
            {
                previousCover.IsCover = false;
            }
        }

        _dbContext.BookImages.Add(image);
        AddAudit(GetActorUserId(), "BookImage.Uploaded", nameof(BookImage), image.Id.ToString(), null,
            new { image.BookId, image.StorageKey, image.DisplayOrder, image.IsCover });
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await _bookImageStorage.DeleteAsync(storageKey, cancellationToken);
            throw;
        }

        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<AdminBookImageResponse>.Ok(
                new AdminBookImageResponse(image.Id, image.BookId, image.StorageKey, image.AltText, image.DisplayOrder, image.IsCover),
                "Book image uploaded.",
                HttpContext.TraceIdentifier));
    }

    [HttpPost("books/{bookId:guid}/variants/{variantId:guid}/digital-assets")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(524_353_536)]
    [ProducesResponseType(typeof(ApiResponse<AdminDigitalAssetResponse>), StatusCodes.Status201Created)]
    public async Task<ActionResult<ApiResponse<AdminDigitalAssetResponse>>> UploadDigitalAsset(
        Guid bookId,
        Guid variantId,
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (file is null ||
            file.Length is <= 0 ||
            file.Length > _storageOptions.MaxUploadSizeBytes)
        {
            throw new DomainValidationException("file", "The digital asset is empty or exceeds the configured upload limit.", "Catalog.DigitalAssetInvalid");
        }

        string extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not (".pdf" or ".epub"))
        {
            throw new DomainValidationException("file", "Only PDF and EPUB digital books are supported.", "Catalog.DigitalAssetTypeInvalid");
        }

        var variant = await _dbContext.BookVariants.SingleOrDefaultAsync(
            item => item.Id == variantId && item.BookId == bookId,
            cancellationToken) ?? throw new NotFoundException("Book variant", variantId);
        if (variant.ProductType is not (ProductType.Digital or ProductType.PhysicalAndDigital))
        {
            throw new ConflictException("Catalog.VariantNotDigital", "Digital assets can only be uploaded to a digital variant.");
        }

        await using var memory = new MemoryStream();
        await file.CopyToAsync(memory, cancellationToken);
        memory.Position = 0;
        if (!HasValidDigitalAsset(memory, extension))
        {
            throw new DomainValidationException("file", "The digital asset content is invalid for its file format.", "Catalog.DigitalAssetContentInvalid");
        }

        memory.Position = 0;
        var storedAsset = await _privateBookStorage.StoreAsync(
            variant.Id,
            extension,
            memory,
            _storageOptions.MaxUploadSizeBytes,
            cancellationToken);
        var existingAssets = await _dbContext.BookDigitalAssets
            .Where(item => item.BookVariantId == variantId)
            .ToListAsync(cancellationToken);
        int nextVersion = existingAssets.Count == 0 ? 1 : checked(existingAssets.Max(item => item.Version) + 1);
        foreach (var existingAsset in existingAssets.Where(item => item.IsActive))
        {
            existingAsset.IsActive = false;
        }

        var asset = new BookDigitalAsset
        {
            BookVariantId = variantId,
            PrivateStorageKey = storedAsset.StorageKey,
            FileFormat = extension[1..].ToUpperInvariant(),
            FileSizeBytes = storedAsset.SizeBytes,
            Checksum = storedAsset.Checksum,
            Version = nextVersion,
            UploadedAtUtc = DateTimeOffset.UtcNow,
            IsActive = true
        };
        _dbContext.BookDigitalAssets.Add(asset);
        AddAudit(GetActorUserId(), "BookDigitalAsset.Uploaded", nameof(BookDigitalAsset), asset.Id.ToString(), null,
            new { asset.BookVariantId, asset.FileFormat, asset.FileSizeBytes, asset.Checksum, asset.Version });
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await _privateBookStorage.DeleteAsync(storedAsset.StorageKey, cancellationToken);
            throw;
        }

        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<AdminDigitalAssetResponse>.Ok(
                new AdminDigitalAssetResponse(asset.Id, asset.BookVariantId, asset.FileFormat, asset.FileSizeBytes, asset.Checksum, asset.Version, asset.IsActive),
                "Digital asset uploaded.",
                HttpContext.TraceIdentifier));
    }

    [HttpGet("books/{bookId:guid}/variants/{variantId:guid}/digital-assets")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminDigitalAssetResponse>>>> GetDigitalAssets(
        Guid bookId,
        Guid variantId,
        CancellationToken cancellationToken)
    {
        if (!await _dbContext.BookVariants.AnyAsync(item => item.Id == variantId && item.BookId == bookId, cancellationToken))
        {
            throw new NotFoundException("Book variant", variantId);
        }

        var assets = await _dbContext.BookDigitalAssets.AsNoTracking()
            .Where(item => item.BookVariantId == variantId)
            .OrderByDescending(item => item.Version)
            .Select(item => new AdminDigitalAssetResponse(
                item.Id, item.BookVariantId, item.FileFormat, item.FileSizeBytes, item.Checksum, item.Version, item.IsActive))
            .ToListAsync(cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<AdminDigitalAssetResponse>>.Ok(
            assets,
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPut("digital-assets/{assetId:guid}/status")]
    public async Task<ActionResult<ApiResponse<object?>>> UpdateDigitalAssetStatus(
        Guid assetId,
        AdminDigitalAssetStatusRequest request,
        CancellationToken cancellationToken)
    {
        var asset = await _dbContext.BookDigitalAssets.SingleOrDefaultAsync(
            item => item.Id == assetId,
            cancellationToken) ?? throw new NotFoundException("Digital asset", assetId);
        bool before = asset.IsActive;
        asset.IsActive = request.IsActive;
        AddAudit(GetActorUserId(), "BookDigitalAsset.StatusChanged", nameof(BookDigitalAsset), assetId.ToString(),
            new { IsActive = before }, new { asset.IsActive });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse.Ok("Digital asset status updated.", HttpContext.TraceIdentifier));
    }

    [HttpGet("books/{bookId:guid}/variants/{variantId:guid}/prices")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminBookPriceResponse>>>> GetVariantPrices(
        Guid bookId,
        Guid variantId,
        CancellationToken cancellationToken)
    {
        if (!await _dbContext.BookVariants.AnyAsync(item => item.Id == variantId && item.BookId == bookId, cancellationToken))
        {
            throw new NotFoundException("Book variant", variantId);
        }

        var prices = await _dbContext.BookVariantPrices.AsNoTracking()
            .Where(item => item.BookVariantId == variantId)
            .OrderBy(item => item.CurrencyCode)
            .Select(item => new AdminBookPriceResponse(variantId, item.CurrencyCode, item.Amount))
            .ToListAsync(cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<AdminBookPriceResponse>>.Ok(
            prices,
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPut("books/{bookId:guid}/variants/{variantId:guid}")]
    public async Task<ActionResult<ApiResponse<object?>>> UpdateVariant(
        Guid bookId,
        Guid variantId,
        AdminBookVariantRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<BookFormat>(request.Format, true, out var format) || !Enum.IsDefined(format) ||
            !Enum.TryParse<ProductType>(request.ProductType, true, out var productType) || !Enum.IsDefined(productType) ||
            string.IsNullOrWhiteSpace(request.Sku))
        {
            throw new DomainValidationException("variant", "A SKU, valid format, and valid product type are required.", "Catalog.VariantInvalid");
        }

        var variant = await _dbContext.BookVariants.SingleOrDefaultAsync(
            item => item.Id == variantId && item.BookId == bookId,
            cancellationToken) ?? throw new NotFoundException("Book variant", variantId);
        var before = new { variant.Sku, Format = variant.Format.ToString(), ProductType = variant.ProductType.ToString(), variant.IsActive };
        variant.Sku = request.Sku.Trim();
        variant.Format = format;
        variant.ProductType = productType;
        variant.IsActive = request.IsActive;
        AddAudit(GetActorUserId(), "BookVariant.Updated", nameof(BookVariant), variantId.ToString(), before,
            new { variant.Sku, Format = format.ToString(), ProductType = productType.ToString(), variant.IsActive });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse.Ok("Book variant updated.", HttpContext.TraceIdentifier));
    }

    [HttpDelete("books/{bookId:guid}/variants/{variantId:guid}")]
    public async Task<ActionResult<ApiResponse<object?>>> DeleteVariant(
        Guid bookId,
        Guid variantId,
        CancellationToken cancellationToken)
    {
        var variant = await _dbContext.BookVariants.SingleOrDefaultAsync(
            item => item.Id == variantId && item.BookId == bookId,
            cancellationToken) ?? throw new NotFoundException("Book variant", variantId);
        variant.IsActive = false;
        AddAudit(GetActorUserId(), "BookVariant.Deactivated", nameof(BookVariant), variantId.ToString(),
            new { IsActive = true }, new { variant.IsActive });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse.Ok("Book variant deactivated.", HttpContext.TraceIdentifier));
    }

    [HttpPut("books/{bookId:guid}/variants/{variantId:guid}/prices/{currencyCode}")]
    public async Task<ActionResult<ApiResponse<AdminBookPriceResponse>>> SetVariantPrice(
        Guid bookId,
        Guid variantId,
        string currencyCode,
        AdminBookPriceRequest request,
        CancellationToken cancellationToken)
    {
        currencyCode = currencyCode.Trim().ToUpperInvariant();
        if (request.Amount < 0m || request.Amount > 9999999999999999m || currencyCode.Length != 3)
        {
            throw new DomainValidationException("amount", "A non-negative amount and three-letter currency code are required.", "Catalog.PriceInvalid");
        }

        if (!await _dbContext.BookVariants.AnyAsync(item => item.Id == variantId && item.BookId == bookId, cancellationToken))
        {
            throw new NotFoundException("Book variant", variantId);
        }

        if (!await _dbContext.Currencies.AnyAsync(item => item.Code == currencyCode && item.IsEnabled, cancellationToken))
        {
            throw new DomainValidationException("currencyCode", "The currency is unknown or disabled.", "Pricing.CurrencyInvalid");
        }

        var price = await _dbContext.BookVariantPrices.SingleOrDefaultAsync(
            item => item.BookVariantId == variantId && item.CurrencyCode == currencyCode,
            cancellationToken);
        decimal? before = price?.Amount;
        if (price is null)
        {
            price = new BookVariantPrice
            {
                BookVariantId = variantId,
                CurrencyCode = currencyCode,
                Amount = request.Amount
            };
            _dbContext.BookVariantPrices.Add(price);
        }
        else
        {
            price.Amount = request.Amount;
        }

        AddAudit(GetActorUserId(), "BookVariantPrice.Set", nameof(BookVariantPrice),
            $"{variantId}:{currencyCode}", new { Amount = before }, new { price.Amount, price.CurrencyCode });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse<AdminBookPriceResponse>.Ok(
            new AdminBookPriceResponse(variantId, currencyCode, price.Amount),
            "Book variant price saved.",
            HttpContext.TraceIdentifier));
    }

    [HttpDelete("books/{bookId:guid}/variants/{variantId:guid}/prices/{currencyCode}")]
    public async Task<ActionResult<ApiResponse<object?>>> DeleteVariantPrice(
        Guid bookId,
        Guid variantId,
        string currencyCode,
        CancellationToken cancellationToken)
    {
        currencyCode = currencyCode.Trim().ToUpperInvariant();
        if (!await _dbContext.BookVariants.AnyAsync(item => item.Id == variantId && item.BookId == bookId, cancellationToken))
        {
            throw new NotFoundException("Book variant", variantId);
        }

        var price = await _dbContext.BookVariantPrices.SingleOrDefaultAsync(
            item => item.BookVariantId == variantId && item.CurrencyCode == currencyCode,
            cancellationToken) ?? throw new NotFoundException("Book variant price", $"{variantId}:{currencyCode}");
        _dbContext.BookVariantPrices.Remove(price);
        AddAudit(GetActorUserId(), "BookVariantPrice.Deleted", nameof(BookVariantPrice),
            $"{variantId}:{price.CurrencyCode}", new { price.Amount, price.CurrencyCode }, null);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse.Ok("Book variant price deleted.", HttpContext.TraceIdentifier));
    }

    private static void ValidateBanner(AdminBannerRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title) ||
            string.IsNullOrWhiteSpace(request.ImageStorageKey) ||
            request.Title.Length > 200 ||
            request.ImageStorageKey.Length > 500 ||
            request.TargetUrl?.Length > 1000 ||
            (request.EndsAtUtc.HasValue && request.StartsAtUtc.HasValue && request.StartsAtUtc >= request.EndsAtUtc) ||
            request.Translations is null ||
            request.Translations.Count > 20 ||
            request.Translations.Any(item =>
                string.IsNullOrWhiteSpace(item.LanguageCode) ||
                string.IsNullOrWhiteSpace(item.Title) ||
                item.LanguageCode.Length > 10 ||
                item.Title.Length > 200) ||
            request.Translations.Select(item => item.LanguageCode.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != request.Translations.Count)
        {
            throw new DomainValidationException("banner", "The banner and translation details are invalid.", "Banners.RequestInvalid");
        }
    }

    private static bool IsSupportedImage(string contentType, string extension) =>
        (contentType, extension) is ("image/jpeg", ".jpg" or ".jpeg") or
            ("image/png", ".png") or
            ("image/webp", ".webp");

    private static bool HasValidImageSignature(Stream content, string contentType)
    {
        Span<byte> header = stackalloc byte[12];
        int bytesRead = content.Read(header);
        content.Position = 0;
        return contentType switch
        {
            "image/png" => bytesRead >= 8 && header[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            "image/jpeg" => bytesRead >= 3 && header[0] == 0xff && header[1] == 0xd8 && header[2] == 0xff,
            "image/webp" => bytesRead >= 12 &&
                            header[..4].SequenceEqual("RIFF"u8) &&
                            header[8..12].SequenceEqual("WEBP"u8),
            _ => false
        };
    }

    private static bool HasValidDigitalAsset(Stream content, string extension)
    {
        if (extension == ".pdf")
        {
            Span<byte> header = stackalloc byte[5];
            bool validPdf = content.Read(header) == header.Length &&
                            header.SequenceEqual("%PDF-"u8);
            content.Position = 0;
            return validPdf;
        }

        try
        {
            using var archive = new ZipArchive(content, ZipArchiveMode.Read, leaveOpen: true);
            var mimeEntry = archive.GetEntry("mimetype");
            if (mimeEntry is null)
            {
                return false;
            }

            using var reader = new StreamReader(mimeEntry.Open());
            return reader.ReadToEnd() == "application/epub+zip";
        }
        catch (InvalidDataException)
        {
            return false;
        }
        finally
        {
            content.Position = 0;
        }
    }

    private static void ValidatePage(int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            throw new DomainValidationException("page", "Page must be positive and page size must be between 1 and 100.", "Validation.InvalidPagination");
        }
    }

    private async Task ValidateBookReferencesAsync(AdminBookRequest request, CancellationToken cancellationToken)
    {
        if (request.CategoryId.HasValue &&
            !await _dbContext.Categories.AnyAsync(item => item.Id == request.CategoryId, cancellationToken))
        {
            throw new NotFoundException("Category", request.CategoryId.Value);
        }

        if (request.PublisherId.HasValue &&
            !await _dbContext.Publishers.AnyAsync(item => item.Id == request.PublisherId, cancellationToken))
        {
            throw new NotFoundException("Publisher", request.PublisherId.Value);
        }

        var distinctAuthorIds = request.AuthorIds.Distinct().ToArray();
        if (distinctAuthorIds.Length != request.AuthorIds.Count ||
            await _dbContext.Authors.CountAsync(item => distinctAuthorIds.Contains(item.Id), cancellationToken) != distinctAuthorIds.Length)
        {
            throw new DomainValidationException("authorIds", "Author identifiers must be unique and refer to existing authors.", "Catalog.AuthorsInvalid");
        }
    }

    private static void ValidateBookRequest(AdminBookRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Slug) ||
            string.IsNullOrWhiteSpace(request.LanguageCode) ||
            request.Slug.Length > 220 ||
            request.LanguageCode.Length > 10 ||
            request.Isbn13?.Length > 13 ||
            request.PageCount < 1 ||
            request.Translations is null ||
            request.Translations.Count == 0 ||
            request.Translations.Count > 20 ||
            request.Translations.Any(item =>
                string.IsNullOrWhiteSpace(item.LanguageCode) ||
                string.IsNullOrWhiteSpace(item.Title) ||
                item.LanguageCode.Length > 10 ||
                item.Title.Length > 300 ||
                item.Description?.Length > 6000) ||
            request.Translations.Select(item => item.LanguageCode.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != request.Translations.Count ||
            request.AuthorIds is null ||
            request.AuthorIds.Count > 100)
        {
            throw new DomainValidationException("book", "The book details and unique translations are invalid.", "Catalog.BookInvalid");
        }
    }

    private static void ValidateTranslations(IReadOnlyList<AdminCategoryTranslationInput> translations)
    {
        if (translations is null ||
            translations.Count == 0 ||
            translations.Count > 20 ||
            translations.Any(item => string.IsNullOrWhiteSpace(item.LanguageCode) ||
                string.IsNullOrWhiteSpace(item.Name) ||
                item.LanguageCode.Length > 10 ||
                item.Name.Length > 200 ||
                item.Description?.Length > 2000) ||
            translations.Select(item => item.LanguageCode.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != translations.Count)
        {
            throw new DomainValidationException("translations", "Unique valid translations are required.", "Catalog.TranslationsInvalid");
        }
    }

    private static BookTranslation ToBookTranslation(Guid bookId, AdminBookTranslationInput item) =>
        new()
        {
            BookId = bookId,
            LanguageCode = item.LanguageCode.Trim().ToLowerInvariant(),
            Title = item.Title.Trim(),
            Description = item.Description?.Trim(),
            SeoTitle = item.SeoTitle?.Trim(),
            SeoDescription = item.SeoDescription?.Trim()
        };
}

public sealed record AdminEntityResponse(Guid Id);

public sealed record AdminCategoryRequest(
    Guid? ParentCategoryId,
    [Required, MaxLength(220)] string Slug,
    bool IsActive,
    int DisplayOrder,
    [Required, MinLength(1), MaxLength(20)] IReadOnlyList<AdminCategoryTranslationInput> Translations);

public sealed record AdminCategoryTranslationInput(
    [Required, MaxLength(10)] string LanguageCode,
    [Required, MaxLength(200)] string Name,
    [MaxLength(2000)] string? Description);

public sealed record AdminCategoryTranslationResponse(string LanguageCode, string Name, string? Description);

public sealed record AdminCategoryListItem(Guid Id, Guid? ParentCategoryId, string Slug, bool IsActive, int DisplayOrder);

public sealed record AdminCategoryResponse(
    Guid Id,
    Guid? ParentCategoryId,
    string Slug,
    bool IsActive,
    int DisplayOrder,
    IReadOnlyList<AdminCategoryTranslationResponse> Translations);

public sealed record AdminAuthorRequest(
    [Required, MaxLength(220)] string Slug,
    [MaxLength(200)] string? Name,
    [MaxLength(6000)] string? Biography);

public sealed record AdminAuthorResponse(Guid Id, string Slug, string? Name, string? Biography);

public sealed record AdminPublisherRequest(
    [Required, MaxLength(200)] string Name,
    [MaxLength(500)] string? Website,
    Guid? CountryId);

public sealed record AdminPublisherResponse(Guid Id, string Name, string? Website, Guid? CountryId);

public sealed record AdminBannerRequest(
    [Required, MaxLength(200)] string Title,
    [Required, MaxLength(500)] string ImageStorageKey,
    [Required, MaxLength(40)] string TargetType,
    Guid? TargetId,
    [MaxLength(1000)] string? TargetUrl,
    int DisplayOrder,
    DateTimeOffset? StartsAtUtc,
    DateTimeOffset? EndsAtUtc,
    bool IsActive,
    [MaxLength(20)] IReadOnlyList<AdminBannerTranslationInput> Translations);

public sealed record AdminBannerTranslationInput(
    [Required, MaxLength(10)] string LanguageCode,
    [Required, MaxLength(200)] string Title);

public sealed record AdminBookListItem(
    Guid Id,
    string Slug,
    string? Isbn13,
    Guid? CategoryId,
    Guid? PublisherId,
    string ProductType,
    bool IsActive,
    bool IsPublished);

public sealed record AdminBookDetailsResponse(
    Guid Id,
    string Slug,
    string? Isbn13,
    Guid? PublisherId,
    Guid? CategoryId,
    string ProductType,
    string LanguageCode,
    DateOnly? PublicationDate,
    int? PageCount,
    bool IsActive,
    bool IsPublished,
    IReadOnlyList<AdminBookTranslationResponse> Translations,
    IReadOnlyList<Guid> AuthorIds);

public sealed record AdminBookTranslationResponse(
    string LanguageCode,
    string Title,
    string? Description,
    string? SeoTitle,
    string? SeoDescription);

public sealed record AdminBookVariantResponse(
    Guid Id,
    Guid BookId,
    string Sku,
    string Format,
    string ProductType,
    bool IsActive);

public sealed record AdminBookRequest(
    [Required, MaxLength(220)] string Slug,
    [MaxLength(13)] string? Isbn13,
    Guid? PublisherId,
    Guid? CategoryId,
    [Required, MaxLength(40)] string ProductType,
    DateOnly? PublicationDate,
    [Required, MaxLength(10)] string LanguageCode,
    int? PageCount,
    bool IsActive,
    bool IsPublished,
    [Required, MinLength(1), MaxLength(20)] IReadOnlyList<AdminBookTranslationInput> Translations,
    [MaxLength(100)] IReadOnlyList<Guid> AuthorIds);

public sealed record AdminBookTranslationInput(
    [Required, MaxLength(10)] string LanguageCode,
    [Required, MaxLength(300)] string Title,
    [MaxLength(6000)] string? Description,
    [MaxLength(300)] string? SeoTitle,
    [MaxLength(1000)] string? SeoDescription);

public sealed record AdminBookVariantRequest(
    [Required, MaxLength(80)] string Sku,
    [Required, MaxLength(40)] string Format,
    [Required, MaxLength(40)] string ProductType,
    bool IsActive);

public sealed record AdminBookPriceRequest([Range(0, 9999999999999999d)] decimal Amount);

public sealed record AdminBookPriceResponse(Guid BookVariantId, string CurrencyCode, decimal Amount);

public sealed record AdminBookImageResponse(
    Guid Id,
    Guid BookId,
    string StorageKey,
    string? AltText,
    int DisplayOrder,
    bool IsCover);

public sealed record AdminDigitalAssetResponse(
    Guid Id,
    Guid BookVariantId,
    string FileFormat,
    long FileSizeBytes,
    string Checksum,
    int Version,
    bool IsActive);

public sealed record AdminDigitalAssetStatusRequest(bool IsActive);

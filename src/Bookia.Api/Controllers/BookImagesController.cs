using Bookia.Application.Abstractions.Storage;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/v1/books/{bookId:guid}/images")]
[Produces("image/jpeg", "image/png", "image/webp")]
[Tags("Book images")]
public sealed class BookImagesController(BookiaDbContext dbContext, IBookImageStorage imageStorage) : ControllerBase
{
    [HttpGet("{imageId:guid}")]
    public async Task<IActionResult> GetImage(
        Guid bookId,
        Guid imageId,
        CancellationToken cancellationToken)
    {
        var image = await (
            from bookImage in dbContext.BookImages.AsNoTracking()
            join book in dbContext.Books.AsNoTracking() on bookImage.BookId equals book.Id
            where bookImage.Id == imageId &&
                  bookImage.BookId == bookId &&
                  book.IsActive &&
                  book.IsPublished
            select bookImage.StorageKey)
            .SingleOrDefaultAsync(cancellationToken);
        if (image is null)
        {
            throw new NotFoundException("Book image", imageId);
        }

        string contentType = Path.GetExtension(image).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => throw new InvalidOperationException("The stored book image has an unsupported file extension.")
        };
        Stream content = await imageStorage.OpenReadAsync(image, cancellationToken);
        return File(content, contentType);
    }
}

using Bookia.Application.Features.Support;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Infrastructure.Features.Support;

public sealed class SupportService(BookiaDbContext dbContext) : ISupportService
{
    public async Task<IReadOnlyList<FaqResponse>> GetFaqsAsync(
        string languageCode,
        CancellationToken cancellationToken)
    {
        var requested = languageCode.Trim().ToLowerInvariant();
        var faqs = await dbContext.Faqs.AsNoTracking()
            .Where(item => item.IsActive && (item.LanguageCode == requested || item.LanguageCode == "en"))
            .OrderBy(item => item.DisplayOrder)
            .ThenBy(item => item.Id)
            .Select(item => new { item.Id, item.LanguageCode, item.Question, item.Answer, item.DisplayOrder })
            .ToListAsync(cancellationToken);
        var localized = faqs.Where(item => item.LanguageCode == requested).ToArray();
        return (localized.Length > 0 ? localized : faqs.Where(item => item.LanguageCode == "en"))
            .Select(item => new FaqResponse(item.Id, item.Question, item.Answer, item.DisplayOrder))
            .ToArray();
    }

    public async Task<ContactMessageResponse> CreateContactMessageAsync(
        Guid? userId,
        CreateContactMessageRequest request,
        CancellationToken cancellationToken)
    {
        var message = new ContactMessage
        {
            UserId = userId,
            Name = request.Name.Trim(),
            Email = request.Email.Trim(),
            Subject = request.Subject.Trim(),
            Message = request.Message.Trim(),
            Status = ContactMessageStatus.New
        };
        dbContext.ContactMessages.Add(message);
        await dbContext.SaveChangesAsync(cancellationToken);
        return new ContactMessageResponse(message.Id, message.Status.ToString(), message.CreatedAtUtc);
    }
}

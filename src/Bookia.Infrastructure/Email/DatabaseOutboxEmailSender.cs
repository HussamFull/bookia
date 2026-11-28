using Bookia.Application.Abstractions.Email;
using Bookia.Application.Abstractions.Time;
using Bookia.Domain.Entities;
using Bookia.Infrastructure.Persistence;

namespace Bookia.Infrastructure.Email;

public sealed class DatabaseOutboxEmailSender(
    BookiaDbContext dbContext,
    IDateTimeProvider dateTimeProvider) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        dbContext.EmailOutboxMessages.Add(new EmailOutboxMessage
        {
            Recipient = message.To,
            Subject = message.Subject,
            TextBody = message.TextBody,
            NextAttemptAtUtc = dateTimeProvider.UtcNow
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}

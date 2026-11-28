using Bookia.Application.Abstractions.Email;
using Bookia.Application.Abstractions.Time;
using Bookia.Domain.Entities;
using Bookia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Bookia.Infrastructure.BackgroundJobs;

public sealed class OutboxEmailDispatcherJob(
    BookiaDbContext dbContext,
    IEmailTransport emailTransport,
    IDateTimeProvider dateTimeProvider,
    ILogger<OutboxEmailDispatcherJob> logger)
{
    private const int BatchSize = 25;

    public async Task<int> ExecuteAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = dateTimeProvider.UtcNow;
        var messages = await ClaimBatchAsync(now, cancellationToken);
        foreach (var message in messages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await emailTransport.SendAsync(
                    new EmailMessage(message.Recipient, message.Subject, message.TextBody),
                    cancellationToken);
                message.SentAtUtc = dateTimeProvider.UtcNow;
                message.LeaseExpiresAtUtc = null;
                message.LeaseId = null;
                message.LastError = null;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                int delayMinutes = Math.Min(720, 1 << Math.Min(message.AttemptCount, 10));
                message.NextAttemptAtUtc = dateTimeProvider.UtcNow.AddMinutes(delayMinutes);
                message.LeaseExpiresAtUtc = null;
                message.LeaseId = null;
                message.LastError = exception.GetType().Name;
                logger.LogError(
                    exception,
                    "Outbox email delivery failed for message {MessageId}; retry scheduled in {DelayMinutes} minutes.",
                    message.Id,
                    delayMinutes);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return messages.Count;
    }

    private async Task<List<EmailOutboxMessage>> ClaimBatchAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var strategy = dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                System.Data.IsolationLevel.Serializable,
                cancellationToken);
            var messages = await dbContext.EmailOutboxMessages
                .Where(item => item.SentAtUtc == null &&
                    item.NextAttemptAtUtc <= now &&
                    (item.LeaseExpiresAtUtc == null || item.LeaseExpiresAtUtc <= now))
                .OrderBy(item => item.NextAttemptAtUtc)
                .ThenBy(item => item.CreatedAtUtc)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);

            DateTimeOffset leaseExpiry = now.AddMinutes(5);
            foreach (var message in messages)
            {
                message.LeaseId = Guid.NewGuid();
                message.LeaseExpiresAtUtc = leaseExpiry;
                message.AttemptCount++;
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return messages;
        });
    }
}

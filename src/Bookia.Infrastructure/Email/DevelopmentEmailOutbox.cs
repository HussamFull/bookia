using System.Collections.Concurrent;
using Bookia.Application.Abstractions.Email;

namespace Bookia.Infrastructure.Email;

public sealed class DevelopmentEmailOutbox : IEmailSender, IEmailTransport, IDevelopmentEmailOutbox
{
    private readonly ConcurrentQueue<EmailMessage> _messages = new();

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _messages.Enqueue(message);
        return Task.CompletedTask;
    }

    public IReadOnlyList<EmailMessage> GetMessages() => _messages.ToArray();
}

namespace Bookia.Application.Abstractions.Email;

/// <summary>Delivers an email through the configured external transport.</summary>
public interface IEmailTransport
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

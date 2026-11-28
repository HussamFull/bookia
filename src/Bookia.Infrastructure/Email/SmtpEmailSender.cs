using Bookia.Application.Abstractions.Email;
using Bookia.Application.Configuration;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Bookia.Infrastructure.Email;

public sealed class SmtpEmailSender(IOptions<SmtpOptions> options) : IEmailSender, IEmailTransport
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var smtpOptions = options.Value;
        if (string.IsNullOrWhiteSpace(smtpOptions.SmtpUsername) !=
            string.IsNullOrWhiteSpace(smtpOptions.SmtpPassword))
        {
            throw new InvalidOperationException("Both SMTP username and password must be configured together.");
        }

        var email = new MimeMessage();
        email.From.Add(new MailboxAddress(smtpOptions.FromName, smtpOptions.FromEmail));
        email.To.Add(MailboxAddress.Parse(message.To));
        email.Subject = message.Subject;
        email.Body = new TextPart("plain") { Text = message.TextBody };

        using var client = new SmtpClient();
        var socketOptions = smtpOptions.UseSsl
            ? smtpOptions.SmtpPort == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls
            : SecureSocketOptions.None;

        await client.ConnectAsync(smtpOptions.SmtpHost, smtpOptions.SmtpPort, socketOptions, cancellationToken);

        if (!string.IsNullOrWhiteSpace(smtpOptions.SmtpUsername))
        {
            await client.AuthenticateAsync(
                smtpOptions.SmtpUsername,
                smtpOptions.SmtpPassword!,
                cancellationToken);
        }

        await client.SendAsync(new MailKit.SendRequest(email), cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }
}

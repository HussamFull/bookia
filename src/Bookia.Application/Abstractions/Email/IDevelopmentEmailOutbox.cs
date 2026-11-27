namespace Bookia.Application.Abstractions.Email;

public interface IDevelopmentEmailOutbox
{
    IReadOnlyList<EmailMessage> GetMessages();
}

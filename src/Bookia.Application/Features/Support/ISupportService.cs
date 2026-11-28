namespace Bookia.Application.Features.Support;

/// <summary>Owns FAQ retrieval and contact message submission.</summary>
public interface ISupportService
{
    Task<IReadOnlyList<FaqResponse>> GetFaqsAsync(string languageCode, CancellationToken cancellationToken);
    Task<ContactMessageResponse> CreateContactMessageAsync(
        Guid? userId,
        CreateContactMessageRequest request,
        CancellationToken cancellationToken);
}

using Bookia.Application.Common.Models;

namespace Bookia.Application.Features.Returns;

/// <summary>Owns customer return requests and their order-item quantities.</summary>
public interface IReturnService
{
    Task<ReturnResponse> CreateAsync(
        Guid userId,
        Guid orderId,
        CreateReturnRequest request,
        CancellationToken cancellationToken);

    Task<PagedResult<ReturnResponse>> GetAsync(
        Guid userId,
        ReturnQuery query,
        CancellationToken cancellationToken);
}

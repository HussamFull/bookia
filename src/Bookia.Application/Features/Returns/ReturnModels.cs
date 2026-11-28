using System.ComponentModel.DataAnnotations;
namespace Bookia.Application.Features.Returns;

/// <summary>Order line and quantity requested for return.</summary>
public sealed record CreateReturnItemRequest
{
    [Required]
    public Guid OrderItemId { get; init; }

    [Range(1, int.MaxValue)]
    public int Quantity { get; init; }
}

/// <summary>Payload for requesting a return of delivered order items.</summary>
public sealed record CreateReturnRequest
{
    [Required, StringLength(2000, MinimumLength = 5)]
    public required string Reason { get; init; }

    [Required, MinLength(1), MaxLength(50)]
    public required IReadOnlyList<CreateReturnItemRequest> Items { get; init; }
}

/// <summary>One item in a return request.</summary>
public sealed record ReturnItemResponse(Guid OrderItemId, int Quantity);

/// <summary>Customer return request.</summary>
public sealed record ReturnResponse(
    Guid Id,
    Guid OrderId,
    string Status,
    string Reason,
    IReadOnlyList<ReturnItemResponse> Items,
    DateTimeOffset CreatedAtUtc);

/// <summary>Pagination values for the current customer's returns.</summary>
public sealed record ReturnQuery
{
    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 20;
}

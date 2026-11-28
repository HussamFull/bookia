namespace Bookia.Application.Features.Shopping;

public sealed record WishlistItemResponse(
    Guid BookVariantId,
    Guid BookId,
    string Title,
    string Sku,
    string Format,
    decimal? Price,
    string CurrencyCode,
    int? AvailableQuantity,
    bool InStock);

public sealed record WishlistResponse(
    string CurrencyCode,
    IReadOnlyList<WishlistItemResponse> Items);

public sealed record AddWishlistItemRequest(Guid BookVariantId);

public sealed record AddCartItemRequest(Guid BookVariantId, int Quantity);

public sealed record UpdateCartItemRequest(int Quantity);

public sealed record ApplyCouponRequest(string Code);

public sealed record CartLineResponse(
    Guid ItemId,
    Guid BookVariantId,
    string Title,
    string Sku,
    string Format,
    int Quantity,
    decimal? UnitPrice,
    decimal? LineTotal,
    bool InStock,
    int? AvailableQuantity,
    bool PriceChanged);

public sealed record CartResponse(
    Guid CartId,
    string CurrencyCode,
    IReadOnlyList<CartLineResponse> Items,
    decimal? Subtotal,
    decimal? DiscountAmount,
    decimal? GrandTotal,
    string? CouponCode,
    IReadOnlyList<string> Warnings);

public interface IWishlistService
{
    Task<WishlistResponse> GetAsync(
        Guid userId,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken);

    Task AddAsync(Guid userId, Guid bookVariantId, CancellationToken cancellationToken);

    Task RemoveAsync(Guid userId, Guid bookVariantId, CancellationToken cancellationToken);
}

public interface ICartService
{
    Task<CartResponse> GetAsync(
        Guid userId,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken);

    Task<CartResponse> AddItemAsync(
        Guid userId,
        AddCartItemRequest request,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken);

    Task<CartResponse> UpdateItemAsync(
        Guid userId,
        Guid itemId,
        int quantity,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken);

    Task<CartResponse> RemoveItemAsync(
        Guid userId,
        Guid itemId,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken);

    Task<CartResponse> ClearAsync(
        Guid userId,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken);

    Task<CartResponse> ApplyCouponAsync(
        Guid userId,
        string code,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken);

    Task<CartResponse> RemoveCouponAsync(
        Guid userId,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken);

    Task<CartResponse> MoveFromWishlistAsync(
        Guid userId,
        Guid bookVariantId,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken);
}

using System.ComponentModel.DataAnnotations;
using Bookia.Application.Common.Models;

namespace Bookia.Application.Features.Checkout;

/// <summary>Address, shipping method, and optional note used to calculate or place an order.</summary>
public sealed record CheckoutRequest
{
    /// <summary>Identifier of an address saved by the authenticated customer.</summary>
    public Guid? AddressId { get; init; }

    /// <summary>Country for tax and shipping when no saved address is selected.</summary>
    public Guid? CountryId { get; init; }

    /// <summary>Optional region within the selected country.</summary>
    public Guid? RegionId { get; init; }

    /// <summary>Recipient name for a new shipping address.</summary>
    [MaxLength(200)]
    public string? RecipientName { get; init; }

    /// <summary>Recipient phone for a new shipping address.</summary>
    [MaxLength(32)]
    public string? Phone { get; init; }

    /// <summary>City for a new shipping address.</summary>
    [MaxLength(120)]
    public string? City { get; init; }

    /// <summary>Postal code for a new shipping address.</summary>
    [MaxLength(32)]
    public string? PostalCode { get; init; }

    /// <summary>First address line for a new shipping address.</summary>
    [MaxLength(300)]
    public string? AddressLine1 { get; init; }

    /// <summary>Second address line for a new shipping address.</summary>
    [MaxLength(300)]
    public string? AddressLine2 { get; init; }

    /// <summary>Optional delivery instructions for the carrier.</summary>
    [MaxLength(1000)]
    public string? DeliveryInstructions { get; init; }

    /// <summary>Selected shipping method; required when the cart contains physical books.</summary>
    public Guid? ShippingMethodId { get; init; }

    /// <summary>Optional note retained in the order snapshot.</summary>
    [MaxLength(2000)]
    public string? CustomerNote { get; init; }
}

/// <summary>Server-calculated checkout totals and any configuration warnings.</summary>
public sealed record CheckoutPreviewResponse(
    Guid CartId,
    string CurrencyCode,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal ShippingFee,
    decimal TaxAmount,
    decimal GrandTotal,
    string? CouponCode,
    string? ShippingMethod,
    IReadOnlyList<string> Warnings);

/// <summary>Order created by checkout and whether it was created by this request.</summary>
public sealed record PlaceOrderResponse(OrderDetailsResponse Order, bool WasCreated);

/// <summary>Address fields frozen with an order.</summary>
public sealed record OrderAddressResponse(
    string RecipientName,
    string? Phone,
    Guid CountryId,
    string CountryCode,
    string CountryName,
    Guid? RegionId,
    string? RegionName,
    string? City,
    string? PostalCode,
    string? AddressLine1,
    string? AddressLine2,
    string? DeliveryInstructions,
    string? Email);

/// <summary>Purchased book fields preserved independently of the live catalog.</summary>
public sealed record OrderItemResponse(
    Guid Id,
    Guid? BookVariantId,
    string ProductTitle,
    string Sku,
    string Format,
    string ProductType,
    int Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    decimal TaxAmount,
    decimal LineTotal);

/// <summary>Payment status and amount currently associated with an order.</summary>
public sealed record OrderPaymentResponse(
    Guid Id,
    string Provider,
    string MethodType,
    string Status,
    decimal Amount,
    string CurrencyCode);

/// <summary>One transition in an order's status history.</summary>
public sealed record OrderStatusHistoryResponse(
    string? OldStatus,
    string NewStatus,
    string? ChangedBy,
    string? Reason,
    DateTimeOffset ChangedAtUtc);

/// <summary>Shipment tracking information for an order.</summary>
public sealed record OrderShipmentResponse(
    Guid Id,
    string? Carrier,
    string? TrackingNumber,
    string? TrackingUrl,
    string Status,
    string ShippingMethod,
    DateTimeOffset? ShippedAtUtc,
    DateTimeOffset? DeliveredAtUtc);

/// <summary>Paginated order history entry for the authenticated customer.</summary>
public sealed record OrderSummaryResponse(
    Guid Id,
    string OrderNumber,
    string Status,
    string CurrencyCode,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal ShippingFee,
    decimal TaxAmount,
    decimal GrandTotal,
    DateTimeOffset CreatedAtUtc);

/// <summary>Full historical order, including immutable snapshots and current payment/shipment data.</summary>
public sealed record OrderDetailsResponse(
    Guid Id,
    string OrderNumber,
    string Status,
    string CurrencyCode,
    decimal? ExchangeRateSnapshot,
    string? ExchangeRatesSnapshotJson,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal ShippingFee,
    decimal TaxAmount,
    decimal GrandTotal,
    string? CouponCode,
    string? ShippingMethod,
    string? ShippingSnapshotJson,
    string? TaxSnapshotJson,
    OrderAddressResponse BillingAddress,
    OrderAddressResponse ShippingAddress,
    string? CustomerNote,
    IReadOnlyList<OrderItemResponse> Items,
    IReadOnlyList<OrderPaymentResponse> Payments,
    IReadOnlyList<OrderStatusHistoryResponse> StatusHistory,
    IReadOnlyList<OrderShipmentResponse> Shipments,
    DateTimeOffset CreatedAtUtc);

/// <summary>Pagination and optional order-status filter for order history.</summary>
public sealed record OrderQuery
{
    /// <summary>One-based page number.</summary>
    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    /// <summary>Number of results to return, from 1 through 100.</summary>
    [Range(1, 100)]
    public int PageSize { get; init; } = 20;

    /// <summary>Optional status name, such as Pending or Shipped.</summary>
    [MaxLength(40)]
    public string? Status { get; init; }
}

/// <summary>Order service interface for checkout preview and idempotent order placement.</summary>
public interface ICheckoutService
{
    Task<CheckoutPreviewResponse> PreviewAsync(
        Guid userId,
        CheckoutRequest request,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken);

    Task<PlaceOrderResponse> PlaceOrderAsync(
        Guid userId,
        CheckoutRequest request,
        string idempotencyKey,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken);
}

/// <summary>Order history and customer cancellation service interface.</summary>
public interface IOrderService
{
    Task<PagedResult<OrderSummaryResponse>> GetOrdersAsync(
        Guid userId,
        OrderQuery query,
        CancellationToken cancellationToken);

    Task<OrderDetailsResponse> GetOrderAsync(
        Guid userId,
        Guid orderId,
        CancellationToken cancellationToken);

    Task<OrderDetailsResponse> CancelAsync(
        Guid userId,
        Guid orderId,
        CancellationToken cancellationToken);
}

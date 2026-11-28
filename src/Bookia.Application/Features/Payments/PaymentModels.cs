using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Bookia.Domain.Enums;

namespace Bookia.Application.Features.Payments;

/// <summary>Starts payment for an order using a supported payment method.</summary>
public sealed record InitiatePaymentRequest
{
    [Required]
    public required Guid OrderId { get; init; }

    [EnumDataType(typeof(PaymentMethodType))]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public required PaymentMethodType MethodType { get; init; }
}

/// <summary>Payment status and the safe instructions needed to continue checkout.</summary>
public sealed record PaymentResponse(
    Guid Id,
    Guid OrderId,
    string Provider,
    string MethodType,
    decimal Amount,
    string CurrencyCode,
    string Status,
    string? ProviderReferenceId,
    string? CheckoutUrl,
    string? Instructions,
    DateTimeOffset CreatedAtUtc);

/// <summary>Indicates whether the payment initiation created a new payment or replayed an existing one.</summary>
public sealed record PaymentInitiationResult(PaymentResponse Payment, bool WasCreated);

/// <summary>Payment status and its associated provider transaction history.</summary>
public sealed record PaymentDetailsResponse(
    Guid Id,
    Guid OrderId,
    string Provider,
    string MethodType,
    decimal Amount,
    string CurrencyCode,
    string Status,
    string? ProviderReferenceId,
    IReadOnlyList<PaymentTransactionResponse> Transactions);

/// <summary>A provider event recorded for a payment.</summary>
public sealed record PaymentTransactionResponse(
    Guid Id,
    string Type,
    decimal Amount,
    string CurrencyCode,
    string Status,
    string? ProviderEventId,
    DateTimeOffset OccurredAtUtc);

/// <summary>Verified provider event payload used by the signed webhook endpoint.</summary>
public sealed record PaymentWebhookEvent(
    string EventId,
    string PaymentReferenceId,
    string Status,
    decimal Amount,
    string CurrencyCode,
    DateTimeOffset OccurredAtUtc);

/// <summary>Result of processing a verified, idempotent provider event.</summary>
public sealed record PaymentWebhookResponse(bool Processed, bool Duplicate);

/// <summary>Requests an administrator-issued full or partial refund.</summary>
public sealed record CreateRefundRequest
{
    public required decimal Amount { get; init; }

    [StringLength(1000)]
    public string? Reason { get; init; }
}

/// <summary>Refund amount and provider processing status.</summary>
public sealed record RefundResponse(
    Guid Id,
    Guid PaymentId,
    Guid OrderId,
    decimal Amount,
    string CurrencyCode,
    string Status,
    string? ProviderRefundReference,
    DateTimeOffset CreatedAtUtc);

/// <summary>Indicates whether a refund was newly recorded or returned from an idempotent replay.</summary>
public sealed record RefundInitiationResult(RefundResponse Refund, bool WasCreated);

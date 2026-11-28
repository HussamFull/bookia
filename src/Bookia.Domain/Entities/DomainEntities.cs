using Bookia.Domain.Common;
using Bookia.Domain.Enums;
using Microsoft.AspNetCore.Identity;

namespace Bookia.Domain.Entities;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = string.Empty;
    public string? ProfileImageKey { get; set; }
    public string PreferredLanguage { get; set; } = "en";
    public string PreferredCurrencyCode { get; set; } = "EUR";
    public Guid? CountryId { get; set; }
    public string? City { get; set; }
    public string? AddressLine { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }
    public DateTimeOffset? LastLoginAtUtc { get; set; }
}

public sealed class RefreshToken : AuditableEntity
{
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public Guid TokenFamilyId { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
    public Guid? ReplacedByTokenId { get; set; }
    public string? DeviceMetadata { get; set; }
    public string? UserAgent { get; set; }
}

public sealed class PasswordResetOtp : AuditableEntity
{
    public Guid? UserId { get; set; }
    public string Email { get; set; } = string.Empty;
    public string OtpHash { get; set; } = string.Empty;
    public OtpPurpose Purpose { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public int AttemptCount { get; set; }
    public DateTimeOffset? ConsumedAtUtc { get; set; }
    public string? ResetSessionTokenHash { get; set; }
    public DateTimeOffset? ResetSessionExpiresAtUtc { get; set; }
    public DateTimeOffset? ResetSessionConsumedAtUtc { get; set; }
}

public sealed class UserAddress : AuditableEntity
{
    public Guid UserId { get; set; }
    public string RecipientName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public Guid CountryId { get; set; }
    public Guid? RegionId { get; set; }
    public string City { get; set; } = string.Empty;
    public string? PostalCode { get; set; }
    public string AddressLine1 { get; set; } = string.Empty;
    public string? AddressLine2 { get; set; }
    public string? DeliveryInstructions { get; set; }
    public bool IsDefault { get; set; }
}

public sealed class Country : AuditableEntity
{
    public string IsoAlpha2Code { get; set; } = string.Empty;
    public string IsoAlpha3Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? LocalizedNamesJson { get; set; }
    public string? PhonePrefix { get; set; }
    public string DefaultCurrencyCode { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
}

public sealed class Region : AuditableEntity
{
    public Guid CountryId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? LocalizedNamesJson { get; set; }
    public bool IsEnabled { get; set; } = true;
}

public sealed class Currency
{
    public string Code { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Symbol { get; set; } = string.Empty;
    public int DecimalDigits { get; set; } = 2;
    public bool IsEnabled { get; set; } = true;
}

public sealed class ExchangeRate : AuditableEntity
{
    public string BaseCurrencyCode { get; set; } = string.Empty;
    public string QuoteCurrencyCode { get; set; } = string.Empty;
    public decimal Rate { get; set; }
    public string Provider { get; set; } = string.Empty;
    public DateTimeOffset EffectiveAtUtc { get; set; }
    public DateTimeOffset FetchedAtUtc { get; set; }
    public bool IsActive { get; set; }
}

public sealed class TaxRule : AuditableEntity
{
    public Guid CountryId { get; set; }
    public Guid? RegionId { get; set; }
    public ProductType? ProductType { get; set; }
    public TaxCalculationType CalculationType { get; set; }
    public decimal Value { get; set; }
    public bool IsInclusive { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ShippingZone : AuditableEntity
{
    public string Name { get; set; } = string.Empty;
    public string CountryCodesJson { get; set; } = "[]";
    public string? RegionCodesJson { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ShippingMethod : AuditableEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int? EstimatedDeliveryMinDays { get; set; }
    public int? EstimatedDeliveryMaxDays { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ShippingRate : AuditableEntity
{
    public Guid ShippingZoneId { get; set; }
    public Guid ShippingMethodId { get; set; }
    public string CurrencyCode { get; set; } = string.Empty;
    public decimal BaseRate { get; set; }
    public decimal? PerKilogramRate { get; set; }
    public decimal? FreeShippingMinimumOrder { get; set; }
}

public sealed class Category : AuditableEntity
{
    public Guid? ParentCategoryId { get; set; }
    public string Slug { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public int DisplayOrder { get; set; }
}

public sealed class CategoryTranslation : AuditableEntity
{
    public Guid CategoryId { get; set; }
    public string LanguageCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
}

public sealed class Author : AuditableEntity
{
    public string Slug { get; set; } = string.Empty;
    public string? Name { get; set; }
    public string? Biography { get; set; }
}

public sealed class Publisher : AuditableEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Website { get; set; }
    public Guid? CountryId { get; set; }
}

public sealed class Book : AuditableEntity
{
    public string Slug { get; set; } = string.Empty;
    public string? Isbn13 { get; set; }
    public Guid? PublisherId { get; set; }
    public Guid? CategoryId { get; set; }
    public ProductType ProductType { get; set; }
    public DateOnly? PublicationDate { get; set; }
    public string LanguageCode { get; set; } = string.Empty;
    public int? PageCount { get; set; }
    public decimal? WeightGrams { get; set; }
    public decimal? LengthCentimeters { get; set; }
    public decimal? WidthCentimeters { get; set; }
    public decimal? HeightCentimeters { get; set; }
    public decimal AverageRating { get; set; }
    public int ReviewCount { get; set; }
    public long SalesCount { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsPublished { get; set; }
}

public sealed class BookTranslation : AuditableEntity
{
    public Guid BookId { get; set; }
    public string LanguageCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? SeoTitle { get; set; }
    public string? SeoDescription { get; set; }
}

public sealed class BookAuthor : AuditableEntity
{
    public Guid BookId { get; set; }
    public Guid AuthorId { get; set; }
    public int SortOrder { get; set; }
}

public sealed class BookVariant : AuditableEntity
{
    public Guid BookId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public BookFormat Format { get; set; }
    public ProductType ProductType { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class BookVariantPrice : AuditableEntity
{
    public Guid BookVariantId { get; set; }
    public string CurrencyCode { get; set; } = string.Empty;
    public decimal Amount { get; set; }
}

public sealed class BookImage : AuditableEntity
{
    public Guid BookId { get; set; }
    public string StorageKey { get; set; } = string.Empty;
    public string? AltText { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsCover { get; set; }
}

public sealed class BookDigitalAsset : AuditableEntity
{
    public Guid BookVariantId { get; set; }
    public string PrivateStorageKey { get; set; } = string.Empty;
    public string FileFormat { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
    public string Checksum { get; set; } = string.Empty;
    public int Version { get; set; } = 1;
    public DateTimeOffset UploadedAtUtc { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Banner : AuditableEntity
{
    public string Title { get; set; } = string.Empty;
    public string ImageStorageKey { get; set; } = string.Empty;
    public BannerTargetType TargetType { get; set; }
    public Guid? TargetId { get; set; }
    public string? TargetUrl { get; set; }
    public int DisplayOrder { get; set; }
    public DateTimeOffset? StartsAtUtc { get; set; }
    public DateTimeOffset? EndsAtUtc { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class BannerTranslation : AuditableEntity
{
    public Guid BannerId { get; set; }
    public string LanguageCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
}

public sealed class Warehouse : AuditableEntity
{
    public string Name { get; set; } = string.Empty;
    public Guid CountryId { get; set; }
    public Guid? RegionId { get; set; }
    public string Address { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public sealed class Inventory : AuditableEntity
{
    public Guid BookVariantId { get; set; }
    public Guid WarehouseId { get; set; }
    public int QuantityOnHand { get; set; }
    public int QuantityReserved { get; set; }
    public int ReorderThreshold { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class InventoryTransaction : AuditableEntity
{
    public Guid BookVariantId { get; set; }
    public Guid WarehouseId { get; set; }
    public InventoryTransactionType Type { get; set; }
    public int QuantityDelta { get; set; }
    public string? ReferenceType { get; set; }
    public Guid? ReferenceId { get; set; }
    public string? Note { get; set; }
    public string? ActorId { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
}

public sealed class Wishlist : AuditableEntity
{
    public Guid UserId { get; set; }
}

public sealed class WishlistItem : AuditableEntity
{
    public Guid WishlistId { get; set; }
    public Guid? BookId { get; set; }
    public Guid? BookVariantId { get; set; }
    public DateTimeOffset AddedAtUtc { get; set; }
}

public sealed class Cart : AuditableEntity
{
    public Guid UserId { get; set; }
    public string CurrencyCode { get; set; } = string.Empty;
    public Guid? CouponId { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class CartItem : AuditableEntity
{
    public Guid CartId { get; set; }
    public Guid BookVariantId { get; set; }
    public int Quantity { get; set; }
    public decimal? LastKnownUnitPrice { get; set; }
    public string? LastKnownCurrencyCode { get; set; }
}

public sealed class Coupon : AuditableEntity
{
    public string Code { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DiscountType DiscountType { get; set; }
    public decimal Value { get; set; }
    public string? CurrencyCode { get; set; }
    public DateTimeOffset StartsAtUtc { get; set; }
    public DateTimeOffset EndsAtUtc { get; set; }
    public decimal? MinimumSubtotal { get; set; }
    public decimal? MaximumDiscount { get; set; }
    public int? TotalUsageLimit { get; set; }
    public int? PerUserUsageLimit { get; set; }
    public int UsageCount { get; set; }
    public string? EligibilityJson { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class CouponRedemption : AuditableEntity
{
    public Guid CouponId { get; set; }
    public Guid UserId { get; set; }
    public Guid OrderId { get; set; }
    public decimal DiscountAmount { get; set; }
    public DateTimeOffset RedeemedAtUtc { get; set; }
}

public sealed class Order : AuditableEntity
{
    public string OrderNumber { get; set; } = string.Empty;
    public string? IdempotencyKey { get; set; }
    public Guid UserId { get; set; }
    public OrderStatus Status { get; set; }
    public string CurrencyCode { get; set; } = string.Empty;
    public decimal? ExchangeRateSnapshot { get; set; }
    public string? ExchangeRatesSnapshotJson { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public decimal ShippingTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal GrandTotal { get; set; }
    public string BillingAddressSnapshot { get; set; } = string.Empty;
    public string ShippingAddressSnapshot { get; set; } = string.Empty;
    public string? TaxSnapshotJson { get; set; }
    public string? ShippingMethodSnapshot { get; set; }
    public string? CouponCodeSnapshot { get; set; }
    public string? CustomerNote { get; set; }
}

public sealed class OrderItem : AuditableEntity
{
    public Guid OrderId { get; set; }
    public Guid? BookVariantId { get; set; }
    public string ProductTitleSnapshot { get; set; } = string.Empty;
    public string SkuSnapshot { get; set; } = string.Empty;
    public string FormatSnapshot { get; set; } = string.Empty;
    public string ProductTypeSnapshot { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal LineTotal { get; set; }
}

public sealed class OrderStatusHistory : AuditableEntity
{
    public Guid OrderId { get; set; }
    public OrderStatus? OldStatus { get; set; }
    public OrderStatus NewStatus { get; set; }
    public string? ChangedBy { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset ChangedAtUtc { get; set; }
}

public sealed class Shipment : AuditableEntity
{
    public Guid OrderId { get; set; }
    public string? Carrier { get; set; }
    public string? TrackingNumber { get; set; }
    public string? TrackingUrl { get; set; }
    public ShipmentStatus Status { get; set; }
    public DateTimeOffset? ShippedAtUtc { get; set; }
    public DateTimeOffset? DeliveredAtUtc { get; set; }
    public string ShippingMethodSnapshot { get; set; } = string.Empty;
}

public sealed class @Return : AuditableEntity
{
    public Guid OrderId { get; set; }
    public Guid UserId { get; set; }
    public ReturnStatus Status { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string? InspectionOutcome { get; set; }
    public Guid? RefundId { get; set; }
}

public sealed class ReturnItem : AuditableEntity
{
    public Guid ReturnId { get; set; }
    public Guid OrderItemId { get; set; }
    public int Quantity { get; set; }
}

public sealed class Payment : AuditableEntity
{
    public Guid OrderId { get; set; }
    public string Provider { get; set; } = string.Empty;
    public PaymentMethodType MethodType { get; set; }
    public string? ProviderReferenceId { get; set; }
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = string.Empty;
    public PaymentStatus Status { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
}

public sealed class PaymentTransaction : AuditableEntity
{
    public Guid PaymentId { get; set; }
    public string? ProviderEventId { get; set; }
    public PaymentTransactionType Type { get; set; }
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = string.Empty;
    public PaymentStatus Status { get; set; }
    public string? SafeEventReference { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
}

public sealed class Refund : AuditableEntity
{
    public Guid PaymentId { get; set; }
    public Guid OrderId { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public string? ProviderRefundReference { get; set; }
    public RefundStatus Status { get; set; }
}

public sealed class DigitalEntitlement : AuditableEntity
{
    public Guid UserId { get; set; }
    public Guid OrderItemId { get; set; }
    public Guid BookVariantId { get; set; }
    public DateTimeOffset GrantedAtUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
    public EntitlementStatus Status { get; set; }
}

public sealed class DigitalDownloadEvent : AuditableEntity
{
    public Guid UserId { get; set; }
    public Guid DigitalEntitlementId { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
    public bool Succeeded { get; set; }
    public string? SecurityMetadata { get; set; }
    public int DownloadCount { get; set; }
}

public sealed class Notification : AuditableEntity
{
    public Guid UserId { get; set; }
    public NotificationType Type { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? ImageKey { get; set; }
    public string? ReferenceType { get; set; }
    public Guid? ReferenceId { get; set; }
    public DateTimeOffset? ReadAtUtc { get; set; }
}

public sealed class NotificationPreference : AuditableEntity
{
    public Guid UserId { get; set; }
    public NotificationChannel Channel { get; set; }
    public NotificationType Type { get; set; }
    public bool IsEnabled { get; set; } = true;
}

public sealed class BookReview : AuditableEntity
{
    public Guid UserId { get; set; }
    public Guid BookId { get; set; }
    public int Rating { get; set; }
    public string? Title { get; set; }
    public string? Body { get; set; }
    public ReviewStatus Status { get; set; }
    public bool IsVerifiedPurchase { get; set; }
}

public sealed class Faq : AuditableEntity
{
    public string LanguageCode { get; set; } = string.Empty;
    public string Question { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ContactMessage : AuditableEntity
{
    public Guid? UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public ContactMessageStatus Status { get; set; }
    public string? AdminResponse { get; set; }
    public string? RespondedBy { get; set; }
    public DateTimeOffset? RespondedAtUtc { get; set; }
}

public sealed class ContentPage : AuditableEntity
{
    public string Slug { get; set; } = string.Empty;
    public string LanguageCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public int Version { get; set; } = 1;
    public DateTimeOffset? PublishedAtUtc { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class EmailOutboxMessage : AuditableEntity
{
    public string Recipient { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string TextBody { get; set; } = string.Empty;
    public DateTimeOffset NextAttemptAtUtc { get; set; }
    public DateTimeOffset? LeaseExpiresAtUtc { get; set; }
    public Guid? LeaseId { get; set; }
    public DateTimeOffset? SentAtUtc { get; set; }
    public int AttemptCount { get; set; }
    public string? LastError { get; set; }
}

public sealed class AuditLog : AuditableEntity
{
    public string? ActorId { get; set; }
    public Guid? ActorUserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
    public string? IpAddress { get; set; }
    public string? CorrelationId { get; set; }
    public string? RedactedChangeSummary { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
}

public sealed class AppSetting : AuditableEntity
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string ValueType { get; set; } = "string";
    public bool IsPublic { get; set; }
}

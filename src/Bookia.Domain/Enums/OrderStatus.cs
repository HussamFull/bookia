namespace Bookia.Domain.Enums;

/// <summary>Defines order lifecycle states.</summary>
public enum OrderStatus
{
    Pending = 0,
    Confirmed = 1,
    Processing = 2,
    Shipped = 3,
    Delivered = 4,
    Cancelled = 5,
    ReturnRequested = 6,
    Returned = 7,
    Refunded = 8,
    PartiallyRefunded = 9,
    Failed = 10
}

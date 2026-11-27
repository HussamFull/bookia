namespace Bookia.Domain.Enums;

/// <summary>Defines payment lifecycle states.</summary>
public enum PaymentStatus
{
    Pending = 0,
    Authorized = 1,
    Captured = 2,
    Failed = 3,
    Cancelled = 4,
    Expired = 5,
    Refunded = 6,
    PartiallyRefunded = 7
}

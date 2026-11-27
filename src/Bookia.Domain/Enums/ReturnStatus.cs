namespace Bookia.Domain.Enums;

/// <summary>Defines return request states.</summary>
public enum ReturnStatus
{
    Requested = 0,
    Approved = 1,
    Rejected = 2,
    ItemsReceived = 3,
    Inspected = 4,
    RefundIssued = 5,
    Closed = 6
}

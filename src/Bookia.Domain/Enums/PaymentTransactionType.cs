namespace Bookia.Domain.Enums;

/// <summary>Defines the type of a payment transaction event.</summary>
public enum PaymentTransactionType
{
    Authorization = 0,
    Capture = 1,
    Refund = 2,
    Void = 3,
    Chargeback = 4,
    Notification = 5
}

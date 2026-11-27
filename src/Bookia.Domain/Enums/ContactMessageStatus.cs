namespace Bookia.Domain.Enums;

/// <summary>Defines the status of a contact/support message.</summary>
public enum ContactMessageStatus
{
    New = 0,
    Read = 1,
    InProgress = 2,
    Resolved = 3,
    Closed = 4
}

namespace Bookia.Domain.Enums;

/// <summary>Defines the moderation status of a book review.</summary>
public enum ReviewStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Flagged = 3
}

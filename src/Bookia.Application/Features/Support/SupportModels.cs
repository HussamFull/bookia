using System.ComponentModel.DataAnnotations;

namespace Bookia.Application.Features.Support;

/// <summary>Localized frequently asked question.</summary>
public sealed record FaqResponse(Guid Id, string Question, string Answer, int DisplayOrder);

/// <summary>Contact message submitted to Bookia support.</summary>
public sealed record CreateContactMessageRequest
{
    [Required, StringLength(200)]
    public required string Name { get; init; }

    [Required, EmailAddress, StringLength(256)]
    public required string Email { get; init; }

    [Required, StringLength(300)]
    public required string Subject { get; init; }

    [Required, StringLength(6000, MinimumLength = 10)]
    public required string Message { get; init; }
}

/// <summary>Confirmation returned after saving a support message.</summary>
public sealed record ContactMessageResponse(Guid Id, string Status, DateTimeOffset CreatedAtUtc);

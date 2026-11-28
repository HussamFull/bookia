using System.ComponentModel.DataAnnotations;

namespace Bookia.Application.Configuration;

/// <summary>
/// Payment orchestration defaults and checkout reservation policies.
/// </summary>
public sealed class PaymentOptions
{
    public const string SectionName = "Payments";

    [Required(AllowEmptyStrings = false)]
    public string DefaultProvider { get; init; } = "Cod";

    public bool EnableCod { get; init; } = true;

    public bool EnableBankTransfer { get; init; } = true;

    public bool EnableDevelopmentProvider { get; init; }

    public string? BankTransferInstructions { get; init; }

    public Dictionary<string, string> WebhookSecrets { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    [Range(5, 1440)]
    public int InventoryReservationMinutes { get; init; } = 15;
}

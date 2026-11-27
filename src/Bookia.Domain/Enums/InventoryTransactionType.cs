namespace Bookia.Domain.Enums;

/// <summary>Defines the type of inventory movement in the ledger.</summary>
public enum InventoryTransactionType
{
    Receipt = 0,
    Reservation = 1,
    ReservationRelease = 2,
    Sale = 3,
    Return = 4,
    ManualAdjustment = 5,
    Damage = 6,
    Transfer = 7
}

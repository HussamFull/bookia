namespace Bookia.Domain.Enums;

/// <summary>Defines shipment tracking states.</summary>
public enum ShipmentStatus
{
    Preparing = 0,
    Shipped = 1,
    InTransit = 2,
    OutForDelivery = 3,
    Delivered = 4,
    FailedDelivery = 5,
    Returned = 6
}

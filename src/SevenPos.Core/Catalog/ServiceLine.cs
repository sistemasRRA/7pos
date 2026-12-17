namespace SevenPos.Core.Catalog;

/// <summary>
/// Doc: Proceso / línea de servicio (Tintorería, Planchado, Sastrería, 7shoes, 7PLUS…).
/// Each product belongs to one line; modifier options are shared and say which lines they apply to
/// (ADR 0018). The same
/// garment can be sold by several lines at different prices (CAMISA in Tintorería and in Planchado).
/// </summary>
public class ServiceLine : SyncEntity
{
    public required string Name { get; set; }
    /// <summary>Order of the lines on the screen.</summary>
    public int SortOrder { get; set; }
    /// <summary>The latest a ticket with this service can be promised, in days: 3 (72 hours) is the standard, 7PLUS has 20.</summary>
    public int MaxPromiseDays { get; set; } = DeliveryPromise.StandardMaxDays;
}

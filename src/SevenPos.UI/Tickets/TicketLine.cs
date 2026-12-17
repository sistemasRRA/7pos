using SevenPos.Core.Catalog;

namespace SevenPos.UI.Tickets;

/// <summary>
/// Garments of the same kind with the same extras, captured together in the wizard
/// (e.g. 3 shirts with starch). Saved as one Garment row per piece.
/// Sold by the kilo, a line is one load with its weight.
/// The price here is a preview: TicketService prices the ticket again when it is saved.
/// </summary>
public sealed record TicketLine(CatalogEntry Entry, IReadOnlyList<Modifier> Modifiers, int Quantity, decimal? WeightKg = null)
{
    public PriceResult UnitPrice => PriceCalculator.Calculate(KiloPricing.BasePrice(Entry.Product, Entry.Price, WeightKg), Modifiers);
    public int? ChargedKilos => KiloPricing.ChargedKilos(Entry.Product, WeightKg);
    public decimal Total => UnitPrice.Total * Quantity;
}

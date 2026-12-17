namespace SevenPos.Core.Catalog;

/// <summary>
/// Doc: Matriz de precios. The prices of one zone or store type ("Lista B").
/// Each branch sells from exactly one list. Only Admin and Marketing manage lists (ADR 0017).
/// Only the list A has its own prices; AA, B and C are list A plus a fixed amount (ADR 0016).
/// </summary>
public class PriceList : SyncEntity
{
    public required string Name { get; set; }
    /// <summary>Which client list this is. One active list per tier.</summary>
    public PriceTier Tier { get; set; } = PriceTier.A;
    public List<PriceListItem> Items { get; set; } = [];
}

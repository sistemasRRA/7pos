namespace SevenPos.Core.Catalog;

/// <summary>
/// A service a branch offers, and the price list that service sells from there (ADR 0020): for example
/// Leones sells Tintorería from list AA. A branch sells a product only through one of these rows.
/// </summary>
public class BranchServiceLine : SyncEntity
{
    public Guid BranchId { get; set; }
    public Branch? Branch { get; set; }
    public Guid ServiceLineId { get; set; }
    public ServiceLine? ServiceLine { get; set; }
    public Guid PriceListId { get; set; }
    public PriceList? PriceList { get; set; }
}

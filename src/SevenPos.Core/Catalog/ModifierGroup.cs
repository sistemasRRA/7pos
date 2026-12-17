namespace SevenPos.Core.Catalog;

/// <summary>
/// Doc: Categoría. A question the wizard asks about a garment (Tamaño, Textil, Almidón…), with its
/// options (the Modifiers). The cashier picks at most one option per group. Groups are shared by
/// every service (ADR 0018) and asked in SortOrder, one step order for all services.
/// </summary>
public class ModifierGroup : SyncEntity
{
    public required string Name { get; set; }
    /// <summary>The step number: the order the wizard asks the groups.</summary>
    public int SortOrder { get; set; }
    public List<Modifier> Modifiers { get; set; } = [];
}

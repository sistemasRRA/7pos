namespace SevenPos.Core.Catalog;

/// <summary>
/// Doc: "Aplica a". A service a shared modifier option applies to (ADR 0018). Only products of
/// these services may offer the option.
/// </summary>
public class ModifierServiceLine : SyncEntity
{
    public Guid ModifierId { get; set; }
    public Modifier? Modifier { get; set; }
    public Guid ServiceLineId { get; set; }
    public ServiceLine? ServiceLine { get; set; }
}

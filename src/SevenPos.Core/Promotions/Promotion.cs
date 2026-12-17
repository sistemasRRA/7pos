namespace SevenPos.Core.Promotions;

/// <summary>The five kinds of promotion of Admin › Promociones (ADR 0019).</summary>
public enum PromotionType
{
    /// <summary>2×1 — Lleva 2 paga 1: of every two garments it applies to, the cheaper one is free.</summary>
    BuyTwoPayOne,
    /// <summary>% Descuento general: Percent off what it applies to.</summary>
    PercentOff,
    /// <summary>Volumen → % Descuento: from MinGarments garments, Percent off them.</summary>
    VolumePercentOff,
    /// <summary>Volumen → Precio fijo por prenda: from MinGarments garments, each costs FixedPrice (if it costs more).</summary>
    VolumeFixedPrice,
    /// <summary>Cupón / Código de redención: Percent off, only with one of its coupon codes.</summary>
    Coupon,
}

/// <summary>What a promotion applies to: the whole ticket, some services or some products (its PromotionTargets).</summary>
public enum PromotionScope { Ticket, Services, Products }

/// <summary>The days a promotion is valid, by Mexico City date.</summary>
[Flags]
public enum ValidDays
{
    None = 0,
    Sunday = 1, Monday = 2, Tuesday = 4, Wednesday = 8, Thursday = 16, Friday = 32, Saturday = 64,
    All = Sunday | Monday | Tuesday | Wednesday | Thursday | Friday | Saturday,
}

/// <summary>
/// Doc: Promoción. A discount Marketing sets up (ADR 0013, 0019). It applies between StartsOn and EndsOn,
/// on its Days, in its branch (null = toda la red), while Enabled. IsActive false means deleted.
/// </summary>
public class Promotion : SyncEntity
{
    public required string Name { get; set; }
    public PromotionType Type { get; set; }
    public PromotionScope Scope { get; set; }
    /// <summary>For % general, Volumen % and Cupón: 10 = 10%.</summary>
    public decimal? Percent { get; set; }
    /// <summary>For the Volumen types: how many garments it applies to are needed.</summary>
    public int? MinGarments { get; set; }
    /// <summary>For Volumen precio fijo: what each garment costs, in pesos with IVA.</summary>
    public decimal? FixedPrice { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public ValidDays Days { get; set; } = ValidDays.All;
    /// <summary>Null: the whole network ("Toda la red").</summary>
    public Guid? BranchId { get; set; }
    /// <summary>"Activa" on the screen.</summary>
    public bool Enabled { get; set; }
    /// <summary>Whether it can be given together with other promotions.</summary>
    public bool Combinable { get; set; }
    public List<PromotionTarget> Targets { get; set; } = [];
}

/// <summary>A service or a product a promotion applies to (when its scope is Services or Products).</summary>
public class PromotionTarget : SyncEntity
{
    public Guid PromotionId { get; set; }
    public Guid? ServiceLineId { get; set; }
    public Guid? ProductId { get; set; }
}

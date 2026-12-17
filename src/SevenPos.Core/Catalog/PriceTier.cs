namespace SevenPos.Core.Catalog;

/// <summary>
/// The client's price lists. List A holds the normal prices; the others are list A plus a
/// fixed amount in pesos (ADR 0016). Prices are only stored in list A.
/// </summary>
public enum PriceTier { A, AA, B, C }

public static class PriceTiers
{
    /// <summary>Client: AA +$10, B −$10, C −$20 on the list A price.</summary>
    public static decimal Adjustment(PriceTier tier) => tier switch
    {
        PriceTier.AA => 10m,
        PriceTier.B => -10m,
        PriceTier.C => -20m,
        _ => 0m,
    };

    /// <summary>The lowest adjustment: a list A price must be above this so every list stays above $0.</summary>
    public static decimal MinimumListAPrice => -Enum.GetValues<PriceTier>().Min(Adjustment);

    public static bool IsDerived(PriceTier tier) => tier != PriceTier.A;

    /// <summary>For screens and docs: "Lista A + $10".</summary>
    public static string Describe(PriceTier tier) => Adjustment(tier) switch
    {
        0 => "Lista A",
        > 0 and var amount => $"Lista A + ${amount:0}",
        var amount => $"Lista A − ${-amount:0}",
    };
}

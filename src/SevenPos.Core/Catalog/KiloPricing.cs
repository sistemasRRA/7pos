namespace SevenPos.Core.Catalog;

/// <summary>
/// Products sold by the kilo (Lavandería): under the minimum they are not sold, and any fraction is charged as a whole
/// kilo: with a minimum of 6, 5.9 kg is refused and 6.0000111 kg pay 7 (docs/features/pricing.md).
/// </summary>
public static class KiloPricing
{
    public const decimal MaxWeightKg = 200;
    public const int LargestMinimum = 100;

    public static int ChargedKilos(decimal weightKg, int minKilos) => Math.Max(minKilos, (int)Math.Ceiling(weightKg));

    /// <summary>The kilos charged for a product sold by the kilo; null for one sold by the piece. Without a weight yet, the minimum.</summary>
    public static int? ChargedKilos(Product product, decimal? weightKg) =>
        product.MinKilos is { } min ? ChargedKilos(weightKg ?? 0, min) : null;

    /// <summary>The price before extras: the list price, times the kilos charged if it is sold by the kilo.</summary>
    public static decimal BasePrice(Product product, decimal listPrice, decimal? weightKg) =>
        listPrice * (ChargedKilos(product, weightKg) ?? 1);

    /// <summary>A product by the kilo needs a weight of at least its minimum; one by the piece takes none.</summary>
    public static bool IsValidWeight(Product product, decimal? weightKg) =>
        product.MinKilos is { } min ? weightKg >= min && weightKg <= MaxWeightKg : weightKg is null;
}

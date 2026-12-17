namespace SevenPos.Core.Cash;

/// <summary>How many of one Mexican bill or coin: 3 × $200. Stored as JSON inside its row.</summary>
public class BillCount
{
    public decimal Value { get; set; }
    public int Count { get; set; }
}

/// <summary>The Mexican peso bills and coins the drawer counts, largest first.</summary>
public static class Denominations
{
    public static readonly IReadOnlyList<decimal> Bills = [1000m, 500m, 200m, 100m, 50m, 20m];
    public static readonly IReadOnlyList<decimal> Coins = [10m, 5m, 2m, 1m, 0.5m];
    public static readonly IReadOnlyList<decimal> All = [.. Bills, .. Coins];

    /// <summary>Every value is a real bill or coin, appears once, and its count is 0 or more.</summary>
    public static bool IsValid(IReadOnlyCollection<BillCount> lines) =>
        lines.All(l => All.Contains(l.Value) && l.Count >= 0)
        && lines.Select(l => l.Value).Distinct().Count() == lines.Count;

    public static decimal Total(IEnumerable<BillCount> lines) => lines.Sum(l => l.Value * l.Count);

    /// <summary>Only the lines with a count, largest first: what is worth storing.</summary>
    public static List<BillCount> Clean(IEnumerable<BillCount> lines) =>
        lines.Where(l => l.Count > 0).OrderByDescending(l => l.Value)
            .Select(l => new BillCount { Value = l.Value, Count = l.Count }).ToList();
}

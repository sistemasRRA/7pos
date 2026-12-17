namespace SevenPos.Core.Cash;

/// <summary>An amount for one card type and brand: what the terminal's batch says, or what was deposited. Stored as JSON inside its row.</summary>
public class CardCount
{
    public CardType Type { get; set; }
    public CardBrand Brand { get; set; }
    public decimal Amount { get; set; }

    /// <summary>Each line $0 or more in whole cents, and each type and brand once.</summary>
    public static bool IsValid(IReadOnlyCollection<CardCount> lines) =>
        lines.All(l => l.Amount >= 0 && decimal.Round(l.Amount, 2) == l.Amount
            && Enum.IsDefined(l.Type) && Enum.IsDefined(l.Brand))
        && lines.Select(l => (l.Type, l.Brand)).Distinct().Count() == lines.Count;

    /// <summary>Only the lines with an amount, in type and brand order.</summary>
    public static List<CardCount> Clean(IEnumerable<CardCount> lines) =>
        lines.Where(l => l.Amount > 0).OrderBy(l => l.Type).ThenBy(l => l.Brand)
            .Select(l => new CardCount { Type = l.Type, Brand = l.Brand, Amount = l.Amount }).ToList();
}

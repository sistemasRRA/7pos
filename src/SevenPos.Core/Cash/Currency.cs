namespace SevenPos.Core.Cash;

/// <summary>
/// A foreign currency a customer may pay in (USD, EUR, CAD…), with a manual exchange rate in pesos per unit.
/// One list for the whole system, not per branch. The peso (MXN) is the base and is not stored: every price
/// and payment is in pesos, and Cobrar shows the total converted for reference (docs/features/currencies.md).
/// </summary>
public class Currency : SyncEntity
{
    /// <summary>ISO 4217 code, three capital letters. Never changes.</summary>
    public required string Code { get; set; }
    public required string Name { get; set; }
    /// <summary>Shown before the amount: "US$", "€", "C$".</summary>
    public required string Symbol { get; set; }
    /// <summary>Pesos per unit, up to 4 decimals: 17.92 means US$1 = $17.92.</summary>
    public decimal Rate { get; set; }
    /// <summary>When the rate was last changed, so the screen can show how old it is.</summary>
    public DateTime RateUpdatedAtUtc { get; set; }
}

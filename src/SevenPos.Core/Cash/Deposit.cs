namespace SevenPos.Core.Cash;

/// <summary>Cash = bills taken from the drawer to the bank. Card = the terminal's batch close (cierre de lote).</summary>
public enum DepositKind { Cash, Card }

/// <summary>
/// Doc: Depósito. Money that leaves the shift's expected amounts: cash taken to the bank (lowers the expected cash)
/// or a card batch settled by the terminal (lowers the expected card amount). Rules: docs/features/shifts.md.
/// </summary>
public class Deposit : SyncEntity
{
    public Guid ShiftId { get; set; }
    /// <summary>Who made it.</summary>
    public Guid UserId { get; set; }
    public DepositKind Kind { get; set; }
    /// <summary>The total of the bills (cash) or of the card lines (card).</summary>
    public decimal Amount { get; set; }
    public string? Observations { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    /// <summary>Cash deposits: the bills and coins taken.</summary>
    public List<BillCount> Bills { get; set; } = [];
    /// <summary>Card deposits: the batch by type and brand.</summary>
    public List<CardCount> Cards { get; set; } = [];
}

namespace SevenPos.Core.Cash;

/// <summary>
/// Doc: Cajas_Turnos. One cashier shift on the branch's cash drawer, from opening
/// (opening cash) to the close (Corte Z). A branch has at most one open shift.
/// The counts are not blind: the Caja shows the expected amounts while the shift is open (ADR 0015).
/// Totals per payment method are NOT stored here; they are computed from the
/// shift's Payments (ADR 0007). Rules: docs/features/shifts.md.
/// </summary>
public class Shift : SyncEntity
{
    public Guid BranchId { get; set; }
    /// <summary>Who opened the shift.</summary>
    public Guid UserId { get; set; }
    /// <summary>Doc: Fondo_Inicial. Cash in the drawer when the shift opens.</summary>
    public decimal OpeningCash { get; set; }
    public DateTime OpenedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Empty while the shift is open.</summary>
    public DateTime? ClosedAtUtc { get; set; }
    public Guid? ClosedByUserId { get; set; }
    /// <summary>
    /// The last cash count by bill and coin (Conteo físico). Saved while the shift is open and can be
    /// changed until the close, which uses it (ADR 0015).
    /// </summary>
    public List<BillCount> CashCount { get; set; } = [];
    /// <summary>When the cash count was last saved. Empty = never counted, and the shift can't be closed.</summary>
    public DateTime? CashCountedAtUtc { get; set; }
    /// <summary>The last terminal count by card type and brand (Conteo de terminal). None saved = $0.</summary>
    public List<CardCount> CardCount { get; set; } = [];
    public DateTime? CardCountedAtUtc { get; set; }

    /// <summary>At the close: the total of the cash count.</summary>
    public decimal? CountedCash { get; set; }
    /// <summary>Counted − expected cash at the close. Negative = short, positive = over.</summary>
    public decimal? CashDifference { get; set; }
    /// <summary>At the close: the total of the terminal count.</summary>
    public decimal? CountedCard { get; set; }
    /// <summary>Counted − expected card amount at the close.</summary>
    public decimal? CardDifference { get; set; }

    public bool IsOpen => ClosedAtUtc is null;

    public List<Payment> Payments { get; set; } = [];
    public List<CashWithdrawal> Withdrawals { get; set; } = [];
    public List<Deposit> Deposits { get; set; } = [];
}

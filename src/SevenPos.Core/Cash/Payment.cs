namespace SevenPos.Core.Cash;

/// <summary>Doc: Naturaleza. Advance = taken when the ticket is created (Cobro_Anticipado); Settlement = taken later, usually at pickup (Liquidacion).</summary>
public enum PaymentType { Advance, Settlement }

/// <summary>Wallet arrives in Phase 3 with the guest's balance; today Cash, Card and PaymentLink are accepted.</summary>
public enum PaymentMethod { Cash, Card, Wallet, PaymentLink }

/// <summary>Tipo de tarjeta. Recorded for card payments only.</summary>
public enum CardType { Credit, Debit }

/// <summary>Marca / red de la tarjeta. Recorded for card payments only.</summary>
public enum CardBrand { Visa, Mastercard, AmericanExpress }

/// <summary>Doc: Transacciones_Pagos. Rules: docs/features/payments.md.</summary>
public class Payment : SyncEntity
{
    public Guid TicketId { get; set; }
    /// <summary>Shift in which the money came in (for the shift close report). Always an open shift of the ticket's branch.</summary>
    public Guid ShiftId { get; set; }
    /// <summary>Who received the money.</summary>
    public Guid UserId { get; set; }
    public decimal Amount { get; set; }
    public PaymentType Type { get; set; }
    public PaymentMethod Method { get; set; }
    /// <summary>Only for card payments (required for new ones; older card payments may not have it).</summary>
    public CardType? CardType { get; set; }
    /// <summary>Only for card payments (required for new ones; older card payments may not have it).</summary>
    public CardBrand? CardBrand { get; set; }
    public DateTime PaidAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Cash payments only: what the customer handed over (Recibido), when the cashier typed it. At least Amount.</summary>
    public decimal? CashReceived { get; set; }
    /// <summary>Cash payments only, optional: the bills and coins the customer handed over. They add up to CashReceived.</summary>
    public List<BillCount> ReceivedBills { get; set; } = [];

    /// <summary>The change handed back. Amount is what stays in the drawer, so the change never counts as income.</summary>
    public decimal Change => CashReceived is { } received ? received - Amount : 0;
}

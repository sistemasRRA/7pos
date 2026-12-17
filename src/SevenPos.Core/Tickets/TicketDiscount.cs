namespace SevenPos.Core.Tickets;

/// <summary>
/// A discount a ticket got: which promotion (and coupon) and how much, frozen at the moment of sale
/// (ADR 0019). Ticket.Discounts is their sum; a promotion's uses are its rows.
/// </summary>
public class TicketDiscount : SyncEntity
{
    public Guid TicketId { get; set; }
    public Guid PromotionId { get; set; }
    public Promotion? Promotion { get; set; }
    public Guid? CouponId { get; set; }
    public Coupon? Coupon { get; set; }
    /// <summary>The promotion's name when it was given, as the ticket shows it.</summary>
    public required string Description { get; set; }
    public decimal Amount { get; set; }
}

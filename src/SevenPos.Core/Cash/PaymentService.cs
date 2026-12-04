using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;

namespace SevenPos.Core.Cash;

public enum PaymentError
{
    NotAllowed, TicketNotFound, OtherBranch, TicketCancelled, NoOpenShift, InvalidAmount, AmountExceedsBalance,
    MethodNotAccepted, CardDetailsRequired,
}

/// <summary>Tipo y marca of a card payment.</summary>
public record CardDetails(CardType Type, CardBrand Brand);

/// <summary>
/// Money the customer pays: part or all of the total when the ticket is created, or of the balance later.
/// Type (naturaleza) is chosen by the cashier; when missing it is Advance at creation and Settlement later.
/// Card is required for card payments and ignored for the others.
/// </summary>
public record NewPayment(decimal Amount, PaymentMethod Method, PaymentType? Type = null, CardDetails? Card = null);

public record PaymentResult(Payment? Payment, decimal BalanceDue, PaymentError? Error)
{
    public bool Succeeded => Payment is not null;
}

/// <summary>Money received for a ticket. Rules: docs/features/payments.md.</summary>
public class PaymentService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    /// <summary>
    /// A payment link is recorded once the customer has paid it. Wallet arrives in Phase 3, when guests have a balance.
    /// </summary>
    public static readonly IReadOnlyList<PaymentMethod> AcceptedMethods = [PaymentMethod.Cash, PaymentMethod.Card, PaymentMethod.PaymentLink];

    /// <summary>More than $0, whole cents.</summary>
    public static bool IsValidAmount(decimal amount) => amount > 0 && decimal.Round(amount, 2) == amount;

    /// <summary>The checks every payment passes, at creation or later. Null when it is fine.</summary>
    public static PaymentError? Check(NewPayment payment) =>
        !IsValidAmount(payment.Amount) ? PaymentError.InvalidAmount
        : !AcceptedMethods.Contains(payment.Method) ? PaymentError.MethodNotAccepted
        : payment.Method == PaymentMethod.Card && payment.Card is null ? PaymentError.CardDetailsRequired
        : null;

    /// <summary>
    /// Pays part or all of a ticket's balance after it was created, on the branch's open shift.
    /// Usually a Settlement at pickup; the cashier may record it as an Advance (paid before pickup).
    /// </summary>
    public async Task<PaymentResult> PayAsync(Guid actorUserId, Guid ticketId, NewPayment payment)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == actorUserId);
        if (actor is not { IsActive: true } || actor.Role == UserRole.Marketing) return Fail(PaymentError.NotAllowed);
        if (Check(payment) is { } invalid) return Fail(invalid);
        var amount = payment.Amount;

        await using var transaction = await db.Database.BeginTransactionAsync();
        // Lock the ticket: two terminals paying the same ticket run one after the other,
        // so the second one sees the balance the first one left.
        var ticket = await db.Tickets
            .FromSql($"SELECT * FROM tickets WHERE id = {ticketId} FOR UPDATE")
            .SingleOrDefaultAsync();
        if (ticket is null) return Fail(PaymentError.TicketNotFound);
        if (ticket.BranchId != actor.BranchId) return Fail(PaymentError.OtherBranch);
        if (ticket.Status == TicketStatus.Cancelled) return Fail(PaymentError.TicketCancelled);
        if (amount > ticket.BalanceDue) return Fail(PaymentError.AmountExceedsBalance, ticket.BalanceDue);

        var shift = await LockOpenShiftAsync(db, actor.BranchId);
        if (shift is null) return Fail(PaymentError.NoOpenShift, ticket.BalanceDue);

        var saved = Record(db, ticket, shift.Id, actor, payment, PaymentType.Settlement, clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return new(saved, ticket.BalanceDue, null);
    }

    /// <summary>
    /// The branch's open shift, locked for sharing until the transaction ends (SELECT … FOR SHARE).
    /// Many payments can hold it at once, but the close (FOR UPDATE) waits for them, and a
    /// payment that waited for a close finds no open shift. So no payment lands on a closed shift.
    /// </summary>
    internal static Task<Shift?> LockOpenShiftAsync(PosDbContext db, Guid branchId) =>
        db.Shifts
            .FromSql($"SELECT * FROM shifts WHERE branch_id = {branchId} AND closed_at_utc IS NULL FOR SHARE")
            .SingleOrDefaultAsync();

    /// <summary>
    /// Adds the payment, lowers the ticket's balance and writes PAYMENT_RECEIVED. The caller
    /// has validated it (<see cref="Check"/>) and saves it in the same transaction as the ticket.
    /// </summary>
    internal static Payment Record(PosDbContext db, Ticket ticket, Guid shiftId, User actor,
        NewPayment input, PaymentType defaultType, DateTime now)
    {
        var card = input.Method == PaymentMethod.Card ? input.Card : null;
        var payment = new Payment
        {
            TicketId = ticket.Id, ShiftId = shiftId, UserId = actor.Id,
            Amount = input.Amount, Method = input.Method, Type = input.Type ?? defaultType, PaidAtUtc = now,
            CardType = card?.Type, CardBrand = card?.Brand,
        };
        db.Payments.Add(payment);
        ticket.BalanceDue -= payment.Amount;
        db.AuditLogs.Add(new AuditLog
        {
            UserId = actor.Id,
            BranchId = actor.BranchId,
            Action = "PAYMENT_RECEIVED",
            NewValue = JsonSerializer.Serialize(new
            {
                ticketId = ticket.Id, folio = ticket.Folio, amount = payment.Amount, method = payment.Method.ToString(),
                type = payment.Type.ToString(), cardType = payment.CardType?.ToString(), cardBrand = payment.CardBrand?.ToString(),
                balanceDue = ticket.BalanceDue,
            }),
            CreatedAtUtc = now,
        });
        return payment;
    }

    private static PaymentResult Fail(PaymentError error, decimal balanceDue = 0) => new(null, balanceDue, error);
}

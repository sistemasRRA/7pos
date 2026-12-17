using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Common;
using SevenPos.Core.Data;

namespace SevenPos.Core.Cash;

/// <summary>A ticket that still owes money. Paid = Total − BalanceDue.</summary>
public record ReceivableLine(
    Guid TicketId,
    int Folio,
    string PublicOrderId,
    string GuestName,
    string GuestPhone,
    DateTime CreatedAtUtc,
    decimal Total,
    decimal Paid,
    decimal BalanceDue,
    int DaysOwed);

/// <summary>The branch's accounts receivable (cuentas por cobrar): one page, oldest first; Count, Total and OldestDays are of all of them.</summary>
public record ReceivablesReport(IReadOnlyList<ReceivableLine> Lines, int Count, int Page, decimal Total, int OldestDays);

/// <summary>
/// The receivables section of a shift close (Corte Z), as of the moment it closed:
/// what the shift's own tickets still owed, what it collected from older tickets, and the
/// branch's historical total outstanding.
/// </summary>
public record ShiftReceivables(
    decimal LeftPending,
    int LeftPendingTickets,
    decimal CollectedFromEarlier,
    decimal BranchOutstanding,
    int BranchOutstandingTickets);

/// <summary>
/// Accounts receivable: tickets that are not cancelled and still owe money. They are not stored
/// separately; they are read from the tickets and their payments (ADR 0007).
/// Rules: docs/features/receivables.md.
/// </summary>
public class ReceivablesService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    /// <summary>The receivables of the user's branch, or null when the user is not active branch staff.</summary>
    public async Task<ReceivablesReport?> GetForBranchAsync(Guid actorUserId, int page = 1)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == actorUserId);
        if (actor is not { IsActive: true } || actor.Role == UserRole.Marketing) return null;

        var owing = db.Tickets
            .Where(t => t.BranchId == actor.BranchId && t.IsActive && t.Status != TicketStatus.Cancelled && t.BalanceDue > 0);
        var totals = await owing
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Total = g.Sum(t => t.BalanceDue), Oldest = g.Min(t => t.CreatedAtUtc) })
            .SingleOrDefaultAsync();
        page = Paging.Clamp(page, totals?.Count ?? 0);
        var tickets = await owing
            .OrderBy(t => t.CreatedAtUtc).ThenBy(t => t.Folio)
            .TakePage(page)
            .Select(t => new { t.Id, t.Folio, t.PublicOrderId, t.Guest!.FullName, t.Guest.Phone, t.CreatedAtUtc, t.Total, t.BalanceDue })
            .AsNoTracking()
            .ToListAsync();

        var today = BusinessTime.Today(clock);
        var lines = tickets.Select(t => new ReceivableLine(
            t.Id, t.Folio, t.PublicOrderId, t.FullName, t.Phone, t.CreatedAtUtc, t.Total, t.Total - t.BalanceDue, t.BalanceDue,
            today.DayNumber - BusinessTime.LocalDate(t.CreatedAtUtc).DayNumber)).ToList();
        var oldestDays = totals is null ? 0 : today.DayNumber - BusinessTime.LocalDate(totals.Oldest).DayNumber;
        return new ReceivablesReport(lines, totals?.Count ?? 0, page, totals?.Total ?? 0, oldestDays);
    }

    /// <summary>
    /// The receivables of a shift as of <paramref name="asOfUtc"/> (its close, or now while it is open).
    /// Balances are rebuilt from the totals and the payments made up to that moment, so a closed
    /// Corte keeps its numbers when its tickets are paid later.
    /// </summary>
    internal static async Task<ShiftReceivables> ForShiftAsync(PosDbContext db, Shift shift, DateTime asOfUtc)
    {
        var shiftOwed = OwedAsOf(db.Tickets.Where(t => t.ShiftId == shift.Id), asOfUtc);
        var branchOwed = OwedAsOf(db.Tickets.Where(t => t.BranchId == shift.BranchId), asOfUtc);
        var collected = await db.Payments
            .Where(p => p.ShiftId == shift.Id && p.IsActive)
            .Where(p => db.Tickets.Any(t => t.Id == p.TicketId && t.ShiftId != shift.Id))
            .SumAsync(p => p.Amount);

        return new ShiftReceivables(
            await shiftOwed.SumAsync(), await shiftOwed.CountAsync(),
            collected,
            await branchOwed.SumAsync(), await branchOwed.CountAsync());
    }

    /// <summary>What each ticket still owed at a moment: its total minus the payments made until then. Only tickets that owed something.</summary>
    private static IQueryable<decimal> OwedAsOf(IQueryable<Ticket> tickets, DateTime asOfUtc) => tickets
        .Where(t => t.IsActive && t.Status != TicketStatus.Cancelled && t.CreatedAtUtc <= asOfUtc)
        .Select(t => t.Total - (t.Payments.Where(p => p.IsActive && p.PaidAtUtc <= asOfUtc).Sum(p => (decimal?)p.Amount) ?? 0m))
        .Where(owed => owed > 0);
}

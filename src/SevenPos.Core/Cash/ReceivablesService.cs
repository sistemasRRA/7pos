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

/// <summary>The branch's accounts receivable (cuentas por cobrar), oldest first.</summary>
public record ReceivablesReport(IReadOnlyList<ReceivableLine> Lines, decimal Total);

/// <summary>
/// Accounts receivable: tickets that are not cancelled and still owe money. They are not stored
/// separately; they are read from the tickets and their payments (ADR 0007).
/// Rules: docs/features/receivables.md.
/// </summary>
public class ReceivablesService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    /// <summary>The receivables of the user's branch, or null when the user is not active branch staff.</summary>
    public async Task<ReceivablesReport?> GetForBranchAsync(Guid actorUserId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == actorUserId);
        if (actor is not { IsActive: true } || actor.Role == UserRole.Marketing) return null;

        var tickets = await db.Tickets
            .Where(t => t.BranchId == actor.BranchId && t.IsActive && t.Status != TicketStatus.Cancelled && t.BalanceDue > 0)
            .OrderBy(t => t.CreatedAtUtc).ThenBy(t => t.Folio)
            .Select(t => new { t.Id, t.Folio, t.PublicOrderId, t.Guest!.FullName, t.Guest.Phone, t.CreatedAtUtc, t.Total, t.BalanceDue })
            .AsNoTracking()
            .ToListAsync();

        var today = BusinessTime.Today(clock);
        var lines = tickets.Select(t => new ReceivableLine(
            t.Id, t.Folio, t.PublicOrderId, t.FullName, t.Phone, t.CreatedAtUtc, t.Total, t.Total - t.BalanceDue, t.BalanceDue,
            today.DayNumber - BusinessTime.LocalDate(t.CreatedAtUtc).DayNumber)).ToList();
        return new ReceivablesReport(lines, lines.Sum(l => l.BalanceDue));
    }
}

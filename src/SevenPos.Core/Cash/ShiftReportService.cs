using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;
using SevenPos.Core.Organization;
using SevenPos.Core.Tickets;

namespace SevenPos.Core.Cash;

/// <summary>
/// One row of "Historial de cortes". Cash, Card and Other (link, wallet) are the shift's payments by method;
/// CountedCash is the cash declared at the close.
/// Receivables are as of the close (ADR 0007): LeftPending = what the shift's tickets still owed,
/// BranchOutstanding = what the whole branch owed. CardDifference is empty for shifts closed before the
/// terminal was counted.
/// </summary>
public record ShiftClosureRow(
    Guid ShiftId, DateTime OpenedAtUtc, DateTime ClosedAtUtc, string OpenedBy, string ClosedBy,
    decimal OpeningCash, decimal CountedCash, decimal Cash, decimal Card, decimal Other, decimal CollectedFromEarlier, decimal LeftPending, decimal BranchOutstanding,
    decimal CashDifference, decimal? CardDifference);

/// <summary>One page of a branch's closures, newest first. Page is 1-based; there is always at least one page.</summary>
public record ShiftClosures(Guid BranchId, string BranchName, IReadOnlyList<ShiftClosureRow> Rows, int Total, int Page, int PageSize)
{
    public int PageCount => Math.Max(1, (Total + PageSize - 1) / PageSize);
}

/// <summary>
/// What was sold and collected in a shift. Tickets, Garments and the sales count the tickets created in the
/// shift that are not cancelled. "Earlier" payments are those taken in the shift for tickets of other shifts (abonos).
/// </summary>
public record ShiftSales(
    int Tickets, int Garments, decimal GrossSales, decimal Discounts, decimal NetSales,
    decimal CollectedTotal, decimal CollectedOnNewTickets, int CancelledTickets, int NewGuests,
    decimal CollectedFromEarlier, int EarlierPayments, int EarlierTickets, decimal EarlierCash, decimal EarlierCard, decimal EarlierOther)
{
    public decimal AverageTicket => Tickets == 0 ? 0 : Math.Round(NetSales / Tickets, 2);
    public decimal GarmentsPerTicket => Tickets == 0 ? 0 : Math.Round((decimal)Garments / Tickets, 2);
}

/// <summary>The branch's tickets from the start up to the close, without cancelled ones.</summary>
public record ShiftHistory(int Tickets, int Garments, decimal Sales)
{
    public decimal AverageTicket => Tickets == 0 ? 0 : Math.Round(Sales / Tickets, 2);
    public decimal GarmentsPerTicket => Tickets == 0 ? 0 : Math.Round((decimal)Garments / Tickets, 2);
}

/// <summary>
/// The report of a shift: the summary (cash, methods, receivables) plus sales and history. For a closed shift it is
/// the Corte Z; for the open shift it is the shift so far (the Caja page and the Corte X).
/// </summary>
public record ShiftReport(ShiftSummary Summary, string BranchName, ShiftSales Sales, ShiftHistory History);

/// <summary>
/// Historial de cortes (closed shifts, by pages), the Corte Z report of each, and the open shift so far (Corte X).
/// Branch staff see their own branch; an Admin chooses any. Rules: docs/features/shift-closures.md.
/// </summary>
public class ShiftReportService(IDbContextFactory<PosDbContext> dbFactory, ShiftService shifts, TimeProvider clock)
{
    public const int DefaultPageSize = Paging.PageSize;

    /// <summary>
    /// One page of the closed shifts of a branch (the user's own when null), newest close first. A page out of
    /// range gives the nearest one. Null when the user is not active branch staff, or asks for another branch
    /// without being an Admin.
    /// </summary>
    public async Task<ShiftClosures?> ListClosuresAsync(Guid actorUserId, int page, int pageSize = DefaultPageSize, Guid? branchId = null)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AllowedUserAsync(db, actorUserId);
        if (actor is null || !CanSee(actor, branchId ?? actor.BranchId)) return null;
        var branch = await db.Branches.AsNoTracking().SingleOrDefaultAsync(b => b.Id == (branchId ?? actor.BranchId));
        if (branch is null) return null;

        pageSize = Math.Max(1, pageSize);
        var closedShifts = db.Shifts.Where(s => s.BranchId == branch.Id && s.ClosedAtUtc != null);
        var total = await closedShifts.CountAsync();
        page = Math.Clamp(page, 1, Math.Max(1, (total + pageSize - 1) / pageSize));
        var shiftsOfPage = await closedShifts
            .OrderByDescending(s => s.ClosedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .AsNoTracking()
            .ToListAsync();
        var ids = shiftsOfPage.Select(s => s.Id).ToList();

        var userIds = shiftsOfPage.Select(s => s.UserId).Concat(shiftsOfPage.Select(s => s.ClosedByUserId!.Value)).Distinct().ToList();
        var names = await db.Users.Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name);
        var byMethod = await db.Payments
            .Where(p => ids.Contains(p.ShiftId) && p.IsActive)
            .GroupBy(p => new { p.ShiftId, p.Method })
            .Select(g => new { g.Key.ShiftId, g.Key.Method, Total = g.Sum(p => p.Amount) })
            .ToListAsync();

        var rows = new List<ShiftClosureRow>();
        foreach (var shift in shiftsOfPage)
        {
            // One shift at a time: receivables are "as of" each close. Pages keep this to a few shifts.
            var receivables = await ReceivablesService.ForShiftAsync(db, shift, shift.ClosedAtUtc!.Value);
            var payments = byMethod.Where(p => p.ShiftId == shift.Id).ToList();
            rows.Add(new ShiftClosureRow(
                shift.Id, shift.OpenedAtUtc, shift.ClosedAtUtc.Value, names[shift.UserId], names[shift.ClosedByUserId!.Value],
                shift.OpeningCash, shift.CountedCash ?? 0,
                payments.Where(p => p.Method == PaymentMethod.Cash).Sum(p => p.Total),
                payments.Where(p => p.Method == PaymentMethod.Card).Sum(p => p.Total),
                payments.Where(p => p.Method is not (PaymentMethod.Cash or PaymentMethod.Card)).Sum(p => p.Total),
                receivables.CollectedFromEarlier, receivables.LeftPending, receivables.BranchOutstanding,
                shift.CashDifference ?? 0, shift.CardDifference));
        }
        return new ShiftClosures(branch.Id, branch.Name, rows, total, page, pageSize);
    }

    /// <summary>
    /// The Corte Z report of a closed shift of the user's branch (any branch for an Admin). Null for an open shift
    /// (see <see cref="GetOpenReportAsync"/>), another branch's shift, or a user who is not active branch staff.
    /// </summary>
    public async Task<ShiftReport?> GetReportAsync(Guid actorUserId, Guid shiftId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AllowedUserAsync(db, actorUserId);
        if (actor is null) return null;
        var shift = await db.Shifts.AsNoTracking().SingleOrDefaultAsync(s => s.Id == shiftId);
        if (shift is not { ClosedAtUtc: { } closedAt } || !CanSee(actor, shift.BranchId)) return null;
        return await BuildReportAsync(db, shift, closedAt);
    }

    /// <summary>
    /// The open shift of a branch (the user's own when null) so far: what the Caja page shows. Null without an
    /// open shift, or when the user may not see that branch.
    /// </summary>
    public async Task<ShiftReport?> GetOpenReportAsync(Guid actorUserId, Guid? branchId = null)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AllowedUserAsync(db, actorUserId);
        if (actor is null || !CanSee(actor, branchId ?? actor.BranchId)) return null;
        var shift = await OpenShiftAsync(db, branchId ?? actor.BranchId);
        return shift is null ? null : await BuildReportAsync(db, shift, clock.GetUtcNow().UtcDateTime);
    }

    /// <summary>
    /// Corte X: the open shift so far, like <see cref="GetOpenReportAsync"/>, recorded in the audit log as CORTE_X.
    /// The shift stays open. Null (and nothing recorded) without an open shift.
    /// </summary>
    public async Task<ShiftReport?> GetCorteXAsync(Guid actorUserId, Guid? branchId = null)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AllowedUserAsync(db, actorUserId);
        if (actor is null || !CanSee(actor, branchId ?? actor.BranchId)) return null;
        var shift = await OpenShiftAsync(db, branchId ?? actor.BranchId);
        if (shift is null) return null;

        var now = clock.GetUtcNow().UtcDateTime;
        var report = await BuildReportAsync(db, shift, now);
        db.AuditLogs.Add(new AuditLog
        {
            UserId = actor.Id, BranchId = shift.BranchId, Action = "CORTE_X", CreatedAtUtc = now,
            NewValue = System.Text.Json.JsonSerializer.Serialize(new
            {
                shiftId = shift.Id, tickets = report.Sales.Tickets, sales = report.Sales.NetSales,
                expectedCash = report.Summary.ExpectedCash, expectedCard = report.Summary.ExpectedCard,
            }),
        });
        await db.SaveChangesAsync();
        return report;
    }

    private static Task<Shift?> OpenShiftAsync(PosDbContext db, Guid branchId) =>
        db.Shifts.AsNoTracking().SingleOrDefaultAsync(s => s.BranchId == branchId && s.ClosedAtUtc == null);

    /// <summary>The report of a shift as of <paramref name="asOf"/>: its close, or now for the open shift.</summary>
    private async Task<ShiftReport> BuildReportAsync(PosDbContext db, Shift shift, DateTime asOf)
    {
        var shiftId = shift.Id;
        var closedAt = asOf;

        var summary = (await shifts.GetSummaryAsync(shiftId))!;
        var branchName = await db.Branches.Where(b => b.Id == shift.BranchId).Select(b => b.Name).SingleAsync();

        var shiftTickets = db.Tickets.Where(t => t.ShiftId == shiftId && t.IsActive);
        var sold = shiftTickets.Where(t => t.Status != TicketStatus.Cancelled);
        var sales = await sold
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Tickets = g.Count(),
                Garments = g.Sum(t => t.Garments.Count),
                Gross = g.Sum(t => t.Subtotal),
                Discounts = g.Sum(t => t.Discounts),
                Net = g.Sum(t => t.Total),
            })
            .SingleOrDefaultAsync();
        var cancelled = await shiftTickets.CountAsync(t => t.Status == TicketStatus.Cancelled);

        var payments = db.Payments.Where(p => p.ShiftId == shiftId && p.IsActive);
        var collected = await payments.SumAsync(p => p.Amount);
        var earlier = await payments
            .Where(p => db.Tickets.Any(t => t.Id == p.TicketId && t.ShiftId != shiftId))
            .Select(p => new { p.TicketId, p.Method, p.Amount })
            .ToListAsync();

        // A new guest is one whose first ticket anywhere was created in this shift.
        var newGuests = await sold
            .Select(t => t.GuestId)
            .Distinct()
            .CountAsync(g => !db.Tickets.Any(t => t.GuestId == g && t.CreatedAtUtc < shift.OpenedAtUtc));

        var history = await db.Tickets
            .Where(t => t.BranchId == shift.BranchId && t.IsActive && t.Status != TicketStatus.Cancelled && t.CreatedAtUtc <= closedAt)
            .GroupBy(_ => 1)
            .Select(g => new { Tickets = g.Count(), Garments = g.Sum(t => t.Garments.Count), Sales = g.Sum(t => t.Total) })
            .SingleOrDefaultAsync();

        var collectedFromEarlier = earlier.Sum(p => p.Amount);
        return new ShiftReport(
            summary,
            branchName,
            new ShiftSales(
                sales?.Tickets ?? 0, sales?.Garments ?? 0, sales?.Gross ?? 0, sales?.Discounts ?? 0, sales?.Net ?? 0,
                collected, collected - collectedFromEarlier, cancelled, newGuests,
                collectedFromEarlier, earlier.Count, earlier.Select(p => p.TicketId).Distinct().Count(),
                earlier.Where(p => p.Method == PaymentMethod.Cash).Sum(p => p.Amount),
                earlier.Where(p => p.Method == PaymentMethod.Card).Sum(p => p.Amount),
                earlier.Where(p => p.Method is not (PaymentMethod.Cash or PaymentMethod.Card)).Sum(p => p.Amount)),
            new ShiftHistory(history?.Tickets ?? 0, history?.Garments ?? 0, history?.Sales ?? 0));
    }

    /// <summary>Each user sees their own branch; an Admin sees every branch.</summary>
    private static bool CanSee(User actor, Guid branchId) => branchId == actor.BranchId || actor.Role == UserRole.Admin;

    /// <summary>Branch staff only: Marketing does not run the cash drawer.</summary>
    private static async Task<User?> AllowedUserAsync(PosDbContext db, Guid userId)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId);
        return user is { IsActive: true } && user.Role != UserRole.Marketing ? user : null;
    }
}

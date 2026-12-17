using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;

namespace SevenPos.Core.Reports;

/// <summary>
/// The branch "from day 1": its tickets that are not cancelled. Recurring customers have two or more tickets; new
/// customers had their first ticket this (local) month. Days counts from the first ticket's day to today.
/// </summary>
public record DashboardHistory(
    decimal NetSales, int Tickets, int Guests, int Garments, int GarmentsDelivered, int RecurringGuests, int NewGuestsThisMonth,
    decimal Discounts, int TicketsWithPromotion, decimal Collected, int Days)
{
    public int GarmentsActive => Garments - GarmentsDelivered;
    public decimal AverageTicket => Ratio(NetSales, Tickets);
    public decimal GarmentsPerTicket => Ratio(Garments, Tickets);
    public decimal AveragePerGarment => Ratio(NetSales, Garments);
    /// <summary>"Ticket por cliente": what each customer has spent on average.</summary>
    public decimal SalesPerGuest => Ratio(NetSales, Guests);
    /// <summary>The share (0 to 1) of customers with two or more tickets.</summary>
    public decimal Recurrence => Ratio(RecurringGuests, Guests, 4);
    public decimal TicketsPerDay => Ratio(Tickets, Days);

    internal static decimal Ratio(decimal part, int whole, int decimals = 2) => whole == 0 ? 0 : Math.Round(part / whole, decimals);
}

/// <summary>
/// The delivery promise and what is waiting. A ticket kept the promise when it was handed over at or before its promised
/// time (tickets from before promises existed: 48 hours after being received). Active garments are not delivered yet
/// (of tickets not cancelled); late ones belong to tickets past their promise that are not ready yet. Garments to deliver belong to tickets marked Ready.
/// </summary>
public record DashboardPending(
    int DeliveredTickets, int DeliveredOnTime, int GarmentsToDeliver, int GarmentsLate, int GarmentsActive, decimal Receivables)
{
    /// <summary>The share (0 to 1) of delivered tickets that kept the promise.</summary>
    public decimal PromiseRate => DashboardHistory.Ratio(DeliveredOnTime, DeliveredTickets, 4);
}

/// <summary>Today (Mexico City): the tickets received today, and the payments taken today on any of the branch's tickets.</summary>
public record DashboardToday(
    decimal GrossSales, decimal Discounts, decimal NetSales, int Tickets, int Garments, int CancelledTickets, decimal Collected)
{
    public decimal AverageTicket => DashboardHistory.Ratio(NetSales, Tickets);
    public decimal GarmentsPerTicket => DashboardHistory.Ratio(Garments, Tickets);
}

public record DaySales(DateOnly Day, decimal Sales, int Tickets);
public record MethodTotal(PaymentMethod Method, decimal Amount);
public record ServiceGarments(string Service, int Garments);
public record StatusTickets(TicketStatus Status, int Tickets);
public record RecentTicket(Guid TicketId, int Folio, DateTime CreatedAtUtc, string GuestName, int Garments, decimal Total, TicketStatus Status);

/// <summary>Everything the Dashboard page shows for one branch.</summary>
public record DashboardReport(
    Guid BranchId, string BranchName, DashboardHistory History, DashboardPending Pending, DashboardToday Today,
    IReadOnlyList<DaySales> SalesByDay, IReadOnlyList<MethodTotal> PaymentMethods, IReadOnlyList<ServiceGarments> TopServices,
    IReadOnlyList<StatusTickets> TicketStatuses, IReadOnlyList<RecentTicket> LatestTickets);

/// <summary>
/// Navegación › Dashboard: a branch's figures read from its tickets, garments and payments (nothing is stored).
/// Branch staff see their own branch; Admin and Marketing choose any. Rules: docs/features/dashboard.md.
/// </summary>
public class DashboardService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    /// <summary>The promise of tickets from before each one had its own (<see cref="Ticket.PromisedAtUtc"/>).</summary>
    public static readonly TimeSpan Promise = TimeSpan.FromHours(48);
    public const int ChartDays = 14;
    public const int LatestCount = 8;

    /// <summary>
    /// The dashboard of a branch (the user's own when null). Null when the user is inactive or unknown, the branch does
    /// not exist, or branch staff ask for another branch.
    /// </summary>
    public async Task<DashboardReport?> GetAsync(Guid actorUserId, Guid? branchId = null)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == actorUserId);
        if (actor is not { IsActive: true }) return null;
        var id = branchId ?? actor.BranchId;
        if (id != actor.BranchId && actor.Role is not (UserRole.Admin or UserRole.Marketing)) return null;
        var branch = await db.Branches.AsNoTracking().SingleOrDefaultAsync(b => b.Id == id);
        if (branch is null) return null;

        var now = clock.GetUtcNow().UtcDateTime;
        var today = BusinessTime.Today(clock);
        var todayStart = BusinessTime.StartOfDayUtc(today);

        var all = db.Tickets.Where(t => t.BranchId == id && t.IsActive);
        var sold = all.Where(t => t.Status != TicketStatus.Cancelled);
        var garments = db.Garments.Where(g => g.IsActive && sold.Any(t => t.Id == g.TicketId));
        var payments = db.Payments.Where(p => p.IsActive && all.Any(t => t.Id == p.TicketId));

        return new DashboardReport(
            branch.Id, branch.Name,
            await HistoryAsync(sold, garments, payments, today),
            await PendingAsync(sold, garments, now),
            await TodayAsync(all, sold, payments, todayStart),
            await SalesByDayAsync(sold, today),
            await PaymentMethodsAsync(payments),
            await TopServicesAsync(garments),
            await TicketStatusesAsync(all),
            await all
                .OrderByDescending(t => t.CreatedAtUtc).ThenByDescending(t => t.Folio)
                .Take(LatestCount)
                .Select(t => new RecentTicket(t.Id, t.Folio, t.CreatedAtUtc, t.Guest!.FullName, t.Garments.Count, t.Total, t.Status))
                .ToListAsync());
    }

    private static async Task<DashboardHistory> HistoryAsync(
        IQueryable<Ticket> sold, IQueryable<Garment> garments, IQueryable<Payment> payments, DateOnly today)
    {
        var totals = await sold
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Tickets = g.Count(),
                Net = g.Sum(t => t.Total),
                Discounts = g.Sum(t => t.Discounts),
                WithPromotion = g.Count(t => t.DiscountLines.Any()),
                First = g.Min(t => t.CreatedAtUtc),
            })
            .SingleOrDefaultAsync();

        var monthStart = BusinessTime.StartOfDayUtc(new DateOnly(today.Year, today.Month, 1));
        var guests = await sold
            .GroupBy(t => t.GuestId)
            .Select(g => new { Tickets = g.Count(), First = g.Min(t => t.CreatedAtUtc) })
            .ToListAsync();

        return new DashboardHistory(
            totals?.Net ?? 0, totals?.Tickets ?? 0, guests.Count,
            await garments.CountAsync(), await garments.CountAsync(g => g.Status == GarmentStatus.Delivered),
            guests.Count(g => g.Tickets >= 2), guests.Count(g => g.First >= monthStart),
            totals?.Discounts ?? 0, totals?.WithPromotion ?? 0,
            await payments.SumAsync(p => p.Amount),
            totals is null ? 0 : today.DayNumber - BusinessTime.LocalDate(totals.First).DayNumber + 1);
    }

    private static async Task<DashboardPending> PendingAsync(IQueryable<Ticket> sold, IQueryable<Garment> garments, DateTime now)
    {
        var delivered = sold.Where(t => t.Status == TicketStatus.Delivered && t.DeliveredAtUtc != null);
        var active = garments.Where(g => g.Status != GarmentStatus.Delivered);
        return new DashboardPending(
            await delivered.CountAsync(),
            await delivered.CountAsync(t => t.DeliveredAtUtc <= (t.PromisedAtUtc ?? t.CreatedAtUtc.AddHours(Promise.TotalHours))),
            await active.CountAsync(g => sold.Any(t => t.Id == g.TicketId && t.Status == TicketStatus.Ready)),
            await active.CountAsync(g => sold.Any(t => t.Id == g.TicketId && (t.PromisedAtUtc ?? t.CreatedAtUtc.AddHours(Promise.TotalHours)) < now
                && (t.Status == TicketStatus.Received || t.Status == TicketStatus.InProcess))),
            await active.CountAsync(),
            await sold.Where(t => t.BalanceDue > 0).SumAsync(t => t.BalanceDue));
    }

    private static async Task<DashboardToday> TodayAsync(
        IQueryable<Ticket> all, IQueryable<Ticket> sold, IQueryable<Payment> payments, DateTime todayStart)
    {
        var totals = await sold
            .Where(t => t.CreatedAtUtc >= todayStart)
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
        return new DashboardToday(
            totals?.Gross ?? 0, totals?.Discounts ?? 0, totals?.Net ?? 0, totals?.Tickets ?? 0, totals?.Garments ?? 0,
            await all.CountAsync(t => t.Status == TicketStatus.Cancelled && t.CreatedAtUtc >= todayStart),
            await payments.Where(p => p.PaidAtUtc >= todayStart).SumAsync(p => p.Amount));
    }

    /// <summary>The last <see cref="ChartDays"/> local days, oldest first; days without sales are zero.</summary>
    private static async Task<IReadOnlyList<DaySales>> SalesByDayAsync(IQueryable<Ticket> sold, DateOnly today)
    {
        var firstDay = today.AddDays(1 - ChartDays);
        var from = BusinessTime.StartOfDayUtc(firstDay);
        var tickets = await sold.Where(t => t.CreatedAtUtc >= from).Select(t => new { t.CreatedAtUtc, t.Total }).ToListAsync();
        var byDay = tickets.ToLookup(t => BusinessTime.LocalDate(t.CreatedAtUtc));
        return Enumerable.Range(0, ChartDays)
            .Select(i => firstDay.AddDays(i))
            .Select(day => new DaySales(day, byDay[day].Sum(t => t.Total), byDay[day].Count()))
            .ToList();
    }

    /// <summary>Garments per service (Tintorería, Planchado…), the largest first.</summary>
    private static async Task<IReadOnlyList<ServiceGarments>> TopServicesAsync(IQueryable<Garment> garments) =>
        (await garments
            .GroupBy(g => g.Product!.ServiceLine!.Name)
            .Select(g => new { Service = g.Key, Garments = g.Count() })
            .ToListAsync())
        .OrderByDescending(s => s.Garments).ThenBy(s => s.Service)
        .Select(s => new ServiceGarments(s.Service, s.Garments))
        .ToList();

    private static async Task<IReadOnlyList<MethodTotal>> PaymentMethodsAsync(IQueryable<Payment> payments)
    {
        var totals = await payments.GroupBy(p => p.Method).Select(g => new { g.Key, Amount = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(g => g.Key, g => g.Amount);
        return Enum.GetValues<PaymentMethod>().Select(m => new MethodTotal(m, totals.GetValueOrDefault(m))).ToList();
    }

    private static async Task<IReadOnlyList<StatusTickets>> TicketStatusesAsync(IQueryable<Ticket> all)
    {
        var counts = await all.GroupBy(t => t.Status).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count);
        return Enum.GetValues<TicketStatus>().Select(s => new StatusTickets(s, counts.GetValueOrDefault(s))).ToList();
    }
}

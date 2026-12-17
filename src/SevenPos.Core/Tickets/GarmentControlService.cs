using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;
using SevenPos.Core.Organization;

namespace SevenPos.Core.Tickets;

public enum GarmentControlError { NotAllowed, GarmentNotFound, OtherBranch, TicketCancelled, NoStep, StatusChanged }

/// <summary>
/// The result of moving a garment: its status after the change, or the error. On <see cref="GarmentControlError.StatusChanged"/>
/// the status is the one someone else left, so the screen can show it.
/// </summary>
public record GarmentChangeResult(GarmentStatus? Status, GarmentControlError? Error)
{
    public bool Succeeded => Error is null;
}

/// <summary>One row of "Prendas en proceso".</summary>
public record ControlGarment(
    Guid Id, string Code, Guid TicketId, int Folio, string GuestName, string Service, string Product, GarmentStatus Status);

/// <summary>The garments to show (at most <see cref="GarmentControlService.MaxGarments"/>) and the cards, which count the whole branch.</summary>
public record GarmentControlList(IReadOnlyList<ControlGarment> Garments, bool Truncated, int Received, int Washed, int Assembled);

/// <summary>Control prendas: moving each garment through Recepción → Lavado → Armado. Rules: docs/features/garment-control.md.</summary>
public class GarmentControlService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    public const int MaxGarments = 1000;

    /// <summary>The next status with the forward button, or null when there is none from here.</summary>
    public static GarmentStatus? NextOf(GarmentStatus status) => status switch
    {
        GarmentStatus.Dirty => GarmentStatus.Washed,
        GarmentStatus.Washed => GarmentStatus.Assembled,
        _ => null,
    };

    /// <summary>The status ↻ goes back to, or null when there is none from here.</summary>
    public static GarmentStatus? PreviousOf(GarmentStatus status) => status switch
    {
        GarmentStatus.Washed => GarmentStatus.Dirty,
        GarmentStatus.Assembled => GarmentStatus.Washed,
        _ => null,
    };

    /// <summary>
    /// The user's branch garments that are not delivered, from tickets that are not cancelled, newest ticket first.
    /// <paramref name="code"/> filters by label (part of it, any case). Null when the user is not active branch staff.
    /// </summary>
    public async Task<GarmentControlList?> GetAsync(Guid actorUserId, string? code = null)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == actorUserId);
        if (!IsBranchStaff(actor)) return null;

        var inBranch =
            from g in db.Garments
            join t in db.Tickets on g.TicketId equals t.Id
            where t.BranchId == actor!.BranchId && t.IsActive && t.Status != TicketStatus.Cancelled
                && g.IsActive && g.Status != GarmentStatus.Delivered
            select new { Garment = g, Ticket = t };

        var counts = await inBranch
            .GroupBy(x => x.Garment.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count);

        var shown = inBranch;
        if (code?.Trim() is { Length: > 0 } search)
        {
            var pattern = $"%{search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            shown = shown.Where(x => EF.Functions.ILike(x.Garment.Code, pattern));
        }

        var garments = await shown
            .OrderByDescending(x => x.Ticket.CreatedAtUtc).ThenBy(x => x.Garment.Code)
            .Take(MaxGarments + 1)
            .Select(x => new ControlGarment(
                x.Garment.Id, x.Garment.Code, x.Ticket.Id, x.Ticket.Folio, x.Ticket.Guest!.FullName,
                x.Garment.Product!.ServiceLine!.Name, x.Garment.Product.Name, x.Garment.Status))
            .ToListAsync();

        return new GarmentControlList(
            garments.Take(MaxGarments).ToList(), garments.Count > MaxGarments,
            counts.GetValueOrDefault(GarmentStatus.Dirty), counts.GetValueOrDefault(GarmentStatus.Washed),
            counts.GetValueOrDefault(GarmentStatus.Assembled));
    }

    /// <summary>The forward button: Recepción → Lavado, Lavado → Armado. <paramref name="shownStatus"/> is what the screen showed.</summary>
    public Task<GarmentChangeResult> AdvanceAsync(Guid actorUserId, Guid garmentId, GarmentStatus shownStatus) =>
        ChangeAsync(actorUserId, garmentId, shownStatus, stepBack: false);

    /// <summary>↻: Armado → Lavado, Lavado → Recepción. Who may use it is an open question; today, any branch staff.</summary>
    public Task<GarmentChangeResult> StepBackAsync(Guid actorUserId, Guid garmentId, GarmentStatus shownStatus) =>
        ChangeAsync(actorUserId, garmentId, shownStatus, stepBack: true);

    private async Task<GarmentChangeResult> ChangeAsync(Guid actorUserId, Guid garmentId, GarmentStatus shownStatus, bool stepBack)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == actorUserId);
        if (!IsBranchStaff(actor)) return Fail(GarmentControlError.NotAllowed);

        var ticketId = await db.Garments.Where(g => g.Id == garmentId && g.IsActive).Select(g => (Guid?)g.TicketId).SingleOrDefaultAsync();
        if (ticketId is null) return Fail(GarmentControlError.GarmentNotFound);

        await using var transaction = await db.Database.BeginTransactionAsync();
        // Lock the ticket, then the garment (always in this order, like the delivery). Two people moving the
        // same garment run one after the other, so the second one sees the status the first one left and is
        // refused; two garments of one ticket moved at once each see the other's new status, so the ticket's
        // status comes out right.
        var ticket = await db.Tickets.FromSql($"SELECT * FROM tickets WHERE id = {ticketId} FOR UPDATE").SingleAsync();
        var garment = await db.Garments.FromSql($"SELECT * FROM garments WHERE id = {garmentId} FOR UPDATE").SingleAsync();
        if (ticket.BranchId != actor!.BranchId) return Fail(GarmentControlError.OtherBranch);
        if (ticket.Status == TicketStatus.Cancelled) return Fail(GarmentControlError.TicketCancelled);
        if (garment.Status != shownStatus) return new(garment.Status, GarmentControlError.StatusChanged);
        if ((stepBack ? PreviousOf(garment.Status) : NextOf(garment.Status)) is not { } to) return Fail(GarmentControlError.NoStep);

        db.GarmentStatusChanges.Add(new GarmentStatusChange
        {
            GarmentId = garment.Id,
            TicketId = ticket.Id,
            UserId = actor.Id,
            FromStatus = garment.Status,
            ToStatus = to,
            IsStepBack = stepBack,
            ChangedAtUtc = clock.GetUtcNow().UtcDateTime,
        });
        garment.Status = to;
        await db.SaveChangesAsync();
        var statuses = await db.Garments.Where(g => g.TicketId == ticket.Id && g.IsActive).Select(g => g.Status).ToListAsync();
        ticket.Status = TicketStatusOf(statuses);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return new(to, null);
    }

    /// <summary>
    /// A ticket's status from its garments: all in Recepción → Received; all Armado → Ready; any other mix → InProcess.
    /// </summary>
    public static TicketStatus TicketStatusOf(IReadOnlyCollection<GarmentStatus> garments) =>
        garments.All(s => s == GarmentStatus.Dirty) ? TicketStatus.Received
        : garments.All(s => s == GarmentStatus.Assembled) ? TicketStatus.Ready
        : TicketStatus.InProcess;

    private static bool IsBranchStaff(User? user) => user is { IsActive: true } && user.Role != UserRole.Marketing;

    private static GarmentChangeResult Fail(GarmentControlError error) => new(null, error);
}

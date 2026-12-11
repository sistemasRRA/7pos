using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Catalog;
using SevenPos.Core.Data;
using SevenPos.Core.Organization;

namespace SevenPos.Core.Tickets;

/// <summary>
/// Where a garment is in the branch, in three steps: received and not started (Dirty), in process
/// (InTransit, Washed, Ironed) or ready to hand over (Assembled). Delivered garments have left the branch.
/// </summary>
public enum GarmentStage { Received, InProcess, ReadyForPickup }

/// <summary>What the inventory searches by. Dates are the ticket's; ToUtc is exclusive.</summary>
public record InventoryFilter(DateTime? FromUtc = null, DateTime? ToUtc = null, Guid? ServiceLineId = null, GarmentStage? Stage = null);

/// <summary>One line of "Resumen por servicio y prenda": how many garments of a product are at each stage.</summary>
public record InventoryLine(string Service, string Product, int Received, int InProcess, int ReadyForPickup)
{
    public int Total => Received + InProcess + ReadyForPickup;
}

/// <summary>One line of "Detalle por marcador": a garment with its ticket.</summary>
public record InventoryGarment(
    string Code, Guid TicketId, int Folio, DateTime CreatedAtUtc, string GuestName, string Service, string Product, GarmentStatus Status);

/// <summary>The garments in the branch with the cards, the summary and the detail (at most <see cref="GarmentInventoryService.MaxGarments"/>).</summary>
public record GarmentInventory(
    IReadOnlyList<InventoryLine> Lines, IReadOnlyList<InventoryGarment> Garments, bool Truncated,
    int InBranch, int Received, int InProcess, int ReadyForPickup);

/// <summary>What "Prendas entregadas" searches by. Dates are the delivery's; ToUtc is exclusive.</summary>
public record DeliveredFilter(DateTime? FromUtc = null, DateTime? ToUtc = null, Guid? ServiceLineId = null);

/// <summary>One delivered garment: its ticket, when it was handed over, who received it and who handed it over.</summary>
public record DeliveredGarment(
    string Code, Guid TicketId, int Folio, string GuestName, string Service, string Product,
    DateTime DeliveredAtUtc, string ReceivedBy, string DeliveredBy);

/// <summary>The delivered garments (at most <see cref="GarmentInventoryService.MaxGarments"/>) with the cards.</summary>
public record DeliveredGarments(IReadOnlyList<DeliveredGarment> Garments, bool Truncated, int Count, int Tickets);

/// <summary>Inventario de prendas: the garments still in the branch. Rules: docs/features/garment-inventory.md.</summary>
public class GarmentInventoryService(IDbContextFactory<PosDbContext> dbFactory)
{
    public const int MaxGarments = 1000;

    private static readonly GarmentStatus[] ReceivedStatuses = [GarmentStatus.Dirty];
    private static readonly GarmentStatus[] InProcessStatuses = [GarmentStatus.InTransit, GarmentStatus.Washed, GarmentStatus.Ironed];
    private static readonly GarmentStatus[] ReadyStatuses = [GarmentStatus.Assembled];

    public static GarmentStage StageOf(GarmentStatus status) =>
        ReceivedStatuses.Contains(status) ? GarmentStage.Received
        : InProcessStatuses.Contains(status) ? GarmentStage.InProcess
        : ReadyStatuses.Contains(status) ? GarmentStage.ReadyForPickup
        : throw new ArgumentOutOfRangeException(nameof(status), status, "A delivered garment is no longer in the branch.");

    /// <summary>
    /// The garments of the user's branch that are not delivered, from tickets that are not cancelled, matching
    /// <paramref name="filter"/>. Null when the user is not active branch staff.
    /// </summary>
    public async Task<GarmentInventory?> GetAsync(Guid actorUserId, InventoryFilter filter)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == actorUserId);
        if (actor is not { IsActive: true } || actor.Role == UserRole.Marketing) return null;

        var garments =
            from g in db.Garments
            join t in db.Tickets on g.TicketId equals t.Id
            where t.BranchId == actor.BranchId && t.IsActive && t.Status != TicketStatus.Cancelled
                && g.IsActive && g.Status != GarmentStatus.Delivered
            select new { Garment = g, Ticket = t };
        if (filter.FromUtc is { } from) garments = garments.Where(x => x.Ticket.CreatedAtUtc >= from);
        if (filter.ToUtc is { } to) garments = garments.Where(x => x.Ticket.CreatedAtUtc < to);
        if (filter.ServiceLineId is { } line) garments = garments.Where(x => x.Garment.Product!.ServiceLineId == line);
        if (filter.Stage is { } stage)
        {
            var statuses = stage switch
            {
                GarmentStage.Received => ReceivedStatuses,
                GarmentStage.InProcess => InProcessStatuses,
                _ => ReadyStatuses,
            };
            garments = garments.Where(x => statuses.Contains(x.Garment.Status));
        }

        var lines = await garments
            .GroupBy(x => new
            {
                Order = x.Garment.Product!.ServiceLine!.SortOrder,
                Service = x.Garment.Product.ServiceLine.Name,
                Product = x.Garment.Product.Name,
            })
            .OrderBy(g => g.Key.Order).ThenBy(g => g.Key.Service).ThenBy(g => g.Key.Product)
            .Select(g => new InventoryLine(
                g.Key.Service,
                g.Key.Product,
                g.Count(x => ReceivedStatuses.Contains(x.Garment.Status)),
                g.Count(x => InProcessStatuses.Contains(x.Garment.Status)),
                g.Count(x => ReadyStatuses.Contains(x.Garment.Status))))
            .ToListAsync();

        var detail = await garments
            .OrderByDescending(x => x.Ticket.CreatedAtUtc).ThenBy(x => x.Garment.Code)
            .Take(MaxGarments + 1)
            .Select(x => new InventoryGarment(
                x.Garment.Code, x.Ticket.Id, x.Ticket.Folio, x.Ticket.CreatedAtUtc, x.Ticket.Guest!.FullName,
                x.Garment.Product!.ServiceLine!.Name, x.Garment.Product.Name, x.Garment.Status))
            .ToListAsync();

        return new GarmentInventory(
            lines, detail.Take(MaxGarments).ToList(), detail.Count > MaxGarments,
            lines.Sum(l => l.Total), lines.Sum(l => l.Received), lines.Sum(l => l.InProcess), lines.Sum(l => l.ReadyForPickup));
    }

    /// <summary>
    /// Prendas entregadas: the garments of the user's branch handed over with Confirmar entrega, matching
    /// <paramref name="filter"/>, newest delivery first. Null when the user is not active branch staff.
    /// </summary>
    public async Task<DeliveredGarments?> GetDeliveredAsync(Guid actorUserId, DeliveredFilter filter)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == actorUserId);
        if (actor is not { IsActive: true } || actor.Role == UserRole.Marketing) return null;

        var garments =
            from g in db.Garments
            join t in db.Tickets on g.TicketId equals t.Id
            join u in db.Users on t.DeliveredByUserId equals u.Id
            where t.BranchId == actor.BranchId && t.IsActive && t.Status == TicketStatus.Delivered
                && g.IsActive && g.Status == GarmentStatus.Delivered
            select new { Garment = g, Ticket = t, DeliveredBy = u.Name, DeliveredAt = t.DeliveredAtUtc!.Value };
        if (filter.FromUtc is { } from) garments = garments.Where(x => x.DeliveredAt >= from);
        if (filter.ToUtc is { } to) garments = garments.Where(x => x.DeliveredAt < to);
        if (filter.ServiceLineId is { } line) garments = garments.Where(x => x.Garment.Product!.ServiceLineId == line);

        var totals = await garments
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Tickets = g.Select(x => x.Ticket.Id).Distinct().Count() })
            .SingleOrDefaultAsync();
        var rows = await garments
            .OrderByDescending(x => x.DeliveredAt).ThenByDescending(x => x.Ticket.Folio).ThenBy(x => x.Garment.Code)
            .Take(MaxGarments + 1)
            .Select(x => new DeliveredGarment(
                x.Garment.Code, x.Ticket.Id, x.Ticket.Folio, x.Ticket.Guest!.FullName,
                x.Garment.Product!.ServiceLine!.Name, x.Garment.Product.Name,
                x.DeliveredAt, x.Ticket.ReceivedBy ?? "", x.DeliveredBy))
            .ToListAsync();

        return new DeliveredGarments(rows.Take(MaxGarments).ToList(), rows.Count > MaxGarments, totals?.Count ?? 0, totals?.Tickets ?? 0);
    }

    /// <summary>The service lines for the "Servicio" filter, in their order.</summary>
    public async Task<List<ServiceLine>> ServiceLinesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.ServiceLines.Where(s => s.IsActive).OrderBy(s => s.SortOrder).ThenBy(s => s.Name).AsNoTracking().ToListAsync();
    }
}

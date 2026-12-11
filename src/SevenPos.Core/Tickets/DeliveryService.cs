using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;
using SevenPos.Core.Organization;

namespace SevenPos.Core.Tickets;

public enum DeliveryError
{
    NotAllowed, TicketNotFound, OtherBranch, TicketCancelled, AlreadyDelivered, BalanceDue, NotReady,
    ReceiverRequired, ReceiverTooLong,
}

public record DeliveryResult(DeliveryError? Error)
{
    public bool Succeeded => Error is null;
}

/// <summary>Confirmar entrega: handing a ready, paid ticket over to the customer. Rules: docs/features/deliveries.md.</summary>
public class DeliveryService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    public const int MaxReceiverLength = 200;

    /// <summary>
    /// Marks the ticket and every garment as delivered, with who received it. The ticket must be the user's branch,
    /// paid, and have every garment in Armado.
    /// </summary>
    public async Task<DeliveryResult> DeliverAsync(Guid actorUserId, Guid ticketId, string receivedBy)
    {
        var receiver = receivedBy.Trim();
        if (receiver.Length == 0) return new(DeliveryError.ReceiverRequired);
        if (receiver.Length > MaxReceiverLength) return new(DeliveryError.ReceiverTooLong);

        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == actorUserId);
        if (actor is not { IsActive: true } || actor.Role == UserRole.Marketing) return new(DeliveryError.NotAllowed);

        await using var transaction = await db.Database.BeginTransactionAsync();
        // Lock the ticket: two people confirming at once deliver it once, and a payment or a garment change
        // (which lock the ticket too) waits until the delivery is saved.
        var ticket = await db.Tickets.FromSql($"SELECT * FROM tickets WHERE id = {ticketId} FOR UPDATE").SingleOrDefaultAsync();
        if (ticket is not { IsActive: true }) return new(DeliveryError.TicketNotFound);
        if (ticket.BranchId != actor.BranchId) return new(DeliveryError.OtherBranch);
        if (ticket.Status == TicketStatus.Cancelled) return new(DeliveryError.TicketCancelled);
        if (ticket.Status == TicketStatus.Delivered) return new(DeliveryError.AlreadyDelivered);
        if (ticket.BalanceDue > 0) return new(DeliveryError.BalanceDue);

        var garments = await db.Garments.Where(g => g.TicketId == ticket.Id && g.IsActive).ToListAsync();
        if (garments.Count == 0 || garments.Any(g => g.Status != GarmentStatus.Assembled)) return new(DeliveryError.NotReady);

        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var garment in garments)
        {
            db.GarmentStatusChanges.Add(new GarmentStatusChange
            {
                GarmentId = garment.Id,
                TicketId = ticket.Id,
                UserId = actor.Id,
                FromStatus = garment.Status,
                ToStatus = GarmentStatus.Delivered,
                ChangedAtUtc = now,
            });
            garment.Status = GarmentStatus.Delivered;
        }
        ticket.Status = TicketStatus.Delivered;
        ticket.DeliveredAtUtc = now;
        ticket.DeliveredByUserId = actor.Id;
        ticket.ReceivedBy = receiver;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return new(null);
    }
}

namespace SevenPos.Core.Tickets;

/// <summary>
/// One change of a garment's status in Control prendas: who moved it, when, and from which status to which.
/// The garment's current status is on <see cref="Garment.Status"/>; these rows are its history. The customer comes
/// from the ticket. Rules: docs/features/garment-control.md.
/// </summary>
public class GarmentStatusChange : SyncEntity
{
    public Guid GarmentId { get; set; }
    public Guid TicketId { get; set; }
    public Guid UserId { get; set; }
    public GarmentStatus FromStatus { get; set; }
    public GarmentStatus ToStatus { get; set; }
    /// <summary>True for ↻ (back one step), to tell a correction from normal progress.</summary>
    public bool IsStepBack { get; set; }
    public DateTime ChangedAtUtc { get; set; }
}

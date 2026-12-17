namespace SevenPos.Core.Settings;

/// <summary>
/// A contract printed on the tickets of a branch that include one of its services, for example
/// "Contrato de Lavandería" for Lavandería a Granel. In a branch, a service belongs to at most one active contract.
/// Deleting a contract deactivates it. Rules: docs/features/config-caja.md.
/// </summary>
public class Contract : SyncEntity
{
    public Guid BranchId { get; set; }
    public Branch? Branch { get; set; }
    public required string Title { get; set; }
    /// <summary>The text printed on the ticket; line breaks are kept.</summary>
    public required string Body { get; set; }
    public List<ContractServiceLine> Services { get; set; } = [];
}

/// <summary>Servicios aplicables: a service whose tickets print the contract.</summary>
public class ContractServiceLine : SyncEntity
{
    public Guid ContractId { get; set; }
    public Contract? Contract { get; set; }
    public Guid ServiceLineId { get; set; }
    public ServiceLine? ServiceLine { get; set; }
}

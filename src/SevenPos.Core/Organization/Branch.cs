namespace SevenPos.Core.Organization;

/// <summary>Doc: Sucursal.</summary>
public class Branch : SyncEntity
{
    public required string Name { get; set; }
    /// <summary>Short unique code printed on garment labels, e.g. "DEMO" in DEMO-20261126-000001-01.</summary>
    public required string Code { get; set; }
    /// <summary>Up to 5 comma-separated emails for shift/alert reports.</summary>
    public string? AlertEmails { get; set; }

    public string? Address { get; set; }
    public string? Phone { get; set; }
    /// <summary>The branch's own email (Correo de la sucursal), lower case.</summary>
    public string? Email { get; set; }

    /// <summary>
    /// Doc: Matriz_Precios_ID, now per service (ADR 0020): the services this branch offers, each with the
    /// price list it sells from. A branch without services sells nothing.
    /// </summary>
    public List<BranchServiceLine> Services { get; set; } = [];
}

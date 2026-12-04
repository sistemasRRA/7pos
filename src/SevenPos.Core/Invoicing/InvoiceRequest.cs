namespace SevenPos.Core.Invoicing;

/// <summary>
/// A customer's request for an invoice (factura, CFDI) of a ticket. 7Pos records the request;
/// accounting issues the CFDI. One request per ticket, only once it is paid in full, so the
/// SAT método de pago is always PUE (pago en una sola exhibición). Rules: docs/features/invoicing.md.
/// </summary>
public class InvoiceRequest : SyncEntity
{
    public Guid TicketId { get; set; }
    public Ticket? Ticket { get; set; }
    /// <summary>The ticket's guest, so the next request of the same guest starts with this data.</summary>
    public Guid GuestId { get; set; }
    public Guid RequestedByUserId { get; set; }
    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>12 characters (company) or 13 (person), uppercase.</summary>
    public required string Rfc { get; set; }
    /// <summary>Código postal fiscal: 5 digits.</summary>
    public required string PostalCode { get; set; }
    /// <summary>Razón social / nombre fiscal, exactly as on the customer's tax certificate, uppercase.</summary>
    public required string LegalName { get; set; }
    /// <summary>SAT régimen fiscal code, e.g. "612". See <see cref="CfdiCatalog.TaxRegimes"/>.</summary>
    public required string TaxRegime { get; set; }
    /// <summary>SAT uso CFDI code, e.g. "G03". See <see cref="CfdiCatalog.CfdiUses"/>.</summary>
    public required string CfdiUse { get; set; }
    public required string Email { get; set; }
}

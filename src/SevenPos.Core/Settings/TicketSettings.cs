namespace SevenPos.Core.Settings;

/// <summary>The ticket printer models a branch can use; the reference shows only this one (client question 4).</summary>
public enum TicketPrinterProfile
{
    /// <summary>"EPSON TM-T20 / ticket 80 mm": ESC/POS, 42 columns, with the logo.</summary>
    EpsonTmT20,
}

/// <summary>The garment label (marcador) printer models; the reference shows only this one.</summary>
public enum LabelPrinterProfile
{
    /// <summary>"Xprinter XP-T453B / etiquetas TSPL": TSPL, 100 × 25 mm labels.</summary>
    XprinterXpT453B,
}

/// <summary>
/// Config. Caja › Configuración Ticket for one branch: what the printed ticket says and which printers print it.
/// The row is created the first time an Admin saves something; until then the defaults apply.
/// Rules: docs/features/config-caja.md.
/// </summary>
public class TicketSettings : SyncEntity
{
    public Guid BranchId { get; set; }
    public Branch? Branch { get; set; }

    /// <summary>Nombre, printed at the top of the ticket.</summary>
    public required string BusinessName { get; set; }
    /// <summary>The branch's RFC, upper case without spaces; optional.</summary>
    public string? Rfc { get; set; }
    /// <summary>Pie de Ticket, the last line of the ticket; optional.</summary>
    public string? Footer { get; set; }

    /// <summary>A PNG or JPEG of at most 256 KB, printed at the top of the ticket.</summary>
    public byte[]? Logo { get; set; }
    /// <summary>"image/png" or "image/jpeg", set with <see cref="Logo"/>.</summary>
    public string? LogoContentType { get; set; }

    public TicketPrinterProfile TicketPrinter { get; set; }
    /// <summary>Nombre QZ ticket: the printer's name as installed on the branch's computer.</summary>
    public string? TicketPrinterName { get; set; }
    public LabelPrinterProfile LabelPrinter { get; set; }
    /// <summary>Nombre QZ marcador.</summary>
    public string? LabelPrinterName { get; set; }

    /// <summary>Imprimir marcadores por prenda: one label per garment with the customer, folio and service.</summary>
    public bool PrintGarmentLabels { get; set; }
}

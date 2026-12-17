using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SevenPos.Core.Data;

namespace SevenPos.Core.Invoicing;

public enum InvoiceError
{
    NotAllowed, TicketNotFound, OtherBranch, TicketCancelled, NotFullyPaid, AlreadyRequested,
    InvalidRfc, InvalidPostalCode, InvalidLegalName, InvalidTaxRegime, InvalidCfdiUse, InvalidEmail,
}

/// <summary>What the customer gives for their invoice, as typed (the service cleans it).</summary>
public record InvoiceData(string Rfc, string PostalCode, string LegalName, string TaxRegime, string CfdiUse, string Email);

public record InvoiceRequestResult(InvoiceRequest? Request, InvoiceError? Error);

/// <summary>Records invoice requests (facturas) for accounting. Rules: docs/features/invoicing.md.</summary>
public partial class InvoiceService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    public const int MaxLegalNameLength = 300;

    /// <summary>
    /// 3 letters (company) or 4 (person), the date YYMMDD, and a 3-character homoclave.
    /// &amp; and Ñ appear in real RFCs.
    /// </summary>
    [GeneratedRegex(@"^[A-ZÑ&]{3,4}\d{2}(0[1-9]|1[0-2])(0[1-9]|[12]\d|3[01])[A-Z\d]{3}$")]
    private static partial Regex RfcPattern();

    [GeneratedRegex(@"^\d{5}$")]
    private static partial Regex PostalCodePattern();

    [GeneratedRegex(@"^[^@\s,]+@[^@\s,]+\.[^@\s,]+$")]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"[\s-]")]
    private static partial Regex RfcSeparators();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>An RFC as typed, without spaces or dashes and upper case: " sec-861203 ab1 " → "SEC861203AB1".</summary>
    public static string NormalizeRfc(string? rfc) => RfcSeparators().Replace(rfc ?? "", "").ToUpperInvariant();

    /// <summary>A normalized RFC with the shape the SAT gives (see <see cref="RfcPattern"/>).</summary>
    public static bool IsValidRfc(string rfc) => RfcPattern().IsMatch(rfc);

    /// <summary>
    /// Records the invoice request of a ticket. Only when the ticket is paid in full: the customer
    /// asks at the moment they pay everything, or any time after.
    /// </summary>
    public async Task<InvoiceRequestResult> RequestAsync(Guid actorUserId, Guid ticketId, InvoiceData data)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == actorUserId);
        if (actor is not { IsActive: true } || actor.Role == UserRole.Marketing) return Fail(InvoiceError.NotAllowed);

        var ticket = await db.Tickets.AsNoTracking().SingleOrDefaultAsync(t => t.Id == ticketId && t.IsActive);
        if (ticket is null) return Fail(InvoiceError.TicketNotFound);
        if (ticket.BranchId != actor.BranchId) return Fail(InvoiceError.OtherBranch);
        if (ticket.Status == TicketStatus.Cancelled) return Fail(InvoiceError.TicketCancelled);
        if (ticket.BalanceDue > 0) return Fail(InvoiceError.NotFullyPaid);

        if (Clean(data, out var clean) is { } invalid) return Fail(invalid);
        if (await db.InvoiceRequests.AnyAsync(r => r.TicketId == ticketId)) return Fail(InvoiceError.AlreadyRequested);

        var now = clock.GetUtcNow().UtcDateTime;
        var request = new InvoiceRequest
        {
            TicketId = ticket.Id,
            GuestId = ticket.GuestId,
            RequestedByUserId = actor.Id,
            RequestedAtUtc = now,
            Rfc = clean.Rfc,
            PostalCode = clean.PostalCode,
            LegalName = clean.LegalName,
            TaxRegime = clean.TaxRegime,
            CfdiUse = clean.CfdiUse,
            Email = clean.Email,
        };
        db.InvoiceRequests.Add(request);
        db.AuditLogs.Add(new AuditLog
        {
            UserId = actor.Id,
            BranchId = actor.BranchId,
            Action = "INVOICE_REQUESTED",
            NewValue = JsonSerializer.Serialize(new
            {
                ticketId = ticket.Id, folio = ticket.Folio, rfc = request.Rfc, legalName = request.LegalName, total = ticket.Total,
            }),
            CreatedAtUtc = now,
        });
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another terminal requested it between our check and our insert (ix_invoice_requests_ticket_id).
            return Fail(InvoiceError.AlreadyRequested);
        }
        return new(request, null);
    }

    public async Task<InvoiceRequest?> GetForTicketAsync(Guid ticketId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.InvoiceRequests.AsNoTracking().SingleOrDefaultAsync(r => r.TicketId == ticketId && r.IsActive);
    }

    /// <summary>The guest's most recent fiscal data, to fill the form; null if they never asked for an invoice.</summary>
    public async Task<InvoiceData?> GetLastDataAsync(Guid guestId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.InvoiceRequests
            .Where(r => r.GuestId == guestId && r.IsActive)
            .OrderByDescending(r => r.RequestedAtUtc)
            .Select(r => new InvoiceData(r.Rfc, r.PostalCode, r.LegalName, r.TaxRegime, r.CfdiUse, r.Email))
            .FirstOrDefaultAsync();
    }

    /// <summary>
    /// Normalizes what was typed (RFC without spaces or dashes and uppercase, single spaces,
    /// legal name uppercase as on the tax certificate) and checks it. Returns the first problem.
    /// </summary>
    private static InvoiceError? Clean(InvoiceData data, out InvoiceData clean)
    {
        clean = new InvoiceData(
            NormalizeRfc(data.Rfc),
            (data.PostalCode ?? "").Trim(),
            Spaces().Replace(data.LegalName ?? "", " ").Trim().ToUpperInvariant(),
            (data.TaxRegime ?? "").Trim(),
            (data.CfdiUse ?? "").Trim().ToUpperInvariant(),
            (data.Email ?? "").Trim());

        if (!RfcPattern().IsMatch(clean.Rfc)) return InvoiceError.InvalidRfc;
        if (!PostalCodePattern().IsMatch(clean.PostalCode)) return InvoiceError.InvalidPostalCode;
        if (clean.LegalName.Length is 0 or > MaxLegalNameLength) return InvoiceError.InvalidLegalName;
        if (!CfdiCatalog.TaxRegimes.ContainsKey(clean.TaxRegime)) return InvoiceError.InvalidTaxRegime;
        if (!CfdiCatalog.CfdiUses.ContainsKey(clean.CfdiUse)) return InvoiceError.InvalidCfdiUse;
        if (clean.Email.Length > 254 || !EmailPattern().IsMatch(clean.Email)) return InvoiceError.InvalidEmail;
        return null;
    }

    private static InvoiceRequestResult Fail(InvoiceError error) => new(null, error);
}

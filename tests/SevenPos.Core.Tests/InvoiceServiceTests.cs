using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using SevenPos.Core.Guests;
using SevenPos.Core.Invoicing;
using SevenPos.Core.Organization;
using SevenPos.Core.Tickets;

namespace SevenPos.Core.Tests;

/// <summary>One test per rule in docs/features/invoicing.md.</summary>
public class InvoiceServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 4, 18, 0, 0, TimeSpan.Zero));
    private readonly InvoiceService _invoices;

    private readonly Branch _branch = new() { Name = "Centro", Code = "CEN" };
    private readonly Branch _otherBranch = new() { Name = "Norte", Code = "NTE" };
    private readonly User _cashier, _otherBranchCashier, _marketing, _inactive;
    private readonly Guest _guest = new() { Phone = "5512345678", FullName = "Ana López" };

    private static readonly InvoiceData Valid = new("LOAA800101AB1", "03100", "ANA LÓPEZ ARIAS", "612", "G03", "ana@correo.mx");

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public InvoiceServiceTests()
    {
        _invoices = new InvoiceService(_database, _clock);
        _cashier = NewUser("Carla", UserRole.Cashier, _branch);
        _otherBranchCashier = NewUser("Nora", UserRole.Cashier, _otherBranch);
        _marketing = NewUser("Mónica", UserRole.Marketing, _branch);
        _inactive = NewUser("Ida", UserRole.Cashier, _branch);
        _inactive.IsActive = false;

        using var db = _database.CreateDbContext();
        db.Branches.AddRange(_branch, _otherBranch);
        db.Users.AddRange(_cashier, _otherBranchCashier, _marketing, _inactive);
        db.Guests.Add(_guest);
        db.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    private static User NewUser(string name, UserRole role, Branch branch) =>
        new() { Name = name, PinHash = "x", Role = role, BranchId = branch.Id };

    /// <summary>A ticket of the branch, paid in full unless a balance is given.</summary>
    private Ticket AddTicket(decimal total = 300, decimal balanceDue = 0, TicketStatus status = TicketStatus.Received)
    {
        using var db = _database.CreateDbContext();
        var folio = db.Tickets.Count() + 1;
        var ticket = new Ticket
        {
            Folio = folio, PublicOrderId = $"ORD{folio:D5}", BranchId = _branch.Id, GuestId = _guest.Id,
            CashierId = _cashier.Id, Subtotal = total, Total = total, BalanceDue = balanceDue, Status = status,
        };
        db.Tickets.Add(ticket);
        db.SaveChanges();
        return ticket;
    }

    // ---------- Requesting ----------

    [Fact]
    public async Task Request_RecordsTheFiscalData_WhoAskedAndWhen()
    {
        var ticket = AddTicket();

        var result = await _invoices.RequestAsync(_cashier.Id, ticket.Id, Valid);

        Assert.Null(result.Error);
        await using var db = _database.CreateDbContext();
        var saved = await db.InvoiceRequests.SingleAsync();
        Assert.Equal(ticket.Id, saved.TicketId);
        Assert.Equal(_guest.Id, saved.GuestId);
        Assert.Equal(_cashier.Id, saved.RequestedByUserId);
        Assert.Equal(Now, saved.RequestedAtUtc);
        Assert.Equal(("LOAA800101AB1", "03100", "ANA LÓPEZ ARIAS", "612", "G03", "ana@correo.mx"),
            (saved.Rfc, saved.PostalCode, saved.LegalName, saved.TaxRegime, saved.CfdiUse, saved.Email));
    }

    [Fact]
    public async Task Request_IsOnlyForAFullyPaidTicket()
    {
        var partly = AddTicket(total: 300, balanceDue: 100);
        var unpaid = AddTicket(total: 300, balanceDue: 300);
        var paid = AddTicket(total: 300, balanceDue: 0);

        Assert.Equal(InvoiceError.NotFullyPaid, (await _invoices.RequestAsync(_cashier.Id, partly.Id, Valid)).Error);
        Assert.Equal(InvoiceError.NotFullyPaid, (await _invoices.RequestAsync(_cashier.Id, unpaid.Id, Valid)).Error);
        Assert.Null((await _invoices.RequestAsync(_cashier.Id, paid.Id, Valid)).Error);
    }

    [Fact]
    public async Task Request_CleansTheData()
    {
        var ticket = AddTicket();

        var result = await _invoices.RequestAsync(_cashier.Id, ticket.Id,
            new InvoiceData(" loaa-800101 ab1 ", " 03100 ", "  ana   lópez arias ", "612", "g03", " Ana@Correo.MX "));

        var saved = result.Request!;
        Assert.Equal("LOAA800101AB1", saved.Rfc);
        Assert.Equal("03100", saved.PostalCode);
        Assert.Equal("ANA LÓPEZ ARIAS", saved.LegalName);
        Assert.Equal("G03", saved.CfdiUse);
        Assert.Equal("Ana@Correo.MX", saved.Email);
    }

    [Fact]
    public async Task Request_IsAudited()
    {
        var ticket = AddTicket();

        await _invoices.RequestAsync(_cashier.Id, ticket.Id, Valid);

        await using var db = _database.CreateDbContext();
        var log = await db.AuditLogs.SingleAsync(l => l.Action == "INVOICE_REQUESTED");
        Assert.Equal(_cashier.Id, log.UserId);
        Assert.Contains("LOAA800101AB1", log.NewValue);
    }

    [Fact]
    public async Task Request_OnlyOncePerTicket()
    {
        var ticket = AddTicket();
        await _invoices.RequestAsync(_cashier.Id, ticket.Id, Valid);

        var second = await _invoices.RequestAsync(_cashier.Id, ticket.Id, Valid with { Email = "otro@correo.mx" });

        Assert.Equal(InvoiceError.AlreadyRequested, second.Error);
        await using var db = _database.CreateDbContext();
        Assert.Equal("ana@correo.mx", (await db.InvoiceRequests.SingleAsync()).Email);
    }

    [Fact]
    public async Task Database_RefusesASecondRequestForTheSameTicket()
    {
        // The service checks first; this index stops two terminals that pass the check at the same moment.
        var ticket = AddTicket();
        await using var db = _database.CreateDbContext();
        InvoiceRequest NewRequest() => new()
        {
            TicketId = ticket.Id, GuestId = _guest.Id, RequestedByUserId = _cashier.Id, Rfc = Valid.Rfc, PostalCode = Valid.PostalCode,
            LegalName = Valid.LegalName, TaxRegime = Valid.TaxRegime, CfdiUse = Valid.CfdiUse, Email = Valid.Email,
        };
        db.InvoiceRequests.AddRange(NewRequest(), NewRequest());

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    // ---------- Fiscal data ----------

    [Theory]
    [InlineData("LOAA800101AB1")]      // person: 4 letters + date + 3
    [InlineData("ABC800101AB1")]       // company: 3 letters + date + 3
    [InlineData("&ÑA800101AB1")]       // & and Ñ are allowed in the letters
    [InlineData("XAXX010101000")]      // generic RFC (público en general)
    public async Task Rfc_Valid(string rfc)
    {
        var result = await _invoices.RequestAsync(_cashier.Id, AddTicket().Id, Valid with { Rfc = rfc });
        Assert.Null(result.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("LOAA800101")]         // no homoclave
    [InlineData("LOAA801301AB1")]      // month 13
    [InlineData("LOAA800132AB1")]      // day 32
    [InlineData("LO1A800101AB1")]      // a digit in the letters
    [InlineData("LOAAA800101AB1")]     // 5 letters
    public async Task Rfc_Invalid(string rfc)
    {
        var result = await _invoices.RequestAsync(_cashier.Id, AddTicket().Id, Valid with { Rfc = rfc });
        Assert.Equal(InvoiceError.InvalidRfc, result.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("3100")]
    [InlineData("031000")]
    [InlineData("0310A")]
    public async Task PostalCode_IsFiveDigits(string postalCode)
    {
        var result = await _invoices.RequestAsync(_cashier.Id, AddTicket().Id, Valid with { PostalCode = postalCode });
        Assert.Equal(InvoiceError.InvalidPostalCode, result.Error);
    }

    [Fact]
    public async Task LegalName_IsRequired_UpTo300Characters()
    {
        Assert.Equal(InvoiceError.InvalidLegalName,
            (await _invoices.RequestAsync(_cashier.Id, AddTicket().Id, Valid with { LegalName = "   " })).Error);
        Assert.Equal(InvoiceError.InvalidLegalName,
            (await _invoices.RequestAsync(_cashier.Id, AddTicket().Id, Valid with { LegalName = new string('A', 301) })).Error);
    }

    [Fact]
    public async Task TaxRegime_AndCfdiUse_ComeFromTheSatCatalogs()
    {
        Assert.Equal(InvoiceError.InvalidTaxRegime,
            (await _invoices.RequestAsync(_cashier.Id, AddTicket().Id, Valid with { TaxRegime = "999" })).Error);
        Assert.Equal(InvoiceError.InvalidCfdiUse,
            (await _invoices.RequestAsync(_cashier.Id, AddTicket().Id, Valid with { CfdiUse = "D01" })).Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ana")]
    [InlineData("ana@correo")]
    [InlineData("ana@@correo.mx")]
    [InlineData("ana@correo.mx, beto@correo.mx")]
    public async Task Email_IsOneValidAddress(string email)
    {
        var result = await _invoices.RequestAsync(_cashier.Id, AddTicket().Id, Valid with { Email = email });
        Assert.Equal(InvoiceError.InvalidEmail, result.Error);
    }

    // ---------- Who and which ticket ----------

    [Fact]
    public async Task Request_IsForActiveBranchStaff()
    {
        var ticket = AddTicket();

        Assert.Equal(InvoiceError.NotAllowed, (await _invoices.RequestAsync(_marketing.Id, ticket.Id, Valid)).Error);
        Assert.Equal(InvoiceError.NotAllowed, (await _invoices.RequestAsync(_inactive.Id, ticket.Id, Valid)).Error);
        Assert.Equal(InvoiceError.NotAllowed, (await _invoices.RequestAsync(Guid.NewGuid(), ticket.Id, Valid)).Error);
    }

    [Fact]
    public async Task Request_RefusesOtherBranches_CancelledAndMissingTickets()
    {
        Assert.Equal(InvoiceError.OtherBranch, (await _invoices.RequestAsync(_otherBranchCashier.Id, AddTicket().Id, Valid)).Error);
        Assert.Equal(InvoiceError.TicketCancelled,
            (await _invoices.RequestAsync(_cashier.Id, AddTicket(status: TicketStatus.Cancelled).Id, Valid)).Error);
        Assert.Equal(InvoiceError.TicketNotFound, (await _invoices.RequestAsync(_cashier.Id, Guid.NewGuid(), Valid)).Error);
    }

    // ---------- Reading ----------

    [Fact]
    public async Task GetForTicket_ReturnsTheRequest_OrNull()
    {
        var requested = AddTicket();
        await _invoices.RequestAsync(_cashier.Id, requested.Id, Valid);

        Assert.Equal("LOAA800101AB1", (await _invoices.GetForTicketAsync(requested.Id))!.Rfc);
        Assert.Null(await _invoices.GetForTicketAsync(AddTicket().Id));
    }

    [Fact]
    public async Task LastDataOfTheGuest_FillsTheNextForm()
    {
        Assert.Null(await _invoices.GetLastDataAsync(_guest.Id));
        await _invoices.RequestAsync(_cashier.Id, AddTicket().Id, Valid);
        _clock.Advance(TimeSpan.FromDays(3));
        await _invoices.RequestAsync(_cashier.Id, AddTicket().Id, Valid with { PostalCode = "06600", Email = "nuevo@correo.mx" });

        var last = await _invoices.GetLastDataAsync(_guest.Id);

        Assert.Equal(Valid with { PostalCode = "06600", Email = "nuevo@correo.mx" }, last);
    }
}

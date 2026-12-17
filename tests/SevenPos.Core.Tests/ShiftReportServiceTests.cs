using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using SevenPos.Core.Cash;
using SevenPos.Core.Catalog;
using SevenPos.Core.Guests;
using SevenPos.Core.Organization;
using SevenPos.Core.Tickets;

namespace SevenPos.Core.Tests;

/// <summary>One test per rule in docs/features/shift-closures.md: the closures history, the Corte Z report and the Corte X.</summary>
public class ShiftReportServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 4, 18, 0, 0, TimeSpan.Zero));
    private readonly ShiftReportService _reports;

    private readonly Branch _branch = new() { Name = "Leones", Code = "LEO" };
    private readonly Branch _otherBranch = new() { Name = "Norte", Code = "NTE" };
    private readonly ServiceLine _line = new() { Name = "Tintorería" };
    private readonly Category _category = new() { Name = "Prendas" };
    private readonly Product _shirt;
    private readonly User _cashier, _manager, _admin, _otherBranchCashier, _marketing, _inactive;
    private readonly Guest _ana = new() { Phone = "5512345678", FullName = "Ana López" };
    private readonly Guest _beto = new() { Phone = "5587654321", FullName = "Beto Ruiz" };

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public ShiftReportServiceTests()
    {
        _reports = new ShiftReportService(_database, new ShiftService(_database, _clock), _clock);
        _shirt = new Product { Name = "CAMISA", ServiceLineId = _line.Id, CategoryId = _category.Id };
        _cashier = NewUser("Carla", UserRole.Cashier, _branch);
        _manager = NewUser("Gema", UserRole.Manager, _branch);
        _admin = NewUser("Ana", UserRole.Admin, _branch);
        _otherBranchCashier = NewUser("Nora", UserRole.Cashier, _otherBranch);
        _marketing = NewUser("Mónica", UserRole.Marketing, _branch);
        _inactive = NewUser("Ida", UserRole.Cashier, _branch);
        _inactive.IsActive = false;

        using var db = _database.CreateDbContext();
        db.Branches.AddRange(_branch, _otherBranch);
        db.ServiceLines.Add(_line);
        db.Categories.Add(_category);
        db.Products.Add(_shirt);
        db.Users.AddRange(_cashier, _manager, _admin, _otherBranchCashier, _marketing, _inactive);
        db.Guests.AddRange(_ana, _beto);
        db.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    private static User NewUser(string name, UserRole role, Branch branch) =>
        new() { Name = name, PinHash = "x", Role = role, BranchId = branch.Id };

    /// <summary>Inserts a shift directly. Closed when closedAtUtc is given, with that count and difference.</summary>
    private Shift AddShift(DateTime openedAtUtc, DateTime? closedAtUtc, decimal openingCash = 500, decimal difference = 0, Branch? branch = null,
        decimal? cardDifference = null)
    {
        using var db = _database.CreateDbContext();
        var shift = new Shift
        {
            BranchId = (branch ?? _branch).Id, UserId = _cashier.Id, OpeningCash = openingCash, OpenedAtUtc = openedAtUtc,
            ClosedAtUtc = closedAtUtc, ClosedByUserId = closedAtUtc is null ? null : _manager.Id,
            CountedCash = closedAtUtc is null ? null : openingCash + difference, CashDifference = closedAtUtc is null ? null : difference,
            CardDifference = closedAtUtc is null ? null : cardDifference,
        };
        db.Shifts.Add(shift);
        db.SaveChanges();
        return shift;
    }

    /// <summary>Inserts a ticket directly with its garments; BalanceDue is the total until payments are added.</summary>
    private Ticket AddTicket(Shift? shift, DateTime createdAtUtc, decimal subtotal, decimal discounts = 0, int garments = 1,
        Guest? guest = null, TicketStatus status = TicketStatus.Received, Branch? branch = null)
    {
        using var db = _database.CreateDbContext();
        var folio = db.Tickets.Count() + 1;
        var ticket = new Ticket
        {
            Folio = folio, PublicOrderId = $"ORD{folio:D5}", BranchId = (branch ?? _branch).Id, GuestId = (guest ?? _ana).Id,
            CashierId = _cashier.Id, ShiftId = shift?.Id, CreatedAtUtc = createdAtUtc, Status = status,
            Subtotal = subtotal, Discounts = discounts, Total = subtotal - discounts, BalanceDue = subtotal - discounts,
            Garments = Enumerable.Range(1, garments)
                .Select(i => new Garment { Code = $"{folio:D5}-{i:D2}", ProductId = _shirt.Id }).ToList(),
        };
        db.Tickets.Add(ticket);
        db.SaveChanges();
        return ticket;
    }

    private void Pay(Ticket ticket, Shift shift, decimal amount, PaymentMethod method, DateTime paidAtUtc,
        PaymentType type = PaymentType.Advance)
    {
        using var db = _database.CreateDbContext();
        db.Payments.Add(new Payment
        {
            TicketId = ticket.Id, ShiftId = shift.Id, UserId = _cashier.Id, Amount = amount, Method = method, Type = type,
            PaidAtUtc = paidAtUtc,
            CardType = method == PaymentMethod.Card ? CardType.Debit : null,
            CardBrand = method == PaymentMethod.Card ? CardBrand.Visa : null,
        });
        var saved = db.Tickets.Single(t => t.Id == ticket.Id);
        saved.BalanceDue -= amount;
        db.SaveChanges();
    }

    // ---------- Closures log ----------

    [Fact]
    public async Task Closures_ListTheBranchsClosedShifts_NewestFirst()
    {
        var older = AddShift(Now.AddDays(-3), Now.AddDays(-2));
        var newer = AddShift(Now.AddDays(-2), Now.AddDays(-1));
        AddShift(Now.AddHours(-2), null);                                   // still open
        AddShift(Now.AddDays(-2), Now.AddDays(-1), branch: _otherBranch);

        var closures = (await _reports.ListClosuresAsync(_cashier.Id, page: 1))!;

        Assert.Equal([newer.Id, older.Id], closures.Rows.Select(r => r.ShiftId));
        Assert.Equal((2, 1), (closures.Total, closures.PageCount));
        Assert.Equal(("Carla", "Gema"), (closures.Rows[0].OpenedBy, closures.Rows[0].ClosedBy));
        Assert.Null(closures.Rows[0].CardDifference); // closed before the terminal was counted
    }

    [Fact]
    public async Task Closures_ShowPaymentsByMethod_PaymentsOnEarlierTickets_ReceivablesAndTheDifference()
    {
        var first = AddShift(Now.AddDays(-2), Now.AddDays(-2).AddHours(8));
        var earlier = AddTicket(first, Now.AddDays(-2).AddHours(1), subtotal: 300);         // left owing 300
        var second = AddShift(Now.AddDays(-1), Now.AddDays(-1).AddHours(8), difference: -2.5m, cardDifference: 4);
        var t = Now.AddDays(-1).AddHours(1);
        var sale = AddTicket(second, t, subtotal: 200);
        Pay(sale, second, 50, PaymentMethod.Cash, t);
        Pay(sale, second, 30, PaymentMethod.Card, t);
        Pay(sale, second, 20, PaymentMethod.PaymentLink, t);                                // sale owes 100
        Pay(earlier, second, 120, PaymentMethod.Cash, t, PaymentType.Settlement);           // earlier owes 180

        var row = (await _reports.ListClosuresAsync(_cashier.Id, page: 1))!.Rows[0];

        Assert.Equal(second.Id, row.ShiftId);
        Assert.Equal((170m, 30m, 20m), (row.Cash, row.Card, row.Other));
        Assert.Equal(120m, row.CollectedFromEarlier);
        Assert.Equal(100m, row.LeftPending);
        Assert.Equal(280m, row.BranchOutstanding);
        Assert.Equal((-2.5m, 4m), (row.CashDifference, row.CardDifference));
    }

    [Fact]
    public async Task Closures_ComeInPages_WithTheTotal()
    {
        for (var day = 7; day >= 1; day--) AddShift(Now.AddDays(-day), Now.AddDays(-day).AddHours(8));

        var first = (await _reports.ListClosuresAsync(_cashier.Id, page: 1, pageSize: 3))!;
        var last = (await _reports.ListClosuresAsync(_cashier.Id, page: 3, pageSize: 3))!;

        Assert.Equal((3, 7, 3, 1), (first.Rows.Count, first.Total, first.PageCount, first.Page));
        Assert.Equal(Now.AddDays(-1).AddHours(8), first.Rows[0].ClosedAtUtc);
        Assert.Equal((1, 3), (last.Rows.Count, last.Page));
        Assert.Equal(Now.AddDays(-7).AddHours(8), last.Rows[0].ClosedAtUtc);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-4, 1)]
    [InlineData(99, 3)]
    public async Task Closures_APageOutOfRange_GivesTheNearestPage(int asked, int expected)
    {
        for (var day = 7; day >= 1; day--) AddShift(Now.AddDays(-day), Now.AddDays(-day).AddHours(8));

        var page = (await _reports.ListClosuresAsync(_cashier.Id, page: asked, pageSize: 3))!;

        Assert.Equal(expected, page.Page);
        Assert.NotEmpty(page.Rows);
    }

    [Fact]
    public async Task Closures_WithoutAny_HaveOnePageAndNoRows()
    {
        var page = (await _reports.ListClosuresAsync(_cashier.Id, page: 1))!;

        Assert.Equal((0, 0, 1), (page.Rows.Count, page.Total, page.PageCount));
    }

    [Fact]
    public async Task Closures_ShowTheOpeningCashAndTheDeclaredCash()
    {
        AddShift(Now.AddDays(-1), Now.AddDays(-1).AddHours(8), openingCash: 400, difference: -3);

        var row = (await _reports.ListClosuresAsync(_cashier.Id, page: 1))!.Rows[0];

        Assert.Equal((400m, 397m, -3m), (row.OpeningCash, row.CountedCash, row.CashDifference));
    }

    [Fact]
    public async Task Closures_AnAdmin_ChoosesAnyBranch()
    {
        var other = AddShift(Now.AddDays(-1), Now.AddDays(-1).AddHours(8), branch: _otherBranch);
        AddShift(Now.AddDays(-2), Now.AddDays(-2).AddHours(8));

        var page = (await _reports.ListClosuresAsync(_admin.Id, page: 1, branchId: _otherBranch.Id))!;

        Assert.Equal([other.Id], page.Rows.Select(r => r.ShiftId));
        Assert.Equal("Norte", page.BranchName);
    }

    [Fact]
    public async Task Closures_OtherStaff_OnlySeeTheirOwnBranch()
    {
        AddShift(Now.AddDays(-1), Now.AddDays(-1).AddHours(8), branch: _otherBranch);

        Assert.Null(await _reports.ListClosuresAsync(_manager.Id, page: 1, branchId: _otherBranch.Id));
        Assert.Equal("Leones", (await _reports.ListClosuresAsync(_manager.Id, page: 1, branchId: _branch.Id))!.BranchName);
    }

    [Fact]
    public async Task Closures_AreForActiveBranchStaff()
    {
        Assert.NotNull(await _reports.ListClosuresAsync(_cashier.Id, page: 1));
        Assert.Null(await _reports.ListClosuresAsync(_marketing.Id, page: 1));
        Assert.Null(await _reports.ListClosuresAsync(_inactive.Id, page: 1));
    }

    // ---------- Corte Z report ----------

    [Fact]
    public async Task Report_Sales_CountTheShiftsTickets_WithoutCancelled()
    {
        var shift = AddShift(Now.AddHours(-9), Now.AddHours(-1));
        var t = Now.AddHours(-8);
        var a = AddTicket(shift, t, subtotal: 200, discounts: 20, garments: 2);             // total 180
        var b = AddTicket(shift, t, subtotal: 100, garments: 1);
        AddTicket(shift, t, subtotal: 500, garments: 4, status: TicketStatus.Cancelled);
        Pay(a, shift, 180, PaymentMethod.Cash, t);
        Pay(b, shift, 40, PaymentMethod.Card, t);

        var sales = (await _reports.GetReportAsync(_cashier.Id, shift.Id))!.Sales;

        Assert.Equal((2, 3), (sales.Tickets, sales.Garments));
        Assert.Equal((300m, 20m, 280m), (sales.GrossSales, sales.Discounts, sales.NetSales));
        Assert.Equal((220m, 220m), (sales.CollectedTotal, sales.CollectedOnNewTickets));
        Assert.Equal(1, sales.CancelledTickets);
        Assert.Equal((140m, 1.5m), (sales.AverageTicket, sales.GarmentsPerTicket));
    }

    [Fact]
    public async Task Report_PaymentsOnEarlierTickets_ByMethod()
    {
        var first = AddShift(Now.AddDays(-1), Now.AddDays(-1).AddHours(8));
        var x = AddTicket(first, Now.AddDays(-1).AddHours(1), subtotal: 300);
        var y = AddTicket(first, Now.AddDays(-1).AddHours(1), subtotal: 300);
        var shift = AddShift(Now.AddHours(-9), Now.AddHours(-1));
        var t = Now.AddHours(-8);
        Pay(x, shift, 100, PaymentMethod.Cash, t, PaymentType.Settlement);
        Pay(x, shift, 50, PaymentMethod.Card, t, PaymentType.Settlement);
        Pay(y, shift, 25, PaymentMethod.PaymentLink, t, PaymentType.Settlement);
        var today = AddTicket(shift, t, subtotal: 80);
        Pay(today, shift, 80, PaymentMethod.Cash, t);

        var sales = (await _reports.GetReportAsync(_cashier.Id, shift.Id))!.Sales;

        Assert.Equal((175m, 3, 2), (sales.CollectedFromEarlier, sales.EarlierPayments, sales.EarlierTickets));
        Assert.Equal((100m, 50m, 25m), (sales.EarlierCash, sales.EarlierCard, sales.EarlierOther));
        Assert.Equal((255m, 80m), (sales.CollectedTotal, sales.CollectedOnNewTickets));
    }

    [Fact]
    public async Task Report_NewGuests_AreThoseWhoseFirstTicketIsInTheShift()
    {
        var earlierShift = AddShift(Now.AddDays(-1), Now.AddDays(-1).AddHours(8));
        AddTicket(earlierShift, Now.AddDays(-1).AddHours(1), subtotal: 50, guest: _ana);
        var shift = AddShift(Now.AddHours(-9), Now.AddHours(-1));
        AddTicket(shift, Now.AddHours(-8), subtotal: 50, guest: _ana);
        AddTicket(shift, Now.AddHours(-8), subtotal: 50, guest: _beto);
        AddTicket(shift, Now.AddHours(-7), subtotal: 50, guest: _beto);

        var sales = (await _reports.GetReportAsync(_cashier.Id, shift.Id))!.Sales;

        Assert.Equal(1, sales.NewGuests);
    }

    [Fact]
    public async Task Report_History_IsTheBranchsTicketsUpToTheClose()
    {
        var earlier = AddShift(Now.AddDays(-1), Now.AddDays(-1).AddHours(8));
        AddTicket(earlier, Now.AddDays(-1).AddHours(1), subtotal: 100, garments: 3);
        var shift = AddShift(Now.AddHours(-9), Now.AddHours(-1));
        AddTicket(shift, Now.AddHours(-8), subtotal: 300, garments: 1);
        AddTicket(shift, Now.AddHours(-8), subtotal: 999, status: TicketStatus.Cancelled);
        AddTicket(null, Now.AddHours(-8), subtotal: 999, branch: _otherBranch);
        AddTicket(null, Now, subtotal: 999);                                                // after the close

        var history = (await _reports.GetReportAsync(_cashier.Id, shift.Id))!.History;

        Assert.Equal((2, 4, 400m), (history.Tickets, history.Garments, history.Sales));
        Assert.Equal((200m, 2m), (history.AverageTicket, history.GarmentsPerTicket));
    }

    [Fact]
    public async Task Report_IncludesTheSummaryAndTheBranchName()
    {
        var shift = AddShift(Now.AddHours(-9), Now.AddHours(-1), openingCash: 300, difference: 5);

        var report = (await _reports.GetReportAsync(_cashier.Id, shift.Id))!;

        Assert.Equal("Leones", report.BranchName);
        Assert.Equal((300m, 305m, 5m), (report.Summary.ExpectedCash, report.Summary.Shift.CountedCash, report.Summary.Shift.CashDifference));
    }

    [Fact]
    public async Task Report_OnlyForClosedShiftsOfTheUsersBranch()
    {
        var open = AddShift(Now.AddHours(-2), null);
        var other = AddShift(Now.AddDays(-1), Now.AddDays(-1).AddHours(8), branch: _otherBranch);
        var closed = AddShift(Now.AddDays(-2), Now.AddDays(-2).AddHours(8));

        Assert.Null(await _reports.GetReportAsync(_cashier.Id, open.Id));      // an open shift would show the expected cash
        Assert.Null(await _reports.GetReportAsync(_cashier.Id, other.Id));
        Assert.Null(await _reports.GetReportAsync(_marketing.Id, closed.Id));
        Assert.Null(await _reports.GetReportAsync(_cashier.Id, Guid.NewGuid()));
        Assert.NotNull(await _reports.GetReportAsync(_manager.Id, closed.Id));
    }

    [Fact]
    public async Task Report_AnAdmin_SeesAClosedShiftOfAnyBranch()
    {
        var other = AddShift(Now.AddDays(-1), Now.AddDays(-1).AddHours(8), branch: _otherBranch);

        Assert.Equal("Norte", (await _reports.GetReportAsync(_admin.Id, other.Id))!.BranchName);
    }

    // ---------- Open shift and Corte X ----------

    [Fact]
    public async Task OpenReport_IsTheOpenShiftSoFar()
    {
        var shift = AddShift(Now.AddHours(-3), null, openingCash: 500);
        var t = Now.AddHours(-2);
        var sale = AddTicket(shift, t, subtotal: 300);
        AddTicket(shift, t, subtotal: 100);
        Pay(sale, shift, 200, PaymentMethod.Cash, t);
        Pay(sale, shift, 50, PaymentMethod.Card, t);

        var report = (await _reports.GetOpenReportAsync(_cashier.Id))!;

        Assert.Equal(shift.Id, report.Summary.Shift.Id);
        Assert.Null(report.Summary.Shift.ClosedAtUtc);
        Assert.Equal((2, 400m, 250m), (report.Sales.Tickets, report.Sales.NetSales, report.Sales.CollectedTotal));
        Assert.Equal((200m, 700m, 50m), (report.Summary.CashPayments, report.Summary.ExpectedCash, report.Summary.CardPayments));
        Assert.Equal(2, report.History.Tickets);
    }

    [Fact]
    public async Task OpenReport_WithoutAnOpenShift_IsNull()
    {
        AddShift(Now.AddDays(-1), Now.AddDays(-1).AddHours(8));

        Assert.Null(await _reports.GetOpenReportAsync(_cashier.Id));
    }

    [Fact]
    public async Task OpenReport_AnAdminChoosesTheBranch_OthersOnlyTheirOwn()
    {
        var other = AddShift(Now.AddHours(-3), null, branch: _otherBranch);

        Assert.Equal(other.Id, (await _reports.GetOpenReportAsync(_admin.Id, _otherBranch.Id))!.Summary.Shift.Id);
        Assert.Null(await _reports.GetOpenReportAsync(_cashier.Id, _otherBranch.Id));
        Assert.Null(await _reports.GetOpenReportAsync(_marketing.Id));
    }

    [Fact]
    public async Task OpenReport_IsNotAudited_ButCorteXIs()
    {
        var shift = AddShift(Now.AddHours(-3), null);

        await _reports.GetOpenReportAsync(_cashier.Id);
        var corteX = await _reports.GetCorteXAsync(_manager.Id);

        Assert.Equal(shift.Id, corteX!.Summary.Shift.Id);
        await using var db = _database.CreateDbContext();
        var audit = Assert.Single(await db.AuditLogs.Where(a => a.Action == "CORTE_X").ToListAsync());
        Assert.Equal((_manager.Id, _branch.Id, Now), (audit.UserId!.Value, audit.BranchId, audit.CreatedAtUtc));
        Assert.Contains(shift.Id.ToString(), audit.NewValue);
    }

    [Fact]
    public async Task CorteX_LeavesTheShiftOpen()
    {
        var shift = AddShift(Now.AddHours(-3), null);

        await _reports.GetCorteXAsync(_cashier.Id);

        await using var db = _database.CreateDbContext();
        Assert.Null((await db.Shifts.SingleAsync(s => s.Id == shift.Id)).ClosedAtUtc);
    }

    [Fact]
    public async Task CorteX_WithoutAnOpenShift_IsNull_AndNotAudited()
    {
        Assert.Null(await _reports.GetCorteXAsync(_cashier.Id));

        await using var db = _database.CreateDbContext();
        Assert.Empty(db.AuditLogs);
    }
}

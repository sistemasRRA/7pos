using Microsoft.Extensions.Time.Testing;
using SevenPos.Core.Cash;
using SevenPos.Core.Guests;
using SevenPos.Core.Organization;
using SevenPos.Core.Tickets;

namespace SevenPos.Core.Tests;

/// <summary>One test per rule in docs/features/receivables.md: the report and the Corte Z section.</summary>
public class ReceivablesServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    // 18:00 UTC = 12:00 in Mexico City.
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 28, 18, 0, 0, TimeSpan.Zero));
    private readonly ReceivablesService _receivables;
    private readonly ShiftService _shifts;
    private readonly PaymentService _payments;

    private readonly Branch _branch = new() { Name = "Centro", Code = "CEN" };
    private readonly Branch _otherBranch = new() { Name = "Norte", Code = "NTE" };
    private readonly User _cashier, _manager, _admin, _marketing, _inactive;
    private readonly Guest _ana = new() { Phone = "5512345678", FullName = "Ana López" };
    private readonly Guest _beto = new() { Phone = "5587654321", FullName = "Beto Ruiz" };

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public ReceivablesServiceTests()
    {
        _receivables = new ReceivablesService(_database, _clock);
        _shifts = new ShiftService(_database, _clock);
        _payments = new PaymentService(_database, _clock);
        _cashier = NewUser("Carla", UserRole.Cashier);
        _manager = NewUser("Gema", UserRole.Manager);
        _admin = NewUser("Alma", UserRole.Admin);
        _marketing = NewUser("Mónica", UserRole.Marketing);
        _inactive = NewUser("Ida", UserRole.Cashier);
        _inactive.IsActive = false;

        using var db = _database.CreateDbContext();
        db.Branches.AddRange(_branch, _otherBranch);
        db.Users.AddRange(_cashier, _manager, _admin, _marketing, _inactive);
        db.Guests.AddRange(_ana, _beto);
        db.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    private User NewUser(string name, UserRole role) =>
        new() { Name = name, PinHash = "x", Role = role, BranchId = _branch.Id };

    /// <summary>Inserts a ticket directly (its garments do not matter here).</summary>
    private Ticket AddTicket(decimal total, decimal balanceDue, DateTime? createdAtUtc = null, Branch? branch = null,
        Guest? guest = null, TicketStatus status = TicketStatus.Received, Shift? shift = null)
    {
        using var db = _database.CreateDbContext();
        var folio = db.Tickets.Count() + 1;
        var ticket = new Ticket
        {
            Folio = folio, PublicOrderId = $"ORD{folio:D5}", BranchId = (branch ?? _branch).Id, GuestId = (guest ?? _ana).Id,
            CashierId = _cashier.Id, CreatedAtUtc = createdAtUtc ?? Now, Subtotal = total, Total = total,
            BalanceDue = balanceDue, Status = status, ShiftId = shift?.Id,
        };
        db.Tickets.Add(ticket);
        db.SaveChanges();
        return ticket;
    }

    [Fact]
    public async Task Report_ListsTheBranchsTicketsThatStillOwe_WithTheTotal()
    {
        var partly = AddTicket(total: 300, balanceDue: 200);
        var nothingPaid = AddTicket(total: 150, balanceDue: 150, guest: _beto);
        AddTicket(total: 100, balanceDue: 0);

        var report = await _receivables.GetForBranchAsync(_cashier.Id);

        Assert.NotNull(report);
        Assert.Equal(new[] { partly.Id, nothingPaid.Id }.Order(), report.Lines.Select(l => l.TicketId).Order());
        Assert.Equal(350m, report.Total);
        var line = report.Lines.Single(l => l.TicketId == partly.Id);
        Assert.Equal(partly.Folio, line.Folio);
        Assert.Equal(partly.PublicOrderId, line.PublicOrderId);
        Assert.Equal("Ana López", line.GuestName);
        Assert.Equal("5512345678", line.GuestPhone);
        Assert.Equal(300m, line.Total);
        Assert.Equal(100m, line.Paid);
        Assert.Equal(200m, line.BalanceDue);
    }

    [Fact]
    public async Task Report_LeavesOutOtherBranches_AndCancelledTickets()
    {
        AddTicket(total: 100, balanceDue: 100, branch: _otherBranch);
        AddTicket(total: 100, balanceDue: 100, status: TicketStatus.Cancelled);

        var report = await _receivables.GetForBranchAsync(_cashier.Id);

        Assert.Empty(report!.Lines);
        Assert.Equal(0m, report.Total);
    }

    [Fact]
    public async Task Report_ShowsTheOldestFirst()
    {
        var recent = AddTicket(total: 100, balanceDue: 100, createdAtUtc: Now.AddDays(-1));
        var oldest = AddTicket(total: 100, balanceDue: 100, createdAtUtc: Now.AddDays(-40));
        var middle = AddTicket(total: 100, balanceDue: 100, createdAtUtc: Now.AddDays(-7));

        var report = await _receivables.GetForBranchAsync(_cashier.Id);

        Assert.Equal([oldest.Id, middle.Id, recent.Id], report!.Lines.Select(l => l.TicketId).ToList());
    }

    [Fact]
    public async Task Report_CountsDaysOwed_InCalendarDaysOfMexicoCity()
    {
        // 05:00 UTC on the 28th is 23:00 on the 27th in Mexico City: yesterday, so 1 day.
        var lateYesterday = AddTicket(total: 100, balanceDue: 100, createdAtUtc: new DateTime(2026, 11, 28, 5, 0, 0, DateTimeKind.Utc));
        var thisMorning = AddTicket(total: 100, balanceDue: 100, createdAtUtc: new DateTime(2026, 11, 28, 14, 0, 0, DateTimeKind.Utc));
        var monthAgo = AddTicket(total: 100, balanceDue: 100, createdAtUtc: Now.AddDays(-30));

        var report = await _receivables.GetForBranchAsync(_cashier.Id);

        Assert.Equal(1, report!.Lines.Single(l => l.TicketId == lateYesterday.Id).DaysOwed);
        Assert.Equal(0, report.Lines.Single(l => l.TicketId == thisMorning.Id).DaysOwed);
        Assert.Equal(30, report.Lines.Single(l => l.TicketId == monthAgo.Id).DaysOwed);
    }

    [Fact]
    public async Task Report_IsForBranchStaff()
    {
        AddTicket(total: 100, balanceDue: 100);

        Assert.NotNull(await _receivables.GetForBranchAsync(_cashier.Id));
        Assert.NotNull(await _receivables.GetForBranchAsync(_manager.Id));
        Assert.NotNull(await _receivables.GetForBranchAsync(_admin.Id));
        Assert.Null(await _receivables.GetForBranchAsync(_marketing.Id));
        Assert.Null(await _receivables.GetForBranchAsync(_inactive.Id));
        Assert.Null(await _receivables.GetForBranchAsync(Guid.NewGuid()));
    }

    // ---------- Corte Z ----------

    private async Task<Shift> OpenShiftAsync() => (await _shifts.OpenAsync(_cashier.Id, 500)).Shift!;

    /// <summary>Closes with an empty cash count: the receivables don't depend on the count.</summary>
    private async Task<ShiftReceivables> CloseAsync()
    {
        await _shifts.SaveCashCountAsync(_cashier.Id, []);
        return (await _shifts.CloseAsync(_cashier.Id)).Summary!.Receivables;
    }

    private Task PayAsync(Ticket ticket, decimal amount) => _payments.PayAsync(_cashier.Id, ticket.Id, new NewPayment(amount, PaymentMethod.Cash));

    [Fact]
    public async Task Corte_ShowsWhatThisShiftsTicketsStillOwe_AndTheBranchsHistoricalTotal()
    {
        var older = AddTicket(total: 400, balanceDue: 400, createdAtUtc: Now.AddDays(-10));
        var shift = await OpenShiftAsync();
        var partlyPaid = AddTicket(total: 300, balanceDue: 300, shift: shift);
        await PayAsync(partlyPaid, 100);
        AddTicket(total: 200, balanceDue: 200, shift: shift, guest: _beto);
        var paidInFull = AddTicket(total: 50, balanceDue: 50, shift: shift);
        await PayAsync(paidInFull, 50);

        var receivables = await CloseAsync();

        Assert.Equal(400m, receivables.LeftPending);
        Assert.Equal(2, receivables.LeftPendingTickets);
        Assert.Equal(800m, receivables.BranchOutstanding);
        Assert.Equal(3, receivables.BranchOutstandingTickets);
    }

    [Fact]
    public async Task Corte_ShowsWhatWasCollectedFromOlderTickets()
    {
        var older = AddTicket(total: 400, balanceDue: 400, createdAtUtc: Now.AddDays(-10));
        var shift = await OpenShiftAsync();
        var current = AddTicket(total: 300, balanceDue: 300, shift: shift);
        await PayAsync(older, 150);
        await PayAsync(current, 100);

        var receivables = await CloseAsync();

        Assert.Equal(150m, receivables.CollectedFromEarlier);
        Assert.Equal(450m, receivables.BranchOutstanding);
    }

    [Fact]
    public async Task Corte_LeavesOutCancelledTickets_AndOtherBranches()
    {
        var shift = await OpenShiftAsync();
        AddTicket(total: 100, balanceDue: 100, shift: shift, status: TicketStatus.Cancelled);
        AddTicket(total: 100, balanceDue: 100, branch: _otherBranch);

        var receivables = await CloseAsync();

        Assert.Equal(0m, receivables.LeftPending);
        Assert.Equal(0m, receivables.BranchOutstanding);
        Assert.Equal(0, receivables.BranchOutstandingTickets);
    }

    [Fact]
    public async Task ClosedCorte_KeepsItsNumbers_WhenTicketsArePaidOrCreatedLater()
    {
        var first = await OpenShiftAsync();
        var ticket = AddTicket(total: 300, balanceDue: 300, shift: first);
        var atClose = await CloseAsync();

        _clock.Advance(TimeSpan.FromHours(20));
        var second = await OpenShiftAsync();
        await PayAsync(ticket, 300);
        AddTicket(total: 80, balanceDue: 80, shift: second);
        var secondAtClose = await CloseAsync();

        Assert.Equal(atClose, (await _shifts.GetSummaryAsync(first.Id))!.Receivables);
        Assert.Equal(300m, atClose.BranchOutstanding);
        Assert.Equal(300m, secondAtClose.CollectedFromEarlier);
        Assert.Equal(80m, secondAtClose.LeftPending);
        Assert.Equal(80m, secondAtClose.BranchOutstanding);
    }

    [Fact]
    public async Task Report_ShowsTenTicketsPerPage_OldestFirst_TheTotalsCountThemAll()
    {
        var oldestFirst = Enumerable.Range(0, 12)
            .Select(i => AddTicket(total: 100, balanceDue: 10, createdAtUtc: Now.AddDays(-12 + i)).Id).ToList();

        var first = (await _receivables.GetForBranchAsync(_cashier.Id))!;
        var second = (await _receivables.GetForBranchAsync(_cashier.Id, page: 2))!;
        var past = (await _receivables.GetForBranchAsync(_cashier.Id, page: 4))!;

        Assert.Equal(oldestFirst.Take(10), first.Lines.Select(l => l.TicketId));
        Assert.Equal(oldestFirst.Skip(10), second.Lines.Select(l => l.TicketId));
        Assert.Equal((12, 120m, 12), (second.Count, second.Total, second.OldestDays));
        Assert.Equal((1, 2, 2), (first.Page, second.Page, past.Page));
    }

    [Fact]
    public async Task Report_WithNothingOwed_IsEmpty()
    {
        var report = (await _receivables.GetForBranchAsync(_cashier.Id))!;

        Assert.Equal((0, 0m, 0, 1), (report.Count, report.Total, report.OldestDays, report.Page));
        Assert.Empty(report.Lines);
    }
}

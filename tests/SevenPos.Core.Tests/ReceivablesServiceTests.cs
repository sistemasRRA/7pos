using Microsoft.Extensions.Time.Testing;
using SevenPos.Core.Cash;
using SevenPos.Core.Guests;
using SevenPos.Core.Organization;
using SevenPos.Core.Tickets;

namespace SevenPos.Core.Tests;

/// <summary>One test per rule in docs/features/receivables.md (the report).</summary>
public class ReceivablesServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    // 18:00 UTC = 12:00 in Mexico City.
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 28, 18, 0, 0, TimeSpan.Zero));
    private readonly ReceivablesService _receivables;

    private readonly Branch _branch = new() { Name = "Centro", Code = "CEN" };
    private readonly Branch _otherBranch = new() { Name = "Norte", Code = "NTE" };
    private readonly User _cashier, _manager, _admin, _marketing, _inactive;
    private readonly Guest _ana = new() { Phone = "5512345678", FullName = "Ana López" };
    private readonly Guest _beto = new() { Phone = "5587654321", FullName = "Beto Ruiz" };

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public ReceivablesServiceTests()
    {
        _receivables = new ReceivablesService(_database, _clock);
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
        Guest? guest = null, TicketStatus status = TicketStatus.Received)
    {
        using var db = _database.CreateDbContext();
        var folio = db.Tickets.Count() + 1;
        var ticket = new Ticket
        {
            Folio = folio, PublicOrderId = $"ORD{folio:D5}", BranchId = (branch ?? _branch).Id, GuestId = (guest ?? _ana).Id,
            CashierId = _cashier.Id, CreatedAtUtc = createdAtUtc ?? Now, Subtotal = total, Total = total,
            BalanceDue = balanceDue, Status = status,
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
}

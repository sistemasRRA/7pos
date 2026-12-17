using Microsoft.Extensions.Time.Testing;
using SevenPos.Core.Cash;
using SevenPos.Core.Catalog;
using SevenPos.Core.Guests;
using SevenPos.Core.Organization;
using SevenPos.Core.Promotions;
using SevenPos.Core.Reports;
using SevenPos.Core.Tickets;

namespace SevenPos.Core.Tests;

/// <summary>One test per rule in docs/features/dashboard.md.</summary>
public class DashboardServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    // 18:00 UTC on Dec 17 is 12:00 in Mexico City: "today" is Dec 17.
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 17, 18, 0, 0, TimeSpan.Zero));
    private readonly DashboardService _dashboard;

    private readonly Branch _branch = new() { Name = "Leones", Code = "LEO" };
    private readonly Branch _otherBranch = new() { Name = "Norte", Code = "NTE" };
    private readonly ServiceLine _drycleaning = new() { Name = "Tintorería" };
    private readonly ServiceLine _ironing = new() { Name = "Planchado" };
    private readonly Category _category = new() { Name = "Prendas" };
    private readonly Product _shirt, _pants;
    private readonly Promotion _promotion = new() { Name = "2x1", Type = PromotionType.BuyTwoPayOne };
    private readonly User _cashier, _admin, _marketing, _otherBranchCashier, _inactive;
    private readonly Guest _ana = new() { Phone = "5512345678", FullName = "Ana López" };
    private readonly Guest _beto = new() { Phone = "5587654321", FullName = "Beto Ruiz" };
    private readonly Guest _caro = new() { Phone = "5511112222", FullName = "Caro Díaz" };
    private readonly Shift _shift;

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public DashboardServiceTests()
    {
        _dashboard = new DashboardService(_database, _clock);
        _shirt = new Product { Name = "CAMISA", ServiceLineId = _drycleaning.Id, CategoryId = _category.Id };
        _pants = new Product { Name = "PANTALÓN PLANCHADO", ServiceLineId = _ironing.Id, CategoryId = _category.Id };
        _cashier = NewUser("Carla", UserRole.Cashier, _branch);
        _admin = NewUser("Ana", UserRole.Admin, _branch);
        _marketing = NewUser("Mónica", UserRole.Marketing, _branch);
        _otherBranchCashier = NewUser("Nora", UserRole.Cashier, _otherBranch);
        _inactive = NewUser("Ida", UserRole.Cashier, _branch);
        _inactive.IsActive = false;
        _shift = new Shift { BranchId = _branch.Id, UserId = _cashier.Id, OpeningCash = 500, OpenedAtUtc = Now.AddDays(-30) };

        using var db = _database.CreateDbContext();
        db.Branches.AddRange(_branch, _otherBranch);
        db.ServiceLines.AddRange(_drycleaning, _ironing);
        db.Categories.Add(_category);
        db.Products.AddRange(_shirt, _pants);
        db.Promotions.Add(_promotion);
        db.Users.AddRange(_cashier, _admin, _marketing, _otherBranchCashier, _inactive);
        db.Guests.AddRange(_ana, _beto, _caro);
        db.Shifts.Add(_shift);
        db.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    private static User NewUser(string name, UserRole role, Branch branch) =>
        new() { Name = name, PinHash = "x", Role = role, BranchId = branch.Id };

    /// <summary>
    /// Inserts a ticket with its garments (shirts, then pants). Garments take the given status, or Delivered for a
    /// delivered ticket. BalanceDue is the total until payments are added.
    /// </summary>
    private Ticket AddTicket(DateTime createdAtUtc, decimal subtotal, decimal discounts = 0, int shirts = 1, int pants = 0,
        Guest? guest = null, TicketStatus status = TicketStatus.Received, Branch? branch = null, DateTime? deliveredAtUtc = null,
        bool promotion = false, DateTime? promisedAtUtc = null)
    {
        using var db = _database.CreateDbContext();
        var folio = db.Tickets.Count() + 1;
        var garmentStatus = status == TicketStatus.Delivered ? GarmentStatus.Delivered : GarmentStatus.Dirty;
        var ticket = new Ticket
        {
            Folio = folio, PublicOrderId = $"ORD{folio:D5}", BranchId = (branch ?? _branch).Id, GuestId = (guest ?? _ana).Id,
            CashierId = _cashier.Id, ShiftId = _shift.Id, CreatedAtUtc = createdAtUtc, PromisedAtUtc = promisedAtUtc, Status = status,
            DeliveredAtUtc = deliveredAtUtc ?? (status == TicketStatus.Delivered ? createdAtUtc.AddHours(24) : null),
            Subtotal = subtotal, Discounts = discounts, Total = subtotal - discounts, BalanceDue = subtotal - discounts,
            Garments = Enumerable.Range(1, shirts).Select(_ => _shirt)
                .Concat(Enumerable.Range(1, pants).Select(_ => _pants))
                .Select((product, i) => new Garment { Code = $"{folio:D5}-{i + 1:D2}", ProductId = product.Id, Status = garmentStatus })
                .ToList(),
            DiscountLines = promotion
                ? [new TicketDiscount { PromotionId = _promotion.Id, Description = "2x1", Amount = discounts }]
                : [],
        };
        db.Tickets.Add(ticket);
        db.SaveChanges();
        return ticket;
    }

    private void Pay(Ticket ticket, decimal amount, PaymentMethod method, DateTime paidAtUtc, bool active = true)
    {
        using var db = _database.CreateDbContext();
        db.Payments.Add(new Payment
        {
            TicketId = ticket.Id, ShiftId = _shift.Id, UserId = _cashier.Id, Amount = amount, Method = method,
            Type = PaymentType.Advance, PaidAtUtc = paidAtUtc, IsActive = active,
        });
        if (active) db.Tickets.Single(t => t.Id == ticket.Id).BalanceDue -= amount;
        db.SaveChanges();
    }

    private void SetGarmentStatus(Ticket ticket, GarmentStatus status, int count)
    {
        using var db = _database.CreateDbContext();
        foreach (var garment in db.Garments.Where(g => g.TicketId == ticket.Id).OrderBy(g => g.Code).Take(count)) garment.Status = status;
        db.SaveChanges();
    }

    private async Task<DashboardReport> GetAsync() => (await _dashboard.GetAsync(_cashier.Id))!;

    // ---------- Historical figures ----------

    [Fact]
    public async Task History_CountsTheBranchsTicketsFromDayOne_WithoutCancelledOnes()
    {
        AddTicket(Now.AddDays(-20), subtotal: 300, shirts: 2, guest: _ana);
        AddTicket(Now.AddDays(-10), subtotal: 200, discounts: 50, shirts: 1, pants: 2, guest: _ana);
        AddTicket(Now.AddDays(-5), subtotal: 100, shirts: 1, guest: _beto);
        AddTicket(Now.AddDays(-5), subtotal: 999, shirts: 4, guest: _caro, status: TicketStatus.Cancelled);
        AddTicket(Now.AddDays(-5), subtotal: 888, shirts: 4, guest: _caro, branch: _otherBranch);

        var history = (await GetAsync()).History;

        Assert.Equal((550m, 3, 2), (history.NetSales, history.Tickets, history.Guests));
        Assert.Equal(183.33m, history.AverageTicket);
        Assert.Equal((6, 2.00m), (history.Garments, history.GarmentsPerTicket));
        Assert.Equal(91.67m, history.AveragePerGarment);
        Assert.Equal(275m, history.SalesPerGuest);   // "Ticket por cliente": what each customer has spent
    }

    [Fact]
    public async Task Garments_SplitIntoDeliveredAndActive()
    {
        AddTicket(Now.AddDays(-9), subtotal: 300, shirts: 3, status: TicketStatus.Delivered);
        var partial = AddTicket(Now.AddDays(-2), subtotal: 200, shirts: 2, status: TicketStatus.InProcess);
        SetGarmentStatus(partial, GarmentStatus.Delivered, 1);

        var history = (await GetAsync()).History;

        Assert.Equal((5, 4, 1), (history.Garments, history.GarmentsDelivered, history.GarmentsActive));
    }

    [Fact]
    public async Task Recurrence_IsTheShareOfCustomersWithTwoOrMoreTickets_AndNewCustomersHadTheirFirstTicketThisMonth()
    {
        AddTicket(Now.AddDays(-40), subtotal: 100, guest: _ana);        // November: Ana is not new
        AddTicket(Now.AddDays(-3), subtotal: 100, guest: _ana);
        AddTicket(Now.AddDays(-3), subtotal: 100, guest: _beto);        // December: Beto is new
        // Dec 1 at 05:00 UTC is still Nov 30 in Mexico City: Caro is not new this month.
        AddTicket(new DateTime(2026, 12, 1, 5, 0, 0, DateTimeKind.Utc), subtotal: 100, guest: _caro);
        AddTicket(Now.AddDays(-1), subtotal: 100, guest: _caro, status: TicketStatus.Cancelled);  // cancelled: not a 2nd ticket

        var history = (await GetAsync()).History;

        Assert.Equal((3, 1, 1), (history.Guests, history.RecurringGuests, history.NewGuestsThisMonth));
        Assert.Equal(0.3333m, history.Recurrence);
    }

    [Fact]
    public async Task Indicators_TicketsPerDay_Discounts_Promotions_AndCollected()
    {
        // The first ticket was 9 days ago (Dec 8 local): 10 days counting today.
        var first = AddTicket(Now.AddDays(-9), subtotal: 300, discounts: 100, promotion: true);
        AddTicket(Now.AddDays(-4), subtotal: 200, discounts: 20);
        var third = AddTicket(Now.AddDays(-1), subtotal: 100);
        var cancelled = AddTicket(Now.AddDays(-1), subtotal: 400, discounts: 40, promotion: true, status: TicketStatus.Cancelled);
        Pay(first, 150, PaymentMethod.Cash, Now.AddDays(-9));
        Pay(third, 100, PaymentMethod.Card, Now.AddDays(-1));
        Pay(third, 70, PaymentMethod.Card, Now.AddDays(-1), active: false);   // voided
        Pay(cancelled, 30, PaymentMethod.Cash, Now.AddDays(-1));               // what was collected, was collected

        var history = (await GetAsync()).History;

        Assert.Equal((10, 0.3m), (history.Days, history.TicketsPerDay));
        Assert.Equal((120m, 1), (history.Discounts, history.TicketsWithPromotion));
        Assert.Equal(280m, history.Collected);
    }

    // ---------- Promise and pending ----------

    [Fact]
    public async Task Promise48h_IsTheShareOfDeliveredTicketsHandedOverWithin48HoursOfBeingReceived()
    {
        AddTicket(Now.AddDays(-10), 100, status: TicketStatus.Delivered, deliveredAtUtc: Now.AddDays(-10).AddHours(30));
        AddTicket(Now.AddDays(-10), 100, status: TicketStatus.Delivered, deliveredAtUtc: Now.AddDays(-10).AddHours(48));
        AddTicket(Now.AddDays(-10), 100, status: TicketStatus.Delivered, deliveredAtUtc: Now.AddDays(-10).AddHours(49));
        AddTicket(Now.AddDays(-10), 100, status: TicketStatus.Ready);                                 // not delivered yet

        var pending = (await GetAsync()).Pending;

        Assert.Equal((3, 2), (pending.DeliveredTickets, pending.DeliveredOnTime));
        Assert.Equal(0.6667m, pending.PromiseRate);
    }

    [Fact]
    public async Task Pending_GarmentsToDeliverAreThoseOfReadyTickets_LateOnesWereReceivedOver48HoursAgoAndAreNotReady()
    {
        AddTicket(Now.AddHours(-72), 100, shirts: 2, status: TicketStatus.Ready);          // 2 to deliver, not late
        AddTicket(Now.AddHours(-72), 100, shirts: 3, status: TicketStatus.InProcess);      // 3 late
        AddTicket(Now.AddHours(-49), 100, shirts: 1, status: TicketStatus.Received);       // 1 late
        AddTicket(Now.AddHours(-47), 100, shirts: 4, status: TicketStatus.Received);       // within the promise
        AddTicket(Now.AddHours(-72), 100, shirts: 5, status: TicketStatus.Cancelled);
        AddTicket(Now.AddHours(-72), 100, shirts: 1, status: TicketStatus.Delivered);

        var pending = (await GetAsync()).Pending;

        Assert.Equal(2, pending.GarmentsToDeliver);
        Assert.Equal((4, 10), (pending.GarmentsLate, pending.GarmentsActive));
    }

    [Fact]
    public async Task APromisedDate_ReplacesThe48Hours()
    {
        var received = Now.AddDays(-10);
        AddTicket(received, 100, status: TicketStatus.Delivered, promisedAtUtc: received.AddDays(5), deliveredAtUtc: received.AddDays(5));
        AddTicket(received, 100, status: TicketStatus.Delivered, promisedAtUtc: received.AddHours(24), deliveredAtUtc: received.AddHours(30));
        AddTicket(received, 100, shirts: 3, promisedAtUtc: Now.AddDays(10));       // 7PLUS: not late yet
        AddTicket(Now.AddHours(-25), 100, shirts: 2, promisedAtUtc: Now.AddHours(-1));   // urgent and late

        var pending = (await GetAsync()).Pending;

        Assert.Equal((2, 1), (pending.DeliveredTickets, pending.DeliveredOnTime));
        Assert.Equal((2, 5), (pending.GarmentsLate, pending.GarmentsActive));
    }

    [Fact]
    public async Task Receivables_AreWhatTheBranchsTicketsStillOwe()
    {
        var owing = AddTicket(Now.AddDays(-3), 300);
        Pay(owing, 164, PaymentMethod.Cash, Now.AddDays(-3));
        var paid = AddTicket(Now.AddDays(-3), 100);
        Pay(paid, 100, PaymentMethod.Cash, Now.AddDays(-3));
        AddTicket(Now.AddDays(-3), 500, status: TicketStatus.Cancelled);
        AddTicket(Now.AddDays(-3), 700, branch: _otherBranch);

        Assert.Equal(136m, (await GetAsync()).Pending.Receivables);
    }

    // ---------- Today ----------

    [Fact]
    public async Task Today_CountsTheTicketsReceivedTodayInMexicoCity_AndThePaymentsTakenToday()
    {
        var yesterday = AddTicket(new DateTime(2026, 12, 17, 5, 0, 0, DateTimeKind.Utc), 900);   // 23:00 on Dec 16 local
        var morning = AddTicket(new DateTime(2026, 12, 17, 7, 0, 0, DateTimeKind.Utc), 300, discounts: 30, shirts: 2);
        AddTicket(Now.AddHours(-1), 100, shirts: 1, pants: 2);
        AddTicket(Now.AddHours(-1), 250, status: TicketStatus.Cancelled);
        Pay(yesterday, 400, PaymentMethod.Cash, new DateTime(2026, 12, 17, 5, 30, 0, DateTimeKind.Utc));
        Pay(yesterday, 200, PaymentMethod.Card, Now.AddHours(-2));
        Pay(morning, 270, PaymentMethod.Cash, Now.AddHours(-2));

        var today = (await GetAsync()).Today;

        Assert.Equal((400m, 30m, 370m), (today.GrossSales, today.Discounts, today.NetSales));
        Assert.Equal((2, 185m, 2.5m), (today.Tickets, today.AverageTicket, today.GarmentsPerTicket));
        Assert.Equal((1, 470m), (today.CancelledTickets, today.Collected));
    }

    // ---------- Charts and the latest tickets ----------

    [Fact]
    public async Task SalesByDay_AreTheLast14Days_OldestFirst_WithZerosOnDaysWithoutSales()
    {
        AddTicket(Now.AddDays(-20), 999);                                                   // before the 14 days
        AddTicket(new DateTime(2026, 12, 4, 7, 0, 0, DateTimeKind.Utc), 100);              // Dec 4 local: the first day
        AddTicket(new DateTime(2026, 12, 15, 5, 0, 0, DateTimeKind.Utc), 50);              // Dec 14 local
        AddTicket(new DateTime(2026, 12, 15, 7, 0, 0, DateTimeKind.Utc), 80);              // Dec 15 local
        AddTicket(Now, 120);
        AddTicket(Now, 30);
        AddTicket(Now, 500, status: TicketStatus.Cancelled);

        var days = (await GetAsync()).SalesByDay;

        Assert.Equal(14, days.Count);
        Assert.Equal((new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 17)), (days[0].Day, days[^1].Day));
        Assert.Equal((100m, 1), (days[0].Sales, days[0].Tickets));
        Assert.Equal([50m, 80m, 0m, 150m], days.Skip(10).Select(d => d.Sales));
        Assert.Equal(2, days[^1].Tickets);
    }

    [Fact]
    public async Task PaymentMethods_SumTheActivePaymentsOfTheBranch_EveryMethodListed()
    {
        var ticket = AddTicket(Now.AddDays(-1), 1000);
        Pay(ticket, 300, PaymentMethod.Cash, Now.AddDays(-1));
        Pay(ticket, 200, PaymentMethod.Cash, Now);
        Pay(ticket, 150, PaymentMethod.Card, Now);
        Pay(ticket, 99, PaymentMethod.Card, Now, active: false);
        Pay(AddTicket(Now, 700, branch: _otherBranch), 700, PaymentMethod.PaymentLink, Now);

        var methods = (await GetAsync()).PaymentMethods;

        Assert.Equal(
            [(PaymentMethod.Cash, 500m), (PaymentMethod.Card, 150m), (PaymentMethod.Wallet, 0m), (PaymentMethod.PaymentLink, 0m)],
            methods.Select(m => (m.Method, m.Amount)));
    }

    [Fact]
    public async Task TopServices_CountTheGarmentsOfEachService_LargestFirst()
    {
        AddTicket(Now.AddDays(-2), 100, shirts: 1, pants: 3);
        AddTicket(Now.AddDays(-1), 100, shirts: 1, pants: 1);
        AddTicket(Now.AddDays(-1), 100, shirts: 9, status: TicketStatus.Cancelled);

        var services = (await GetAsync()).TopServices;

        Assert.Equal([("Planchado", 4), ("Tintorería", 2)], services.Select(s => (s.Service, s.Garments)));
    }

    [Fact]
    public async Task TicketStatuses_CountEveryStatus_CancelledIncluded()
    {
        AddTicket(Now, 100);
        AddTicket(Now, 100);
        AddTicket(Now, 100, status: TicketStatus.Ready);
        AddTicket(Now, 100, status: TicketStatus.Cancelled);
        AddTicket(Now, 100, branch: _otherBranch);

        var statuses = (await GetAsync()).TicketStatuses;

        Assert.Equal(Enum.GetValues<TicketStatus>(), statuses.Select(s => s.Status));
        Assert.Equal([2, 0, 1, 0, 0, 1], statuses.Select(s => s.Tickets));
    }

    [Fact]
    public async Task LatestTickets_AreTheEightNewest_CancelledIncluded()
    {
        for (var i = 10; i >= 1; i--) AddTicket(Now.AddHours(-i), 10 * i, guest: _beto);
        var newest = AddTicket(Now, 55, shirts: 2, status: TicketStatus.Cancelled);

        var latest = (await GetAsync()).LatestTickets;

        Assert.Equal(8, latest.Count);
        Assert.Equal((newest.Folio, "Ana López", 2, 55m, TicketStatus.Cancelled),
            (latest[0].Folio, latest[0].GuestName, latest[0].Garments, latest[0].Total, latest[0].Status));
        Assert.Equal([11, 10, 9, 8, 7, 6, 5, 4], latest.Select(t => t.Folio));
    }

    // ---------- Who sees what ----------

    [Fact]
    public async Task BranchStaff_SeeTheirOwnBranch_Only()
    {
        AddTicket(Now, 100);

        var own = (await _dashboard.GetAsync(_cashier.Id))!;
        Assert.Equal(("Leones", 1), (own.BranchName, own.History.Tickets));
        Assert.Null(await _dashboard.GetAsync(_otherBranchCashier.Id, _branch.Id));
        Assert.Null(await _dashboard.GetAsync(_inactive.Id));
    }

    [Fact]
    public async Task AdminAndMarketing_ChooseAnyBranch()
    {
        AddTicket(Now, 700, branch: _otherBranch);

        Assert.Equal(700m, (await _dashboard.GetAsync(_admin.Id, _otherBranch.Id))!.History.NetSales);
        Assert.Equal(700m, (await _dashboard.GetAsync(_marketing.Id, _otherBranch.Id))!.History.NetSales);
        Assert.Null(await _dashboard.GetAsync(_admin.Id, Guid.NewGuid()));
    }

    [Fact]
    public async Task ABranchWithoutTickets_ShowsZeros()
    {
        var dashboard = await GetAsync();

        Assert.Equal((0m, 0, 0m, 0m, 0m), (dashboard.History.NetSales, dashboard.History.Tickets, dashboard.History.AverageTicket,
            dashboard.History.Recurrence, dashboard.History.TicketsPerDay));
        Assert.Equal((0m, 0m), (dashboard.Pending.PromiseRate, dashboard.Today.AverageTicket));
        Assert.Equal(14, dashboard.SalesByDay.Count);
        Assert.Empty(dashboard.TopServices);
        Assert.Empty(dashboard.LatestTickets);
    }
}

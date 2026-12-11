using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using SevenPos.Core.Catalog;
using SevenPos.Core.Guests;
using SevenPos.Core.Organization;
using SevenPos.Core.Tickets;

namespace SevenPos.Core.Tests;

/// <summary>One test per rule of "Confirming" in docs/features/deliveries.md.</summary>
public class DeliveryServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 11, 20, 0, 0, TimeSpan.Zero));
    private readonly DeliveryService _deliveries;
    private readonly TicketService _tickets;

    private readonly Branch _branch = new() { Name = "Leones", Code = "LEO" };
    private readonly Branch _otherBranch = new() { Name = "Norte", Code = "NTE" };
    private readonly ServiceLine _dryCleaning = new() { Name = "Tintorería", SortOrder = 1 };
    private readonly Category _category = new() { Name = "Prendas" };
    private readonly Product _tie, _suit;
    private readonly User _cashier, _secondCashier, _otherBranchCashier, _marketing, _inactive;
    private readonly Guest _ana = new() { Phone = "5512345678", FullName = "Ana López" };

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public DeliveryServiceTests()
    {
        _deliveries = new DeliveryService(_database, _clock);
        _tickets = new TicketService(_database, new PriceListService(_database, _clock), _clock);
        _tie = new Product { Name = "CORBATA / FAJILLA / MOÑO", ServiceLineId = _dryCleaning.Id, CategoryId = _category.Id };
        _suit = new Product { Name = "TRAJE", ServiceLineId = _dryCleaning.Id, CategoryId = _category.Id };
        _cashier = NewUser("Carla", UserRole.Cashier, _branch);
        _secondCashier = NewUser("Beto", UserRole.Cashier, _branch);
        _otherBranchCashier = NewUser("Nora", UserRole.Cashier, _otherBranch);
        _marketing = NewUser("Mónica", UserRole.Marketing, _branch);
        _inactive = NewUser("Ida", UserRole.Cashier, _branch);
        _inactive.IsActive = false;

        using var db = _database.CreateDbContext();
        db.Branches.AddRange(_branch, _otherBranch);
        db.ServiceLines.Add(_dryCleaning);
        db.Categories.Add(_category);
        db.Products.AddRange(_tie, _suit);
        db.Users.AddRange(_cashier, _secondCashier, _otherBranchCashier, _marketing, _inactive);
        db.Guests.Add(_ana);
        db.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    private static User NewUser(string name, UserRole role, Branch branch) =>
        new() { Name = name, PinHash = "x", Role = role, BranchId = branch.Id };

    /// <summary>A ticket inserted directly, Ready and paid unless told otherwise.</summary>
    private Ticket AddTicket(TicketStatus status = TicketStatus.Ready, decimal balanceDue = 0, Branch? branch = null,
        params GarmentStatus[] garments)
    {
        if (garments.Length == 0) garments = [GarmentStatus.Assembled, GarmentStatus.Assembled];
        using var db = _database.CreateDbContext();
        var folio = db.Tickets.Count() + 1;
        var ticket = new Ticket
        {
            Folio = folio, PublicOrderId = $"ORD{folio:D5}", BranchId = (branch ?? _branch).Id, GuestId = _ana.Id,
            CashierId = _cashier.Id, CreatedAtUtc = Now.AddDays(-2), Status = status, Total = 300, BalanceDue = balanceDue,
            Garments = garments.Select((g, i) => new Garment
            {
                Code = $"LEO-20261209-{folio:D6}-{i + 1:D2}", ProductId = (i % 2 == 0 ? _tie : _suit).Id, Status = g,
            }).ToList(),
        };
        db.Tickets.Add(ticket);
        db.SaveChanges();
        return ticket;
    }

    private async Task<Ticket> ReloadAsync(Ticket ticket)
    {
        await using var db = _database.CreateDbContext();
        return await db.Tickets.Include(t => t.Garments).SingleAsync(t => t.Id == ticket.Id);
    }

    private async Task<List<GarmentStatusChange>> ChangesAsync()
    {
        await using var db = _database.CreateDbContext();
        return await db.GarmentStatusChanges.ToListAsync();
    }

    [Fact]
    public async Task Deliver_AReadyPaidTicket_MarksItAndItsGarmentsDelivered_WithWhoReceivedWhoHandedOverAndWhen()
    {
        var ticket = AddTicket();

        var result = await _deliveries.DeliverAsync(_cashier.Id, ticket.Id, "  Luis Pérez ");

        Assert.Null(result.Error);
        var saved = await ReloadAsync(ticket);
        Assert.Equal((TicketStatus.Delivered, "Luis Pérez", _cashier.Id, Now),
            (saved.Status, saved.ReceivedBy, saved.DeliveredByUserId, saved.DeliveredAtUtc));
        Assert.All(saved.Garments, g => Assert.Equal(GarmentStatus.Delivered, g.Status));
        var changes = await ChangesAsync();
        Assert.Equal(2, changes.Count);
        Assert.All(changes, c => Assert.Equal(
            (ticket.Id, _cashier.Id, GarmentStatus.Assembled, GarmentStatus.Delivered, false, Now),
            (c.TicketId, c.UserId, c.FromStatus, c.ToStatus, c.IsStepBack, c.ChangedAtUtc)));
    }

    [Fact]
    public async Task Deliver_ATicketThatStillOwes_IsRefused()
    {
        var ticket = AddTicket(balanceDue: 50);

        Assert.Equal(DeliveryError.BalanceDue, (await _deliveries.DeliverAsync(_cashier.Id, ticket.Id, "Ana López")).Error);
        Assert.Equal(TicketStatus.Ready, (await ReloadAsync(ticket)).Status);
    }

    [Theory]
    [InlineData(TicketStatus.Received, GarmentStatus.Dirty, GarmentStatus.Dirty)]
    [InlineData(TicketStatus.InProcess, GarmentStatus.Assembled, GarmentStatus.Washed)]
    public async Task Deliver_WhenNotEveryGarmentIsArmado_IsRefused(TicketStatus status, GarmentStatus first, GarmentStatus second)
    {
        var ticket = AddTicket(status, garments: [first, second]);

        Assert.Equal(DeliveryError.NotReady, (await _deliveries.DeliverAsync(_cashier.Id, ticket.Id, "Ana López")).Error);
        Assert.Empty(await ChangesAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Deliver_WithoutTheReceiversName_IsRefused(string name)
    {
        var ticket = AddTicket();

        Assert.Equal(DeliveryError.ReceiverRequired, (await _deliveries.DeliverAsync(_cashier.Id, ticket.Id, name)).Error);
    }

    [Fact]
    public async Task Deliver_WithAReceiversNameOver200Characters_IsRefused()
    {
        var ticket = AddTicket();

        Assert.Equal(DeliveryError.ReceiverTooLong, (await _deliveries.DeliverAsync(_cashier.Id, ticket.Id, new string('a', 201))).Error);
    }

    [Fact]
    public async Task Deliver_IsRefused_ForOtherBranches_CancelledOrDeliveredTickets_UnknownTickets_AndUsersWhoAreNotBranchStaff()
    {
        var ticket = AddTicket();
        var cancelled = AddTicket(TicketStatus.Cancelled);
        var delivered = AddTicket(TicketStatus.Delivered, garments: [GarmentStatus.Delivered]);

        Assert.Equal(DeliveryError.OtherBranch, (await _deliveries.DeliverAsync(_otherBranchCashier.Id, ticket.Id, "Ana")).Error);
        Assert.Equal(DeliveryError.TicketCancelled, (await _deliveries.DeliverAsync(_cashier.Id, cancelled.Id, "Ana")).Error);
        Assert.Equal(DeliveryError.AlreadyDelivered, (await _deliveries.DeliverAsync(_cashier.Id, delivered.Id, "Ana")).Error);
        Assert.Equal(DeliveryError.TicketNotFound, (await _deliveries.DeliverAsync(_cashier.Id, Guid.NewGuid(), "Ana")).Error);
        Assert.Equal(DeliveryError.NotAllowed, (await _deliveries.DeliverAsync(_marketing.Id, ticket.Id, "Ana")).Error);
        Assert.Equal(DeliveryError.NotAllowed, (await _deliveries.DeliverAsync(_inactive.Id, ticket.Id, "Ana")).Error);
        Assert.Equal(TicketStatus.Ready, (await ReloadAsync(ticket)).Status);
    }

    [Fact]
    public async Task Deliver_TwoPeopleConfirmingAtOnce_DeliverItOnce()
    {
        var ticket = AddTicket();

        var results = await Task.WhenAll(
            _deliveries.DeliverAsync(_cashier.Id, ticket.Id, "Ana López"),
            _deliveries.DeliverAsync(_secondCashier.Id, ticket.Id, "Ana López"));

        Assert.Single(results, r => r.Error is null);
        Assert.Single(results, r => r.Error == DeliveryError.AlreadyDelivered);
        Assert.Equal(2, (await ChangesAsync()).Count);
    }

    [Fact]
    public async Task DeliveryList_CountsTheArmadoGarmentsOfEachTicket_AndADeliveredTicketLeavesIt()
    {
        var ready = AddTicket();
        var halfway = AddTicket(TicketStatus.InProcess, garments: [GarmentStatus.Assembled, GarmentStatus.Washed, GarmentStatus.Dirty]);

        var before = (await _tickets.ListForDeliveryAsync(_cashier.Id, new TicketFilter()))!;
        await _deliveries.DeliverAsync(_cashier.Id, ready.Id, "Ana López");
        var after = (await _tickets.ListForDeliveryAsync(_cashier.Id, new TicketFilter()))!;

        Assert.Equal([(halfway.Id, 3, 1), (ready.Id, 2, 2)], before.Rows.Select(r => (r.Id, r.Garments, r.GarmentsReady)));
        Assert.Equal(1, before.Ready);
        Assert.Equal([halfway.Id], after.Rows.Select(r => r.Id));
    }
}

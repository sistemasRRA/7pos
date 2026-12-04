using Microsoft.Extensions.Time.Testing;
using SevenPos.Core.Catalog;
using SevenPos.Core.Guests;
using SevenPos.Core.Organization;
using SevenPos.Core.Tickets;

namespace SevenPos.Core.Tests;

/// <summary>One test per rule in docs/features/garment-inventory.md.</summary>
public class GarmentInventoryServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 4, 18, 0, 0, TimeSpan.Zero));
    private readonly GarmentInventoryService _inventory;

    private readonly Branch _branch = new() { Name = "Leones", Code = "LEO" };
    private readonly Branch _otherBranch = new() { Name = "Norte", Code = "NTE" };
    private readonly ServiceLine _dryCleaning = new() { Name = "Tintorería", SortOrder = 1 };
    private readonly ServiceLine _laundry = new() { Name = "Lavandería", SortOrder = 2 };
    private readonly Category _category = new() { Name = "Prendas" };
    private readonly Product _tie, _suit, _shirt;
    private readonly User _cashier, _marketing, _inactive;
    private readonly Guest _ana = new() { Phone = "5512345678", FullName = "Ana López" };

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;
    private int _codes;

    public GarmentInventoryServiceTests()
    {
        _inventory = new GarmentInventoryService(_database);
        _tie = new Product { Name = "CORBATA / FAJILLA / MOÑO", ServiceLineId = _dryCleaning.Id, CategoryId = _category.Id };
        _suit = new Product { Name = "TRAJE", ServiceLineId = _dryCleaning.Id, CategoryId = _category.Id };
        _shirt = new Product { Name = "CAMISA", ServiceLineId = _laundry.Id, CategoryId = _category.Id };
        _cashier = NewUser("Carla", UserRole.Cashier);
        _marketing = NewUser("Mónica", UserRole.Marketing);
        _inactive = NewUser("Ida", UserRole.Cashier);
        _inactive.IsActive = false;

        using var db = _database.CreateDbContext();
        db.Branches.AddRange(_branch, _otherBranch);
        db.ServiceLines.AddRange(_dryCleaning, _laundry);
        db.Categories.Add(_category);
        db.Products.AddRange(_tie, _suit, _shirt);
        db.Users.AddRange(_cashier, _marketing, _inactive);
        db.Guests.Add(_ana);
        db.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    private User NewUser(string name, UserRole role) =>
        new() { Name = name, PinHash = "x", Role = role, BranchId = _branch.Id };

    /// <summary>Inserts a ticket directly with one garment per (product, status).</summary>
    private Ticket AddTicket(DateTime? createdAtUtc = null, Branch? branch = null, TicketStatus status = TicketStatus.Received,
        params (Product Product, GarmentStatus Status)[] garments)
    {
        using var db = _database.CreateDbContext();
        var folio = db.Tickets.Count() + 1;
        var ticket = new Ticket
        {
            Folio = folio, PublicOrderId = $"ORD{folio:D5}", BranchId = (branch ?? _branch).Id, GuestId = _ana.Id,
            CashierId = _cashier.Id, CreatedAtUtc = createdAtUtc ?? Now, Status = status,
            Garments = garments.Select(g => new Garment { Code = $"MK{++_codes:D4}", ProductId = g.Product.Id, Status = g.Status }).ToList(),
        };
        db.Tickets.Add(ticket);
        db.SaveChanges();
        return ticket;
    }

    [Fact]
    public async Task Inventory_CountsTheBranchsGarmentsByStage_LeavingOutDeliveredCancelledAndOtherBranches()
    {
        AddTicket(garments: [(_tie, GarmentStatus.Dirty), (_tie, GarmentStatus.Washed), (_suit, GarmentStatus.Assembled),
            (_suit, GarmentStatus.Delivered)]);
        AddTicket(garments: [(_shirt, GarmentStatus.InTransit), (_shirt, GarmentStatus.Ironed)]);
        AddTicket(status: TicketStatus.Cancelled, garments: [(_tie, GarmentStatus.Dirty)]);
        AddTicket(branch: _otherBranch, garments: [(_tie, GarmentStatus.Dirty)]);

        var inventory = (await _inventory.GetAsync(_cashier.Id, new InventoryFilter()))!;

        Assert.Equal((5, 1, 3, 1), (inventory.InBranch, inventory.Received, inventory.InProcess, inventory.ReadyForPickup));
        Assert.Equal(5, inventory.Garments.Count);
    }

    [Fact]
    public async Task Inventory_SummarizesByServiceAndProduct_InServiceOrder()
    {
        AddTicket(garments: [(_shirt, GarmentStatus.Dirty), (_tie, GarmentStatus.Dirty), (_tie, GarmentStatus.Washed),
            (_suit, GarmentStatus.Assembled)]);

        var lines = (await _inventory.GetAsync(_cashier.Id, new InventoryFilter()))!.Lines;

        Assert.Equal(
            [
                new InventoryLine("Tintorería", "CORBATA / FAJILLA / MOÑO", 1, 1, 0),
                new InventoryLine("Tintorería", "TRAJE", 0, 0, 1),
                new InventoryLine("Lavandería", "CAMISA", 1, 0, 0),
            ],
            lines);
        Assert.Equal(2, lines[0].Total);
    }

    [Fact]
    public async Task Inventory_ListsEachGarment_WithItsTicketGuestServiceAndStatus_NewestFirst()
    {
        var older = AddTicket(createdAtUtc: Now.AddDays(-1), garments: [(_tie, GarmentStatus.Washed)]);
        var newer = AddTicket(garments: [(_tie, GarmentStatus.Dirty), (_shirt, GarmentStatus.Dirty)]);

        var garments = (await _inventory.GetAsync(_cashier.Id, new InventoryFilter()))!.Garments;

        Assert.Equal(["MK0002", "MK0003", "MK0001"], garments.Select(g => g.Code));
        Assert.Equal(new InventoryGarment("MK0001", older.Id, older.Folio, older.CreatedAtUtc, "Ana López", "Tintorería",
            "CORBATA / FAJILLA / MOÑO", GarmentStatus.Washed), garments[2]);
        Assert.Equal(newer.Id, garments[0].TicketId);
    }

    [Fact]
    public async Task Inventory_FiltersByTicketDate_Service_AndStage()
    {
        AddTicket(createdAtUtc: Now.AddDays(-10), garments: [(_tie, GarmentStatus.Dirty)]);
        AddTicket(garments: [(_tie, GarmentStatus.Washed), (_shirt, GarmentStatus.Dirty)]);

        var recent = (await _inventory.GetAsync(_cashier.Id, new InventoryFilter(FromUtc: Now.AddDays(-1))))!;
        var old = (await _inventory.GetAsync(_cashier.Id, new InventoryFilter(ToUtc: Now.AddDays(-1))))!;
        var laundry = (await _inventory.GetAsync(_cashier.Id, new InventoryFilter(ServiceLineId: _laundry.Id)))!;
        var inProcess = (await _inventory.GetAsync(_cashier.Id, new InventoryFilter(Stage: GarmentStage.InProcess)))!;

        Assert.Equal(2, recent.InBranch);
        Assert.Equal(["MK0001"], old.Garments.Select(g => g.Code));
        Assert.Equal(["CAMISA"], laundry.Garments.Select(g => g.Product));
        Assert.Equal(["MK0002"], inProcess.Garments.Select(g => g.Code));
    }

    [Fact]
    public async Task Inventory_IsForActiveBranchStaff()
    {
        Assert.NotNull(await _inventory.GetAsync(_cashier.Id, new InventoryFilter()));
        Assert.Null(await _inventory.GetAsync(_marketing.Id, new InventoryFilter()));
        Assert.Null(await _inventory.GetAsync(_inactive.Id, new InventoryFilter()));
    }

    [Theory]
    [InlineData(GarmentStatus.Dirty, GarmentStage.Received)]
    [InlineData(GarmentStatus.InTransit, GarmentStage.InProcess)]
    [InlineData(GarmentStatus.Washed, GarmentStage.InProcess)]
    [InlineData(GarmentStatus.Ironed, GarmentStage.InProcess)]
    [InlineData(GarmentStatus.Assembled, GarmentStage.ReadyForPickup)]
    public void Stage_GroupsTheGarmentStatuses(GarmentStatus status, GarmentStage stage) =>
        Assert.Equal(stage, GarmentInventoryService.StageOf(status));
}

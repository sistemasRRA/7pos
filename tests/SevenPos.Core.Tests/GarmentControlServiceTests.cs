using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using SevenPos.Core.Catalog;
using SevenPos.Core.Guests;
using SevenPos.Core.Organization;
using SevenPos.Core.Tickets;

namespace SevenPos.Core.Tests;

/// <summary>One test per rule in docs/features/garment-control.md.</summary>
public class GarmentControlServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 11, 18, 0, 0, TimeSpan.Zero));
    private readonly GarmentControlService _control;

    private readonly Branch _branch = new() { Name = "Leones", Code = "LEO" };
    private readonly Branch _otherBranch = new() { Name = "Norte", Code = "NTE" };
    private readonly ServiceLine _dryCleaning = new() { Name = "Tintorería", SortOrder = 1 };
    private readonly Category _category = new() { Name = "Prendas" };
    private readonly Product _tie, _suit;
    private readonly User _cashier, _secondCashier, _otherBranchCashier, _marketing, _inactive;
    private readonly Guest _ana = new() { Phone = "5512345678", FullName = "Ana López" };

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public GarmentControlServiceTests()
    {
        _control = new GarmentControlService(_database, _clock);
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

    /// <summary>Inserts a ticket directly, with one garment per (product, status). Labels: LEO-20261211-FOLIO-SEQ.</summary>
    private Ticket AddTicket(DateTime? createdAtUtc = null, Branch? branch = null, TicketStatus status = TicketStatus.Received,
        params (Product Product, GarmentStatus Status)[] garments)
    {
        using var db = _database.CreateDbContext();
        var folio = db.Tickets.Count() + 1;
        var code = (branch ?? _branch).Code;
        var ticket = new Ticket
        {
            Folio = folio, PublicOrderId = $"ORD{folio:D5}", BranchId = (branch ?? _branch).Id, GuestId = _ana.Id,
            CashierId = _cashier.Id, CreatedAtUtc = createdAtUtc ?? Now, Status = status,
            Garments = garments.Select((g, i) => new Garment
            {
                Code = $"{code}-20261211-{folio:D6}-{i + 1:D2}", ProductId = g.Product.Id, Status = g.Status,
            }).ToList(),
        };
        db.Tickets.Add(ticket);
        db.SaveChanges();
        return ticket;
    }

    private async Task<GarmentStatus> StatusOfAsync(Garment garment)
    {
        await using var db = _database.CreateDbContext();
        return (await db.Garments.SingleAsync(g => g.Id == garment.Id)).Status;
    }

    private async Task<TicketStatus> TicketStatusOfAsync(Ticket ticket)
    {
        await using var db = _database.CreateDbContext();
        return (await db.Tickets.SingleAsync(t => t.Id == ticket.Id)).Status;
    }

    private async Task<List<GarmentStatusChange>> ChangesAsync()
    {
        await using var db = _database.CreateDbContext();
        return await db.GarmentStatusChanges.OrderBy(c => c.ChangedAtUtc).ToListAsync();
    }

    // ---------- The list ----------

    [Fact]
    public async Task List_ShowsTheBranchsGarmentsNotDelivered_LeavingOutCancelledTicketsAndOtherBranches_NewestFirst()
    {
        var older = AddTicket(createdAtUtc: Now.AddDays(-1), garments: [(_tie, GarmentStatus.Washed)]);
        var newer = AddTicket(garments: [(_suit, GarmentStatus.Dirty), (_tie, GarmentStatus.Assembled), (_tie, GarmentStatus.Delivered)]);
        AddTicket(status: TicketStatus.Cancelled, garments: [(_tie, GarmentStatus.Dirty)]);
        AddTicket(branch: _otherBranch, garments: [(_tie, GarmentStatus.Dirty)]);

        var list = (await _control.GetAsync(_cashier.Id))!;

        Assert.Equal(
            [newer.Garments[0].Code, newer.Garments[1].Code, older.Garments[0].Code],
            list.Garments.Select(g => g.Code));
        Assert.Equal(
            new ControlGarment(older.Garments[0].Id, older.Garments[0].Code, older.Id, older.Folio, "Ana López", "Tintorería",
                "CORBATA / FAJILLA / MOÑO", GarmentStatus.Washed),
            list.Garments[2]);
        Assert.Equal(3, list.Total);
    }

    [Fact]
    public async Task List_CardsCountRecepcionLavadoAndArmado_ForTheWholeBranch_EvenWhenSearching()
    {
        var ticket = AddTicket(garments: [(_tie, GarmentStatus.Dirty), (_tie, GarmentStatus.Dirty), (_tie, GarmentStatus.Washed),
            (_suit, GarmentStatus.Assembled)]);

        var list = (await _control.GetAsync(_cashier.Id, ticket.Garments[3].Code))!;

        Assert.Equal((2, 1, 1), (list.Received, list.Washed, list.Assembled));
        Assert.Single(list.Garments);
    }

    [Fact]
    public async Task List_SearchesByMarcador_IgnoringCaseAndSpaces_AndMatchingPartOfIt()
    {
        var first = AddTicket(garments: [(_tie, GarmentStatus.Dirty), (_suit, GarmentStatus.Dirty)]);
        AddTicket(garments: [(_tie, GarmentStatus.Dirty)]);

        var exact = (await _control.GetAsync(_cashier.Id, $"  {first.Garments[1].Code.ToLowerInvariant()} "))!;
        var part = (await _control.GetAsync(_cashier.Id, "000001-0"))!;

        Assert.Equal([first.Garments[1].Id], exact.Garments.Select(g => g.Id));
        Assert.Equal(2, part.Garments.Count);
    }

    [Fact]
    public async Task List_IsOnlyForActiveBranchStaff()
    {
        Assert.Null(await _control.GetAsync(_marketing.Id));
        Assert.Null(await _control.GetAsync(_inactive.Id));
        Assert.Null(await _control.GetAsync(Guid.NewGuid()));
    }

    // ---------- The steps ----------

    [Fact]
    public async Task Advance_MovesRecepcionToLavado_ThenToArmado_SavingEachChange()
    {
        var ticket = AddTicket(garments: [(_tie, GarmentStatus.Dirty)]);
        var garment = ticket.Garments[0];

        var washed = await _control.AdvanceAsync(_cashier.Id, garment.Id, GarmentStatus.Dirty);
        _clock.Advance(TimeSpan.FromHours(2));
        var assembled = await _control.AdvanceAsync(_secondCashier.Id, garment.Id, GarmentStatus.Washed);

        Assert.Equal((GarmentStatus.Washed, (GarmentControlError?)null), (washed.Status, washed.Error));
        Assert.Equal(GarmentStatus.Assembled, assembled.Status);
        Assert.Equal(GarmentStatus.Assembled, await StatusOfAsync(garment));
        var changes = await ChangesAsync();
        Assert.Equal(
            [
                (garment.Id, ticket.Id, _cashier.Id, GarmentStatus.Dirty, GarmentStatus.Washed, false, Now.AddHours(-2)),
                (garment.Id, ticket.Id, _secondCashier.Id, GarmentStatus.Washed, GarmentStatus.Assembled, false, Now),
            ],
            changes.Select(c => (c.GarmentId, c.TicketId, c.UserId, c.FromStatus, c.ToStatus, c.IsStepBack, c.ChangedAtUtc)));
    }

    [Fact]
    public async Task StepBack_MovesArmadoToLavado_ThenToRecepcion_SavedAsStepsBack()
    {
        var garment = AddTicket(garments: [(_tie, GarmentStatus.Assembled)]).Garments[0];

        var washed = await _control.StepBackAsync(_cashier.Id, garment.Id, GarmentStatus.Assembled);
        var dirty = await _control.StepBackAsync(_cashier.Id, garment.Id, GarmentStatus.Washed);

        Assert.Equal((GarmentStatus.Washed, GarmentStatus.Dirty), (washed.Status!.Value, dirty.Status!.Value));
        Assert.Equal(GarmentStatus.Dirty, await StatusOfAsync(garment));
        Assert.Equal(
            [(GarmentStatus.Assembled, GarmentStatus.Washed, true), (GarmentStatus.Washed, GarmentStatus.Dirty, true)],
            (await ChangesAsync()).Select(c => (c.FromStatus, c.ToStatus, c.IsStepBack)));
    }

    [Theory]
    [InlineData(GarmentStatus.Assembled, false)]
    [InlineData(GarmentStatus.Delivered, false)]
    [InlineData(GarmentStatus.InTransit, false)]
    [InlineData(GarmentStatus.Ironed, false)]
    [InlineData(GarmentStatus.Dirty, true)]
    [InlineData(GarmentStatus.Delivered, true)]
    [InlineData(GarmentStatus.InTransit, true)]
    public async Task Change_WithoutAStepFromThatStatus_IsRefused(GarmentStatus status, bool back)
    {
        var garment = AddTicket(garments: [(_tie, status)]).Garments[0];

        var result = back
            ? await _control.StepBackAsync(_cashier.Id, garment.Id, status)
            : await _control.AdvanceAsync(_cashier.Id, garment.Id, status);

        Assert.Equal(GarmentControlError.NoStep, result.Error);
        Assert.Equal(status, await StatusOfAsync(garment));
        Assert.Empty(await ChangesAsync());
    }

    [Fact]
    public async Task Change_WhenTheGarmentChangedSinceTheScreenShowedIt_IsRefused_WithItsCurrentStatus()
    {
        var garment = AddTicket(garments: [(_tie, GarmentStatus.Washed)]).Garments[0];

        var result = await _control.AdvanceAsync(_cashier.Id, garment.Id, GarmentStatus.Dirty);

        Assert.Equal((GarmentControlError.StatusChanged, GarmentStatus.Washed), (result.Error!.Value, result.Status!.Value));
        Assert.Equal(GarmentStatus.Washed, await StatusOfAsync(garment));
        Assert.Empty(await ChangesAsync());
    }

    [Fact]
    public async Task Change_TwoPeopleMovingTheSameGarmentAtOnce_OnlyOneIsSaved()
    {
        var garment = AddTicket(garments: [(_tie, GarmentStatus.Dirty)]).Garments[0];

        var results = await Task.WhenAll(
            _control.AdvanceAsync(_cashier.Id, garment.Id, GarmentStatus.Dirty),
            _control.AdvanceAsync(_secondCashier.Id, garment.Id, GarmentStatus.Dirty));

        Assert.Single(results, r => r.Succeeded);
        Assert.Single(results, r => r.Error == GarmentControlError.StatusChanged);
        Assert.Single(await ChangesAsync());
    }

    [Fact]
    public async Task Change_IsRefused_ForOtherBranches_CancelledTickets_UnknownGarments_AndUsersWhoAreNotBranchStaff()
    {
        var garment = AddTicket(garments: [(_tie, GarmentStatus.Dirty)]).Garments[0];
        var cancelled = AddTicket(status: TicketStatus.Cancelled, garments: [(_tie, GarmentStatus.Dirty)]).Garments[0];

        Assert.Equal(GarmentControlError.OtherBranch, (await _control.AdvanceAsync(_otherBranchCashier.Id, garment.Id, GarmentStatus.Dirty)).Error);
        Assert.Equal(GarmentControlError.TicketCancelled, (await _control.AdvanceAsync(_cashier.Id, cancelled.Id, GarmentStatus.Dirty)).Error);
        Assert.Equal(GarmentControlError.GarmentNotFound, (await _control.AdvanceAsync(_cashier.Id, Guid.NewGuid(), GarmentStatus.Dirty)).Error);
        Assert.Equal(GarmentControlError.NotAllowed, (await _control.AdvanceAsync(_marketing.Id, garment.Id, GarmentStatus.Dirty)).Error);
        Assert.Equal(GarmentControlError.NotAllowed, (await _control.StepBackAsync(_inactive.Id, garment.Id, GarmentStatus.Dirty)).Error);
        Assert.Equal(GarmentStatus.Dirty, await StatusOfAsync(garment));
        Assert.Empty(await ChangesAsync());
    }

    // ---------- The ticket's status ----------

    [Fact]
    public async Task Change_TheTicketStatusFollowsItsGarments()
    {
        var ticket = AddTicket(garments: [(_tie, GarmentStatus.Dirty), (_suit, GarmentStatus.Dirty)]);
        var (tie, suit) = (ticket.Garments[0].Id, ticket.Garments[1].Id);
        var seen = new List<TicketStatus>();
        async Task Step(Task<GarmentChangeResult> change) { Assert.True((await change).Succeeded); seen.Add(await TicketStatusOfAsync(ticket)); }

        await Step(_control.AdvanceAsync(_cashier.Id, tie, GarmentStatus.Dirty));         // Lavado, Recepción
        await Step(_control.AdvanceAsync(_cashier.Id, tie, GarmentStatus.Washed));        // Armado, Recepción
        await Step(_control.AdvanceAsync(_cashier.Id, suit, GarmentStatus.Dirty));        // Armado, Lavado
        await Step(_control.AdvanceAsync(_cashier.Id, suit, GarmentStatus.Washed));       // Armado, Armado
        await Step(_control.StepBackAsync(_cashier.Id, suit, GarmentStatus.Assembled));   // Armado, Lavado
        await Step(_control.StepBackAsync(_cashier.Id, suit, GarmentStatus.Washed));      // Armado, Recepción
        await Step(_control.StepBackAsync(_cashier.Id, tie, GarmentStatus.Assembled));    // Lavado, Recepción
        await Step(_control.StepBackAsync(_cashier.Id, tie, GarmentStatus.Washed));       // Recepción, Recepción

        Assert.Equal(
            [TicketStatus.InProcess, TicketStatus.InProcess, TicketStatus.InProcess, TicketStatus.Ready,
             TicketStatus.InProcess, TicketStatus.InProcess, TicketStatus.InProcess, TicketStatus.Received],
            seen);
    }

    [Fact]
    public async Task Change_TwoGarmentsOfOneTicketMovedToArmadoAtOnce_LeaveTheTicketReady()
    {
        var ticket = AddTicket(garments: [(_tie, GarmentStatus.Washed), (_suit, GarmentStatus.Washed)]);

        var results = await Task.WhenAll(
            _control.AdvanceAsync(_cashier.Id, ticket.Garments[0].Id, GarmentStatus.Washed),
            _control.AdvanceAsync(_secondCashier.Id, ticket.Garments[1].Id, GarmentStatus.Washed));

        Assert.All(results, r => Assert.True(r.Succeeded));
        Assert.Equal(TicketStatus.Ready, await TicketStatusOfAsync(ticket));
    }

    [Fact]
    public async Task Garments_ShowTenPerPage_AndTheCardsCountEveryPage()
    {
        var ticket = AddTicket(garments: Enumerable.Repeat((_tie, GarmentStatus.Dirty), 12).ToArray());
        var codes = ticket.Garments.Select(g => g.Code).Order().ToList();

        var first = (await _control.GetAsync(_cashier.Id))!;
        var second = (await _control.GetAsync(_cashier.Id, page: 2))!;
        var past = (await _control.GetAsync(_cashier.Id, page: 5))!;

        Assert.Equal(codes.Take(10), first.Garments.Select(g => g.Code));
        Assert.Equal(codes.Skip(10), second.Garments.Select(g => g.Code));
        Assert.Equal((12, 1, 2, 2), (first.Total, first.Page, second.Page, past.Page));
        Assert.Equal(12, second.Received);
    }
}

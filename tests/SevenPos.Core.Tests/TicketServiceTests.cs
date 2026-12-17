using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using SevenPos.Core.Cash;
using SevenPos.Core.Catalog;
using SevenPos.Core.Guests;
using SevenPos.Core.Organization;
using SevenPos.Core.Tickets;

namespace SevenPos.Core.Tests;

/// <summary>One test per rule in docs/features/ticket-wizard.md.</summary>
public class TicketServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    // 21:00 on Nov 26 in Mexico City, already Nov 27 in UTC: label dates must use the local day.
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 27, 3, 0, 0, TimeSpan.Zero));
    private readonly TicketService _tickets;

    private readonly PriceList _north = new() { Name = "Lista Norte" };
    private readonly Branch _branch, _otherBranch;
    private readonly ServiceLine _line = new() { Name = "Tintorería" };
    private readonly ModifierGroup _starchGroup, _extraGroup, _urgentGroup;
    private readonly Category _shirts = new() { Name = "Camisas" };
    private readonly Product _shirt, _jeans, _unpriced, _oldCoat;
    private readonly Modifier _starch, _heavyStarch, _express, _whiteSole;
    private readonly User _cashier, _otherCashier, _marketing, _formerCashier;
    private readonly Guest _guest, _formerGuest;

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public TicketServiceTests()
    {
        _tickets = new TicketService(_database, new PriceListService(_database, _clock), _clock);

        _branch = new Branch { Name = "Norte 1", Code = "N1", Services = TestBranches.Selling(_north, _line) };
        _otherBranch = new Branch { Name = "Norte 2", Code = "N2", Services = TestBranches.Selling(_north, _line) };
        _starchGroup = new ModifierGroup { Name = "Almidón", SortOrder = 6 };
        _extraGroup = new ModifierGroup { Name = "Extra", SortOrder = 7 };
        _urgentGroup = new ModifierGroup { Name = "Urgente", SortOrder = 8 };
        _starch = new Modifier { ModifierGroupId = _starchGroup.Id, Name = "Almidón", ChargeType = ChargeType.Fixed, ChargeValue = 10, SortOrder = 1 };
        _heavyStarch = new Modifier { ModifierGroupId = _starchGroup.Id, Name = "Rígido", ChargeType = ChargeType.Percentage, ChargeValue = 15, SortOrder = 3 };
        _whiteSole = new Modifier { ModifierGroupId = _extraGroup.Id, Name = "Suela blanca", ChargeType = ChargeType.Fixed, ChargeValue = 40, SortOrder = 3 };
        _express = new Modifier { ModifierGroupId = _urgentGroup.Id, Name = "Servicio Express", ChargeType = ChargeType.Percentage, ChargeValue = 50, SortOrder = 100 };
        _shirt = NewProduct("Camisa", 50, _starch, _heavyStarch, _express);
        _jeans = NewProduct("Jeans", 60, _express);
        _unpriced = NewProduct("Saco", 90);
        _oldCoat = NewProduct("Abrigo viejo", 90);
        _oldCoat.IsActive = false;
        _cashier = NewUser("Carlos", UserRole.Cashier, _branch);
        _otherCashier = NewUser("Olga", UserRole.Cashier, _otherBranch);
        _marketing = NewUser("Mónica", UserRole.Marketing, _branch);
        _formerCashier = NewUser("Fernando", UserRole.Cashier, _branch);
        _formerCashier.IsActive = false;
        _guest = new Guest { Phone = "5512345678", FullName = "Ana López" };
        _formerGuest = new Guest { Phone = "5587654321", FullName = "Baja", IsActive = false };

        using var db = _database.CreateDbContext();
        db.PriceLists.Add(_north);
        db.Branches.AddRange(_branch, _otherBranch);
        db.ServiceLines.Add(_line);
        db.ModifierGroups.AddRange(_starchGroup, _extraGroup, _urgentGroup);
        db.Categories.Add(_shirts);
        db.Modifiers.AddRange(_starch, _heavyStarch, _whiteSole, _express);
        db.Products.AddRange(_shirt, _jeans, _unpriced, _oldCoat);
        db.Users.AddRange(_cashier, _otherCashier, _marketing, _formerCashier);
        db.Guests.AddRange(_guest, _formerGuest);
        foreach (var (product, price) in new[] { (_shirt, 55m), (_jeans, 60m), (_oldCoat, 90m) })
        {
            db.PriceListItems.Add(new PriceListItem
            {
                PriceListId = _north.Id, ProductId = product.Id, Price = price,
                EffectiveFromUtc = Now.AddDays(-1), SetByUserId = _marketing.Id,
            });
        }
        db.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    private Product NewProduct(string name, decimal basePrice, params Modifier[] modifiers) => new()
    {
        ServiceLineId = _line.Id, Name = name, BasePrice = basePrice, CategoryId = _shirts.Id,
        Modifiers = modifiers.Select(m => new ProductModifier { ModifierId = m.Id }).ToList(),
    };

    private static User NewUser(string name, UserRole role, Branch branch) =>
        new() { Name = name, PinHash = "x", Role = role, BranchId = branch.Id };

    private static NewGarment Garment(Product product, params Modifier[] modifiers) =>
        new(product.Id, modifiers.Select(m => m.Id).ToList());

    private Task<TicketCreation> CreateAsync(params NewGarment[] garments) =>
        _tickets.CreateAsync(new NewTicket(_cashier.Id, _guest.Id, garments));

    // ---------- Delivery promise (docs/features/delivery-promise.md) ----------

    // Received on Nov 26 at 21:00 local.
    private static DateTime LocalSlot(int day, int hour) =>
        TimeZoneInfo.ConvertTimeToUtc(new DateTime(2026, 11, day, hour, 0, 0), SevenPos.Core.Common.BusinessTime.Zone);

    [Fact]
    public async Task Create_WithoutAChosenTime_PromisesTheSuggestedOne()
    {
        Assert.Equal(LocalSlot(29, 9), (await CreateAsync(Garment(_shirt))).Ticket!.PromisedAtUtc);
        // Every garment urgent: within 24 hours.
        Assert.Equal(LocalSlot(27, 18), (await CreateAsync(Garment(_shirt, _express))).Ticket!.PromisedAtUtc);
        Assert.Equal(LocalSlot(29, 9), (await CreateAsync(Garment(_shirt, _express), Garment(_jeans))).Ticket!.PromisedAtUtc);
    }

    [Fact]
    public async Task Create_StoresTheTimeTheCashierChose_AndRefusesOneOutsideTheStandard()
    {
        Task<TicketCreation> Promise(DateTime at) =>
            _tickets.CreateAsync(new NewTicket(_cashier.Id, _guest.Id, [Garment(_shirt)], PromisedAtUtc: at));

        var ticket = (await Promise(LocalSlot(29, 18))).Ticket!;
        Assert.Equal(LocalSlot(29, 18), (await _tickets.GetAsync(ticket.Id))!.PromisedAtUtc);
        Assert.Equal(LocalSlot(29, 18), Assert.Single((await _tickets.ListAsync(_cashier.Id, new TicketFilter()))!.Rows).PromisedAtUtc);

        Assert.Equal(TicketError.InvalidPromise, (await Promise(LocalSlot(28, 18))).Error);             // under 48 hours
        Assert.Equal(TicketError.InvalidPromise, (await Promise(LocalSlot(30, 9))).Error);              // over 72
        Assert.Equal(TicketError.InvalidPromise, (await Promise(LocalSlot(29, 12).AddMinutes(5))).Error); // not a slot
    }

    [Fact]
    public async Task Create_AServiceWithALongerMaximum_CanBePromisedLater()
    {
        await using (var db = _database.CreateDbContext())
        {
            (await db.ServiceLines.SingleAsync()).MaxPromiseDays = 20;
            await db.SaveChangesAsync();
        }

        Assert.Equal(TimeZoneInfo.ConvertTimeToUtc(new DateTime(2026, 12, 16, 18, 0, 0), SevenPos.Core.Common.BusinessTime.Zone),
            (await CreateAsync(Garment(_shirt))).Ticket!.PromisedAtUtc);
    }

    // ---------- By the kilo (docs/features/pricing.md) ----------

    [Fact]
    public async Task Create_ByTheKilo_ChargesTheNextWholeKilo_AndKeepsTheWeight()
    {
        await SellShirtsByTheKiloAsync();

        var ticket = (await CreateAsync(
            new NewGarment(_shirt.Id, [], WeightKg: 6), new NewGarment(_shirt.Id, [_express.Id], WeightKg: 6.0000111m))).Ticket!;

        var saved = (await _tickets.GetAsync(ticket.Id))!.Garments;
        Assert.Equal((6m, 6, 55m, 330m), (saved[0].WeightKg, saved[0].ChargedKilos, saved[0].ListPrice, saved[0].PriceCharged));
        // 7 × $55 = $385, and the 50% extra is of the $385.
        Assert.Equal((6.0000111m, 7, 55m, 577.5m), (saved[1].WeightKg, saved[1].ChargedKilos, saved[1].ListPrice, saved[1].PriceCharged));
        Assert.Equal(907.5m, ticket.Total);
    }

    [Fact]
    public async Task Create_ByTheKilo_NeedsAtLeastTheMinimum_AndAPieceTakesNoWeight()
    {
        Assert.Equal(TicketError.InvalidWeight, (await CreateAsync(new NewGarment(_shirt.Id, [], WeightKg: 7))).Error);
        await SellShirtsByTheKiloAsync();
        Assert.Equal(TicketError.InvalidWeight, (await CreateAsync(Garment(_shirt))).Error);
        Assert.Equal(TicketError.InvalidWeight, (await CreateAsync(new NewGarment(_shirt.Id, [], WeightKg: 5.9m))).Error);
    }

    private async Task SellShirtsByTheKiloAsync()
    {
        await using var db = _database.CreateDbContext();
        (await db.Products.SingleAsync(p => p.Id == _shirt.Id)).MinKilos = 6;
        await db.SaveChangesAsync();
    }

    // ---------- What a ticket stores ----------

    [Fact]
    public async Task Create_UsesTheBranchListPrice_NotTheBasePrice()
    {
        var result = await CreateAsync(Garment(_shirt));

        Assert.True(result.Succeeded);
        var garment = Assert.Single(result.Ticket!.Garments);
        Assert.Equal(55m, garment.ListPrice);
        Assert.Equal(55m, garment.PriceCharged);
        Assert.Equal(_shirt.Id, garment.ProductId);
        Assert.Equal(GarmentStatus.Dirty, garment.Status);
    }

    [Fact]
    public async Task Create_StoresTheTicketHeader()
    {
        var ticket = (await CreateAsync(Garment(_shirt))).Ticket!;

        await using var db = _database.CreateDbContext();
        var saved = await db.Tickets.SingleAsync();
        Assert.Equal(ticket.Id, saved.Id);
        Assert.Equal(_branch.Id, saved.BranchId);
        Assert.Equal(_cashier.Id, saved.CashierId);
        Assert.Equal(_guest.Id, saved.GuestId);
        Assert.Equal(Now, saved.CreatedAtUtc);
        Assert.Equal(TicketStatus.Received, saved.Status);
        Assert.Equal(TicketOrigin.Counter, saved.Origin);
        Assert.Null(saved.ShiftId);
    }

    [Fact]
    public async Task Create_BelongsToTheBranchsOpenShift()
    {
        var open = new Shift { BranchId = _branch.Id, UserId = _cashier.Id };
        var closed = new Shift { BranchId = _branch.Id, UserId = _cashier.Id, ClosedAtUtc = Now };
        var otherBranch = new Shift { BranchId = _otherBranch.Id, UserId = _otherCashier.Id };
        await using (var db = _database.CreateDbContext())
        {
            db.Shifts.AddRange(open, closed, otherBranch);
            await db.SaveChangesAsync();
        }

        var ticket = (await CreateAsync(Garment(_shirt))).Ticket!;

        Assert.Equal(open.Id, ticket.ShiftId);
    }

    [Fact]
    public async Task Create_WithoutAnOpenShift_HasNoShift()
    {
        Assert.Null((await CreateAsync(Garment(_shirt))).Ticket!.ShiftId);
    }

    [Fact]
    public async Task Create_FreezesEachModifierCharge_InSortOrder()
    {
        // $55 + Almidón $10 + Express 50% of the $55 list price = $27.50 → $92.50 (ADR 0012).
        // The request lists Express first on purpose: charges are stored in SortOrder.
        var garment = (await CreateAsync(Garment(_shirt, _express, _starch))).Ticket!.Garments.Single();

        Assert.Equal(92.50m, garment.PriceCharged);
        Assert.Equal(
            [(_starch.Id, 10m), (_express.Id, 27.50m)],
            garment.Modifiers.Select(m => (m.ModifierId, m.ChargeApplied)));
    }

    [Fact]
    public async Task Create_SameModifierTwice_IsChargedOnce()
    {
        var garment = (await CreateAsync(Garment(_shirt, _starch, _starch))).Ticket!.Garments.Single();

        Assert.Equal(65m, garment.PriceCharged);
        Assert.Single(garment.Modifiers);
    }

    [Fact]
    public async Task Create_OneRowPerPhysicalGarment_TotalIsTheirSum()
    {
        var ticket = (await CreateAsync(Garment(_shirt), Garment(_shirt), Garment(_jeans, _express))).Ticket!;

        Assert.Equal(3, ticket.Garments.Count);
        Assert.Equal(55m + 55m + 90m, ticket.Subtotal);
        Assert.Equal(0m, ticket.Discounts);
        Assert.Equal(200m, ticket.Total);
        Assert.Equal(200m, ticket.BalanceDue);
    }

    [Fact]
    public async Task Create_PricesStayFrozen_WhenTheListChangesLater()
    {
        var ticket = (await CreateAsync(Garment(_shirt))).Ticket!;
        await new PriceListService(_database, _clock).SetPriceAsync(_marketing.Id, _north.Id, _shirt.Id, 70m);

        var saved = await _tickets.GetAsync(ticket.Id);

        Assert.Equal(55m, saved!.Garments.Single().PriceCharged);
        Assert.Equal(55m, saved.Total);
    }

    [Fact]
    public async Task Create_RecordsTheGuestVisit()
    {
        await CreateAsync(Garment(_shirt));

        await using var db = _database.CreateDbContext();
        Assert.Equal(Now, (await db.Guests.SingleAsync(g => g.Id == _guest.Id)).LastVisitUtc);
    }

    [Fact]
    public async Task Create_IsAudited()
    {
        var ticket = (await CreateAsync(Garment(_shirt), Garment(_jeans))).Ticket!;

        await using var db = _database.CreateDbContext();
        var log = await db.AuditLogs.SingleAsync(a => a.Action == "TICKET_CREATED");
        Assert.Equal(_cashier.Id, log.UserId);
        Assert.Equal(_branch.Id, log.BranchId);
        Assert.Equal(Now, log.CreatedAtUtc);
        var details = JsonDocument.Parse(log.NewValue!).RootElement;
        Assert.Equal(ticket.Id, details.GetProperty("ticketId").GetGuid());
        Assert.Equal(1, details.GetProperty("folio").GetInt32());
        Assert.Equal(115m, details.GetProperty("total").GetDecimal());
        Assert.Equal(2, details.GetProperty("garments").GetInt32());
    }

    // ---------- Numbers: folio, public order ID, garment labels ----------

    [Fact]
    public async Task Folio_StartsAtOne_AndCountsPerBranch()
    {
        var first = (await CreateAsync(Garment(_shirt))).Ticket!;
        var second = (await CreateAsync(Garment(_shirt))).Ticket!;
        var otherBranch = (await _tickets.CreateAsync(new NewTicket(_otherCashier.Id, _guest.Id, [Garment(_shirt)]))).Ticket!;

        Assert.Equal(1, first.Folio);
        Assert.Equal(2, second.Folio);
        Assert.Equal(1, otherBranch.Folio);
    }

    [Fact]
    public async Task Folio_TicketsCreatedAtTheSameTime_GetDifferentFolios()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => CreateAsync(Garment(_shirt))));

        Assert.All(results, r => Assert.True(r.Succeeded));
        Assert.Equal([1, 2, 3, 4, 5], results.Select(r => r.Ticket!.Folio).Order());
    }

    [Fact]
    public async Task GarmentCodes_AreBranchLocalDateFolioAndSequence()
    {
        await CreateAsync(Garment(_jeans));
        var ticket = (await CreateAsync(Garment(_shirt), Garment(_shirt, _starch))).Ticket!;

        Assert.Equal(
            ["N1-20261126-000002-01", "N1-20261126-000002-02"],
            ticket.Garments.Select(g => g.Code));
    }

    [Fact]
    public async Task PublicOrderId_IsEightUnambiguousCharacters_AndUniquePerTicket()
    {
        var ids = new List<string>();
        for (var i = 0; i < 5; i++)
            ids.Add((await CreateAsync(Garment(_shirt))).Ticket!.PublicOrderId);

        Assert.All(ids, id => Assert.Matches("^[23456789ABCDEFGHJKMNPQRSTUVWXYZ]{8}$", id));
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    // ---------- What is refused ----------

    [Fact]
    public async Task Create_WithoutGarments_IsRefused()
    {
        Assert.Equal(TicketError.NoGarments, (await CreateAsync()).Error);
    }

    [Theory]
    [InlineData("marketing")]
    [InlineData("inactive")]
    [InlineData("unknown")]
    public async Task Create_ByMarketing_InactiveOrUnknownUser_IsRefused(string who)
    {
        var userId = who switch
        {
            "marketing" => _marketing.Id,
            "inactive" => _formerCashier.Id,
            _ => Guid.NewGuid(),
        };

        var result = await _tickets.CreateAsync(new NewTicket(userId, _guest.Id, [Garment(_shirt)]));

        Assert.Equal(TicketError.NotAllowed, result.Error);
    }

    [Fact]
    public async Task Create_ForAnInactiveOrUnknownGuest_IsRefused()
    {
        Assert.Equal(TicketError.GuestNotFound,
            (await _tickets.CreateAsync(new NewTicket(_cashier.Id, _formerGuest.Id, [Garment(_shirt)]))).Error);
        Assert.Equal(TicketError.GuestNotFound,
            (await _tickets.CreateAsync(new NewTicket(_cashier.Id, Guid.NewGuid(), [Garment(_shirt)]))).Error);
    }

    [Fact]
    public async Task Create_ProductWithoutABranchPrice_IsRefused()
    {
        Assert.Equal(TicketError.ProductNotAvailable, (await CreateAsync(Garment(_unpriced))).Error);
    }

    [Fact]
    public async Task Create_ProductOfAServiceTheBranchDoesNotOffer_IsRefused_EvenWithAPriceInItsList()   // ADR 0020
    {
        var ironing = new ServiceLine { Name = "Planchado" };
        var ironedShirt = new Product { ServiceLineId = ironing.Id, Name = "Camisa planchada", BasePrice = 30, CategoryId = _shirts.Id };
        await using (var db = _database.CreateDbContext())
        {
            db.ServiceLines.Add(ironing);
            db.Products.Add(ironedShirt);
            db.PriceListItems.Add(new PriceListItem
            {
                PriceListId = _north.Id, ProductId = ironedShirt.Id, Price = 30, EffectiveFromUtc = Now.AddDays(-1), SetByUserId = _marketing.Id,
            });
            await db.SaveChangesAsync();
        }

        Assert.Equal(TicketError.ProductNotAvailable, (await CreateAsync(Garment(ironedShirt))).Error);
    }

    [Fact]
    public async Task Create_InactiveProduct_IsRefused_EvenWithAPrice()
    {
        Assert.Equal(TicketError.ProductNotAvailable, (await CreateAsync(Garment(_oldCoat))).Error);
    }

    [Fact]
    public async Task Create_ModifierNotOfferedForThatProduct_IsRefused()
    {
        // Suela blanca is for sneakers, not shirts.
        Assert.Equal(TicketError.ModifierNotAllowed, (await CreateAsync(Garment(_shirt, _whiteSole))).Error);
    }

    [Fact]
    public async Task Create_TwoOptionsOfTheSameGroup_IsRefused()
    {
        // Almidón is one question: the cashier picks one level, not two.
        Assert.Equal(TicketError.MoreThanOneOptionPerGroup, (await CreateAsync(Garment(_shirt, _starch, _heavyStarch))).Error);
    }

    [Fact]
    public async Task Create_Refused_SavesNothing()
    {
        await CreateAsync(Garment(_shirt), Garment(_unpriced));

        await using var db = _database.CreateDbContext();
        Assert.False(await db.Tickets.AnyAsync());
        Assert.False(await db.Garments.AnyAsync());
        Assert.False(await db.AuditLogs.AnyAsync());
    }

    // ---------- Advance payment ----------

    private Shift OpenShift(Branch? branch = null)
    {
        using var db = _database.CreateDbContext();
        var shift = new Shift { BranchId = (branch ?? _branch).Id, UserId = _cashier.Id, OpeningCash = 500 };
        db.Shifts.Add(shift);
        db.SaveChanges();
        return shift;
    }

    private Task<TicketCreation> CreateWithAdvanceAsync(decimal amount, PaymentMethod method = PaymentMethod.Cash) =>
        _tickets.CreateAsync(new NewTicket(_cashier.Id, _guest.Id, [Garment(_shirt), Garment(_jeans)], new NewPayment(amount, method, Card: method == PaymentMethod.Card ? new CardDetails(CardType.Debit, CardBrand.Mastercard) : null)));

    [Fact]
    public async Task Create_WithACashAdvance_StoresWhatWasReceived_AndRefusesLessThanTheAmount()
    {
        OpenShift();

        var ok = await _tickets.CreateAsync(new NewTicket(_cashier.Id, _guest.Id, [Garment(_shirt)],
            new NewPayment(55, PaymentMethod.Cash, CashReceived: 100)));
        var wrong = await _tickets.CreateAsync(new NewTicket(_cashier.Id, _guest.Id, [Garment(_shirt)],
            new NewPayment(55, PaymentMethod.Cash, CashReceived: 50)));

        Assert.Equal(TicketError.InvalidCashReceived, wrong.Error);
        await using var db = _database.CreateDbContext();
        Assert.Equal(100m, (await db.Payments.SingleAsync(p => p.TicketId == ok.Ticket!.Id)).CashReceived);
    }

    [Fact]
    public async Task Create_WithAnAdvance_RecordsItOnTheOpenShift_AndLowersTheBalance()
    {
        var shift = OpenShift();

        var ticket = (await CreateWithAdvanceAsync(50, PaymentMethod.Card)).Ticket!; // total 55 + 60 = 115

        Assert.Equal(115m, ticket.Total);
        Assert.Equal(65m, ticket.BalanceDue);
        Assert.Equal(shift.Id, ticket.ShiftId);
        await using var db = _database.CreateDbContext();
        var payment = await db.Payments.SingleAsync();
        Assert.Equal(ticket.Id, payment.TicketId);
        Assert.Equal(shift.Id, payment.ShiftId);
        Assert.Equal(_cashier.Id, payment.UserId);
        Assert.Equal(50m, payment.Amount);
        Assert.Equal(PaymentMethod.Card, payment.Method);
        Assert.Equal(PaymentType.Advance, payment.Type);
        Assert.Equal(Now, payment.PaidAtUtc);
        Assert.Equal(65m, (await db.Tickets.SingleAsync()).BalanceDue);
        Assert.Single(await db.AuditLogs.Where(a => a.Action == "PAYMENT_RECEIVED").ToListAsync());
    }

    [Fact]
    public async Task Create_PaidInFull_OwesNothing()
    {
        OpenShift();

        Assert.Equal(0m, (await CreateWithAdvanceAsync(115)).Ticket!.BalanceDue);
    }

    [Fact]
    public async Task Create_WithoutAPayment_NeedsNoShift()
    {
        Assert.True((await CreateAsync(Garment(_shirt))).Succeeded);
    }

    [Fact]
    public async Task Create_WithAnAdvance_WithoutAnOpenShift_IsRefused_AndNothingIsSaved()
    {
        OpenShift(_otherBranch); // another branch's drawer does not count

        var result = await CreateWithAdvanceAsync(50);

        Assert.Equal(TicketError.NoOpenShift, result.Error);
        await using var db = _database.CreateDbContext();
        Assert.Empty(await db.Tickets.ToListAsync());
        Assert.Empty(await db.Payments.ToListAsync());
    }

    [Fact]
    public async Task Create_WithAnAdvanceAboveTheTotal_IsRefused()
    {
        OpenShift();

        Assert.Equal(TicketError.PaymentExceedsTotal, (await CreateWithAdvanceAsync(115.01m)).Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(10.001)]
    public async Task Create_WithAnInvalidAdvance_IsRefused(decimal amount)
    {
        OpenShift();

        Assert.Equal(TicketError.InvalidPayment, (await CreateWithAdvanceAsync(amount)).Error);
    }

    [Theory]
    [InlineData(PaymentMethod.Wallet)]
    public async Task Create_WithAnAdvanceByAMethodNotAcceptedYet_IsRefused(PaymentMethod method)
    {
        OpenShift();

        Assert.Equal(TicketError.PaymentMethodNotAccepted, (await CreateWithAdvanceAsync(50, method)).Error);
    }

    [Fact]
    public async Task Create_WithACardAdvance_RecordsTypeAndBrand_AndRefusesItWithout()
    {
        OpenShift();

        var withCard = (await CreateWithAdvanceAsync(50, PaymentMethod.Card)).Ticket!;
        var withoutCard = await _tickets.CreateAsync(new NewTicket(_cashier.Id, _guest.Id, [Garment(_shirt)], new NewPayment(10, PaymentMethod.Card)));

        Assert.Equal(TicketError.CardDetailsRequired, withoutCard.Error);
        await using var db = _database.CreateDbContext();
        var payment = await db.Payments.SingleAsync();
        Assert.Equal(withCard.Id, payment.TicketId);
        Assert.Equal((CardType.Debit, CardBrand.Mastercard), (payment.CardType!.Value, payment.CardBrand!.Value));
    }

    [Fact]
    public async Task Create_TheCashierCanRecordThePaymentAsASettlement()
    {
        OpenShift();

        await _tickets.CreateAsync(new NewTicket(_cashier.Id, _guest.Id, [Garment(_shirt), Garment(_jeans)],
            new NewPayment(115, PaymentMethod.Cash, PaymentType.Settlement)));

        await using var db = _database.CreateDbContext();
        Assert.Equal(PaymentType.Settlement, (await db.Payments.SingleAsync()).Type);
    }

    [Fact]
    public async Task Get_IncludesThePayments_OldestFirst()
    {
        var shift = OpenShift();
        var ticket = (await CreateWithAdvanceAsync(50)).Ticket!;
        _clock.Advance(TimeSpan.FromDays(2));
        await new PaymentService(_database, _clock).PayAsync(_cashier.Id, ticket.Id, new NewPayment(65, PaymentMethod.Cash));

        var saved = await _tickets.GetAsync(ticket.Id);

        Assert.Equal([PaymentType.Advance, PaymentType.Settlement], saved!.Payments.Select(p => p.Type));
        Assert.Equal(0m, saved.BalanceDue);
    }

    // ---------- Finding a ticket ----------

    [Fact]
    public async Task Find_ByOrderNumber_IgnoringCaseAndSpaces()
    {
        var ticket = (await CreateAsync(Garment(_shirt))).Ticket!;
        await CreateAsync(Garment(_jeans));

        var found = await _tickets.FindAsync(_branch.Id, $"  {ticket.PublicOrderId.ToLowerInvariant()} ");

        Assert.Equal(ticket.Id, Assert.Single(found).Id);
        Assert.Equal("Ana López", found[0].Guest!.FullName);
    }

    [Theory]
    [InlineData("2")]
    [InlineData("000002")]
    public async Task Find_ByFolio(string query)
    {
        await CreateAsync(Garment(_shirt));
        var second = (await CreateAsync(Garment(_jeans))).Ticket!;

        Assert.Equal(second.Id, Assert.Single(await _tickets.FindAsync(_branch.Id, query)).Id);
    }

    [Fact]
    public async Task Find_ByGuestPhone_ReturnsTheirTickets_NewestFirst()
    {
        var first = (await CreateAsync(Garment(_shirt))).Ticket!;
        _clock.Advance(TimeSpan.FromHours(1));
        var second = (await CreateAsync(Garment(_jeans))).Ticket!;

        var found = await _tickets.FindAsync(_branch.Id, "55 1234 5678");

        Assert.Equal([second.Id, first.Id], found.Select(t => t.Id));
    }

    [Fact]
    public async Task Find_OnlyLooksInTheBranch()
    {
        var ticket = (await CreateAsync(Garment(_shirt))).Ticket!;

        Assert.Empty(await _tickets.FindAsync(_otherBranch.Id, ticket.PublicOrderId));
        Assert.Empty(await _tickets.FindAsync(_otherBranch.Id, "1"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ZZZZZZZZ")]
    [InlineData("99")]
    public async Task Find_WithNoMatch_ReturnsNothing(string query)
    {
        await CreateAsync(Garment(_shirt));

        Assert.Empty(await _tickets.FindAsync(_branch.Id, query));
    }

    // ---------- Reading a ticket ----------

    [Fact]
    public async Task Get_ReturnsGuestGarmentsProductsAndExtras_InLabelOrder()
    {
        var created = (await CreateAsync(Garment(_jeans), Garment(_shirt, _starch))).Ticket!;

        var ticket = await _tickets.GetAsync(created.Id);

        Assert.Equal("Ana López", ticket!.Guest!.FullName);
        Assert.Equal(["Jeans", "Camisa"], ticket.Garments.Select(g => g.Product!.Name));
        Assert.Equal(["Almidón"], ticket.Garments[1].Modifiers.Select(m => m.Modifier!.Name));
        Assert.Equal("Almidón", ticket.Garments[1].Modifiers[0].Modifier!.Group!.Name);
    }

    [Fact]
    public async Task Get_UnknownTicket_ReturnsNull()
    {
        Assert.Null(await _tickets.GetAsync(Guid.NewGuid()));
    }

    // ---------- Tickets list ----------

    [Fact]
    public async Task List_ShowsTheBranchsTickets_NewestFirst_WithGuestGarmentsAndBalance()
    {
        OpenShift();
        var older = (await CreateAsync(Garment(_shirt), Garment(_jeans))).Ticket!;   // 55 + 60
        _clock.Advance(TimeSpan.FromHours(1));
        var newer = (await _tickets.CreateAsync(new NewTicket(_cashier.Id, _guest.Id, [Garment(_shirt)],
            new NewPayment(20, PaymentMethod.Cash)))).Ticket!;

        var list = await _tickets.ListAsync(_cashier.Id, new TicketFilter());

        Assert.Equal([newer.Id, older.Id], list!.Rows.Select(r => r.Id));
        var row = list.Rows[1];
        Assert.Equal((older.Folio, older.PublicOrderId, "Ana López", 2, 115m, 115m, TicketStatus.Received),
            (row.Folio, row.PublicOrderId, row.GuestName, row.Garments, row.Total, row.BalanceDue, row.Status));
        Assert.Equal(35m, list.Rows[0].BalanceDue);
    }

    [Fact]
    public async Task List_Totals_CountTicketsSalesPendingAndGarments_LeavingOutCancelled()
    {
        OpenShift();
        await CreateAsync(Garment(_shirt), Garment(_jeans));                              // 115, owes 115
        await _tickets.CreateAsync(new NewTicket(_cashier.Id, _guest.Id, [Garment(_shirt)],
            new NewPayment(55, PaymentMethod.Cash)));                                    // 55, paid
        var cancelled = (await CreateAsync(Garment(_jeans))).Ticket!;
        await using (var db = _database.CreateDbContext())
        {
            (await db.Tickets.SingleAsync(t => t.Id == cancelled.Id)).Status = TicketStatus.Cancelled;
            await db.SaveChangesAsync();
        }

        var list = (await _tickets.ListAsync(_cashier.Id, new TicketFilter()))!;

        Assert.Equal(3, list.Rows.Count); // the cancelled ticket is listed, with its status
        Assert.Equal((2, 170m, 115m, 3), (list.Tickets, list.Sales, list.Pending, list.Garments));
    }

    [Fact]
    public async Task List_FromADate_LeavesOutOlderTickets_AndOtherBranches()
    {
        var old = (await CreateAsync(Garment(_shirt))).Ticket!;
        _clock.Advance(TimeSpan.FromDays(10));
        var recent = (await CreateAsync(Garment(_jeans))).Ticket!;
        await _tickets.CreateAsync(new NewTicket(_otherCashier.Id, _guest.Id, [Garment(_shirt)]));

        var list = (await _tickets.ListAsync(_cashier.Id, new TicketFilter(FromUtc: Now.AddDays(-1))))!;

        Assert.Equal([recent.Id], list.Rows.Select(r => r.Id));
        Assert.Equal(2, (await _tickets.ListAsync(_cashier.Id, new TicketFilter()))!.Rows.Count);
        Assert.DoesNotContain(old.Id, list.Rows.Select(r => r.Id));
    }

    [Fact]
    public async Task List_UntilADate_LeavesOutNewerTickets()
    {
        var old = (await CreateAsync(Garment(_shirt))).Ticket!;
        _clock.Advance(TimeSpan.FromDays(10));
        await CreateAsync(Garment(_jeans));

        var list = (await _tickets.ListAsync(_cashier.Id, new TicketFilter(ToUtc: Now.AddDays(-1))))!;

        Assert.Equal([old.Id], list.Rows.Select(r => r.Id));
        Assert.Equal(1, list.Tickets);
    }

    [Fact]
    public async Task List_ByNumber_FindsTheFolio_OrPartOfTheOrderNumber_AnyCase()
    {
        var first = (await CreateAsync(Garment(_shirt))).Ticket!;
        var second = (await CreateAsync(Garment(_jeans))).Ticket!;

        var byFolio = (await _tickets.ListAsync(_cashier.Id, new TicketFilter(Number: $"  {second.Folio:D6} ")))!;
        var byOrder = (await _tickets.ListAsync(_cashier.Id, new TicketFilter(Number: first.PublicOrderId[2..7].ToLowerInvariant())))!;

        Assert.Equal([second.Id], byFolio.Rows.Select(r => r.Id));
        Assert.Contains(first.Id, byOrder.Rows.Select(r => r.Id));
    }

    [Fact]
    public async Task List_ByGuest_FindsPartOfTheName_AnyCase_OrPartOfThePhone()
    {
        var other = new Guest { Phone = "3311112222", FullName = "Bruno Díaz" };
        await using (var db = _database.CreateDbContext())
        {
            db.Guests.Add(other);
            await db.SaveChangesAsync();
        }
        var ana = (await CreateAsync(Garment(_shirt))).Ticket!;
        var bruno = (await _tickets.CreateAsync(new NewTicket(_cashier.Id, other.Id, [Garment(_shirt)]))).Ticket!;

        Assert.Equal([ana.Id], (await _tickets.ListAsync(_cashier.Id, new TicketFilter(Guest: "lópez")))!.Rows.Select(r => r.Id));
        Assert.Equal([bruno.Id], (await _tickets.ListAsync(_cashier.Id, new TicketFilter(Guest: "33 1111")))!.Rows.Select(r => r.Id));
    }

    [Fact]
    public async Task List_ByStatusAndBalance()
    {
        OpenShift();
        var owing = (await CreateAsync(Garment(_shirt))).Ticket!;
        var paid = (await _tickets.CreateAsync(new NewTicket(_cashier.Id, _guest.Id, [Garment(_shirt)],
            new NewPayment(55, PaymentMethod.Cash)))).Ticket!;
        var cancelled = (await CreateAsync(Garment(_jeans))).Ticket!;
        await using (var db = _database.CreateDbContext())
        {
            (await db.Tickets.SingleAsync(t => t.Id == cancelled.Id)).Status = TicketStatus.Cancelled;
            await db.SaveChangesAsync();
        }

        var cancelledOnly = (await _tickets.ListAsync(_cashier.Id, new TicketFilter(Status: TicketStatus.Cancelled)))!;
        var owingOnly = (await _tickets.ListAsync(_cashier.Id, new TicketFilter(Balance: BalanceFilter.Owing)))!;
        var paidOnly = (await _tickets.ListAsync(_cashier.Id, new TicketFilter(Balance: BalanceFilter.Paid)))!;

        Assert.Equal([cancelled.Id], cancelledOnly.Rows.Select(r => r.Id));
        Assert.Equal(0, cancelledOnly.Tickets); // the cards never count cancelled tickets
        Assert.Equal([owing.Id], owingOnly.Rows.Select(r => r.Id)); // a cancelled ticket owes nothing
        Assert.Equal([paid.Id], paidOnly.Rows.Select(r => r.Id));
    }

    [Fact]
    public async Task List_IsForActiveBranchStaff()
    {
        Assert.NotNull(await _tickets.ListAsync(_cashier.Id, new TicketFilter()));
        Assert.Null(await _tickets.ListAsync(_marketing.Id, new TicketFilter()));
        Assert.Null(await _tickets.ListAsync(_formerCashier.Id, new TicketFilter()));
    }

    [Fact]
    public async Task Get_IncludesEachGarmentsServiceLine()
    {
        var ticket = (await CreateAsync(Garment(_shirt))).Ticket!;

        var saved = await _tickets.GetAsync(ticket.Id);

        Assert.Equal("Tintorería", saved!.Garments.Single().Product!.ServiceLine!.Name);
    }

    // ---------- Deliveries list ----------

    private async Task SetStatusAsync(Ticket ticket, TicketStatus status)
    {
        await using var db = _database.CreateDbContext();
        (await db.Tickets.SingleAsync(t => t.Id == ticket.Id)).Status = status;
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Deliveries_ListOnlyTheBranchsReadyTickets_NewestFirst()
    {
        var received = (await CreateAsync(Garment(_shirt))).Ticket!;
        var inProcess = (await CreateAsync(Garment(_shirt))).Ticket!;
        var ready = (await CreateAsync(Garment(_jeans))).Ticket!;
        var delivered = (await CreateAsync(Garment(_shirt))).Ticket!;
        var cancelled = (await CreateAsync(Garment(_shirt))).Ticket!;
        _clock.Advance(TimeSpan.FromMinutes(1));
        var newest = (await CreateAsync(Garment(_shirt))).Ticket!;
        var otherBranch = (await _tickets.CreateAsync(new NewTicket(_otherCashier.Id, _guest.Id, [Garment(_shirt)]))).Ticket!;
        await SetStatusAsync(inProcess, TicketStatus.InProcess);
        await SetStatusAsync(ready, TicketStatus.Ready);
        await SetStatusAsync(newest, TicketStatus.Ready);
        await SetStatusAsync(otherBranch, TicketStatus.Ready);
        await SetStatusAsync(delivered, TicketStatus.Delivered);
        await SetStatusAsync(cancelled, TicketStatus.Cancelled);

        var list = (await _tickets.ListForDeliveryAsync(_cashier.Id, new TicketFilter()))!;

        Assert.Equal([newest.Id, ready.Id], list.Rows.Select(r => r.Id));
        Assert.DoesNotContain(received.Id, list.Rows.Select(r => r.Id));
    }

    [Fact]
    public async Task Deliveries_Cards_CountReadyWithBalancePaidAndGarments()
    {
        OpenShift();
        var owes = (await CreateAsync(Garment(_shirt), Garment(_jeans))).Ticket!;
        var paid = (await _tickets.CreateAsync(new NewTicket(_cashier.Id, _guest.Id, [Garment(_shirt)],
            new NewPayment(55, PaymentMethod.Cash)))).Ticket!;
        await CreateAsync(Garment(_jeans));                                              // still in Recepción
        var delivered = (await CreateAsync(Garment(_jeans))).Ticket!;
        await SetStatusAsync(owes, TicketStatus.Ready);
        await SetStatusAsync(paid, TicketStatus.Ready);
        await SetStatusAsync(delivered, TicketStatus.Delivered);

        var list = (await _tickets.ListForDeliveryAsync(_cashier.Id, new TicketFilter()))!;

        Assert.Equal((2, 1, 1, 3), (list.ToDeliver, list.WithBalance, list.Paid, list.Garments));
    }

    [Fact]
    public async Task Deliveries_UseTheSearch()
    {
        var first = (await CreateAsync(Garment(_shirt))).Ticket!;
        var second = (await CreateAsync(Garment(_jeans))).Ticket!;
        await SetStatusAsync(first, TicketStatus.Ready);
        await SetStatusAsync(second, TicketStatus.Ready);

        var list = (await _tickets.ListForDeliveryAsync(_cashier.Id, new TicketFilter(Number: first.Folio.ToString())))!;

        Assert.Equal([first.Id], list.Rows.Select(r => r.Id));
        Assert.Equal(1, list.ToDeliver);
    }

    [Fact]
    public async Task Deliveries_AreForActiveBranchStaff()
    {
        Assert.NotNull(await _tickets.ListForDeliveryAsync(_cashier.Id, new TicketFilter()));
        Assert.Null(await _tickets.ListForDeliveryAsync(_marketing.Id, new TicketFilter()));
        Assert.Null(await _tickets.ListForDeliveryAsync(_formerCashier.Id, new TicketFilter()));
    }

    // ---------- Pages (10 rows each) ----------

    private async Task<List<Guid>> TwelveTicketsNewestFirstAsync()
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 12; i++)
        {
            ids.Add((await CreateAsync(Garment(_shirt))).Ticket!.Id);
            _clock.Advance(TimeSpan.FromMinutes(1));
        }
        ids.Reverse();
        return ids;
    }

    [Fact]
    public async Task List_ShowsTenTicketsPerPage_AndTheCardsCountEveryPage()
    {
        var newestFirst = await TwelveTicketsNewestFirstAsync();

        var first = (await _tickets.ListAsync(_cashier.Id, new TicketFilter()))!;
        var second = (await _tickets.ListAsync(_cashier.Id, new TicketFilter(), page: 2))!;

        Assert.Equal(newestFirst.Take(10), first.Rows.Select(r => r.Id));
        Assert.Equal(newestFirst.Skip(10), second.Rows.Select(r => r.Id));
        Assert.Equal((12, 1, 2), (first.Total, first.Page, second.Page));
        Assert.Equal((12, 12), (first.Tickets, second.Tickets));
    }

    [Fact]
    public async Task List_PastTheLastPage_ShowsTheLastPage()
    {
        var newestFirst = await TwelveTicketsNewestFirstAsync();

        var list = (await _tickets.ListAsync(_cashier.Id, new TicketFilter(), page: 9))!;

        Assert.Equal(2, list.Page);
        Assert.Equal(newestFirst.Skip(10), list.Rows.Select(r => r.Id));
    }

    [Fact]
    public async Task Deliveries_ShowTenTicketsPerPage()
    {
        var newestFirst = await TwelveTicketsNewestFirstAsync();
        await using (var db = _database.CreateDbContext())
        {
            await db.Tickets.ExecuteUpdateAsync(t => t.SetProperty(x => x.Status, TicketStatus.Ready));
        }

        var first = (await _tickets.ListForDeliveryAsync(_cashier.Id, new TicketFilter()))!;
        var second = (await _tickets.ListForDeliveryAsync(_cashier.Id, new TicketFilter(), page: 2))!;

        Assert.Equal(newestFirst.Take(10), first.Rows.Select(r => r.Id));
        Assert.Equal(newestFirst.Skip(10), second.Rows.Select(r => r.Id));
        Assert.Equal((12, 12, 2), (first.Total, second.ToDeliver, second.Page));
    }
}

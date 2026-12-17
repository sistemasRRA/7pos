using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using SevenPos.Core.Cash;
using SevenPos.Core.Catalog;
using SevenPos.Core.Common;
using SevenPos.Core.Guests;
using SevenPos.Core.Organization;
using SevenPos.Core.Promotions;
using SevenPos.Core.Tickets;

namespace SevenPos.Core.Tests;

/// <summary>
/// Promotions and coupons on a new ticket: the cashier selects promotions or types a code, and each customer
/// gets each promotion once (docs/features/promotions.md, ADR 0019, spec 2026-12-16).
/// </summary>
public class TicketPromotionTests : IDisposable
{
    private readonly TestDatabase _database = new();
    // Monday 14 December 2026, noon in Mexico City.
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 14, 18, 0, 0, TimeSpan.Zero));
    private readonly TicketService _tickets;
    private readonly PromotionService _promotions;

    private readonly PriceList _listA = new() { Name = "Lista A", Tier = PriceTier.A };
    private readonly Branch _branch, _otherBranch;
    private readonly ServiceLine _dryCleaning = new() { Name = "Tintorería", SortOrder = 1 };
    private readonly ServiceLine _ironing = new() { Name = "Planchado", SortOrder = 2 };
    private readonly Category _clothes = new() { Name = "Prendas" };
    private readonly Product _shirt, _coat, _ironedShirt;
    private readonly User _cashier, _otherCashier, _marketing;
    private readonly Guest _guest = new() { Phone = "5512345678", FullName = "Ana López" };
    private readonly Guest _otherGuest = new() { Phone = "5587654321", FullName = "Luis Pérez" };

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;
    private DateOnly Today => BusinessTime.Today(_clock);

    public TicketPromotionTests()
    {
        _tickets = new TicketService(_database, new PriceListService(_database, _clock), _clock);
        _promotions = new PromotionService(_database, _clock);
        _branch = new Branch { Name = "Santa Fe", Code = "SFE", Services = TestBranches.Selling(_listA, _dryCleaning, _ironing) };
        _otherBranch = new Branch { Name = "Leones", Code = "LEO", Services = TestBranches.Selling(_listA, _dryCleaning, _ironing) };
        _shirt = new Product { ServiceLineId = _dryCleaning.Id, CategoryId = _clothes.Id, Name = "CAMISA", BasePrice = 100 };
        _coat = new Product { ServiceLineId = _dryCleaning.Id, CategoryId = _clothes.Id, Name = "ABRIGO", BasePrice = 200 };
        _ironedShirt = new Product { ServiceLineId = _ironing.Id, CategoryId = _clothes.Id, Name = "CAMISA", BasePrice = 50 };
        _cashier = new User { Name = "Carlos", PinHash = "x", Role = UserRole.Cashier, BranchId = _branch.Id };
        _otherCashier = new User { Name = "Olga", PinHash = "x", Role = UserRole.Cashier, BranchId = _otherBranch.Id };
        _marketing = new User { Name = "Mónica", PinHash = "x", Role = UserRole.Marketing, BranchId = _branch.Id };

        using var db = _database.CreateDbContext();
        db.PriceLists.Add(_listA);
        db.Branches.AddRange(_branch, _otherBranch);
        db.ServiceLines.AddRange(_dryCleaning, _ironing);
        db.Categories.Add(_clothes);
        db.Products.AddRange(_shirt, _coat, _ironedShirt);
        db.Users.AddRange(_cashier, _otherCashier, _marketing);
        db.Guests.AddRange(_guest, _otherGuest);
        foreach (var product in new[] { _shirt, _coat, _ironedShirt })
            db.PriceListItems.Add(new PriceListItem
            {
                PriceListId = _listA.Id, ProductId = product.Id, Price = product.BasePrice, EffectiveFromUtc = Now.AddDays(-1), SetByUserId = _marketing.Id,
            });
        db.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    private Promotion Add(string name, PromotionType type, decimal? percent = null, bool combinable = true, Guid? branch = null,
        ValidDays days = ValidDays.All, bool enabled = true, PromotionScope scope = PromotionScope.Ticket, params Guid[] targets)
    {
        var promotion = new Promotion
        {
            Name = name, Type = type, Percent = percent, Combinable = combinable, BranchId = branch, Days = days, Enabled = enabled, Scope = scope,
            StartsOn = Today.AddDays(-1), EndsOn = Today.AddDays(1),
            Targets = targets.Select(t => scope == PromotionScope.Services ? new PromotionTarget { ServiceLineId = t } : new PromotionTarget { ProductId = t }).ToList(),
        };
        using var db = _database.CreateDbContext();
        db.Promotions.Add(promotion);
        db.SaveChanges();
        return promotion;
    }

    private Coupon AddCoupon(Promotion promotion, string code, int maxUses = 0, DateOnly? expiresOn = null, bool enabled = true)
    {
        var coupon = new Coupon { Code = code, PromotionId = promotion.Id, MaxUses = maxUses, ExpiresOn = expiresOn, Enabled = enabled };
        using var db = _database.CreateDbContext();
        db.Coupons.Add(coupon);
        db.SaveChanges();
        return coupon;
    }

    private Task<TicketCreation> CreateAsync(string? coupon = null, User? cashier = null, NewPayment? advance = null, Guest? guest = null,
        Promotion[]? selected = null, params Product[] products) =>
        _tickets.CreateAsync(new NewTicket((cashier ?? _cashier).Id, (guest ?? _guest).Id,
            products.Select(p => new NewGarment(p.Id, [])).ToList(), advance, coupon, (selected ?? []).Select(p => p.Id).ToList()));

    private async Task OpenShiftAsync()
    {
        await using var db = _database.CreateDbContext();
        db.Shifts.Add(new Shift { BranchId = _branch.Id, UserId = _cashier.Id, OpenedAtUtc = Now.AddHours(-2), OpeningCash = 500 });
        await db.SaveChangesAsync();
    }

    /// <summary>One cashier in each of four new branches, plus the two of the fixture.</summary>
    private async Task<List<User>> CashiersInSixBranchesAsync()
    {
        var cashiers = new List<User> { _cashier, _otherCashier };
        await using var db = _database.CreateDbContext();
        for (var i = 0; i < 4; i++)
        {
            var branch = new Branch { Name = $"Sucursal {i}", Code = $"S{i}", Services = TestBranches.Selling(_listA, _dryCleaning, _ironing) };
            var cashier = new User { Name = $"Cajero {i}", PinHash = "x", Role = UserRole.Cashier, BranchId = branch.Id };
            db.Branches.Add(branch);
            db.Users.Add(cashier);
            cashiers.Add(cashier);
        }
        await db.SaveChangesAsync();
        return cashiers;
    }

    // ---------- Selected promotions ----------

    [Fact]
    public async Task Create_WithASelectedPromotion_StoresTheDiscount_AndLowersTheTotal()
    {
        var promo = Add("Invierno 10%", PromotionType.PercentOff, 10);

        var result = await CreateAsync(selected: [promo], products: [_shirt, _coat]);

        var ticket = result.Ticket!;
        Assert.Equal((300m, 30m, 270m, 270m), (ticket.Subtotal, ticket.Discounts, ticket.Total, ticket.BalanceDue));
        var saved = await _tickets.GetAsync(ticket.Id);
        Assert.Equal([(promo.Id, "Invierno 10%", 30m)], saved!.DiscountLines.Select(d => (d.PromotionId, d.Description, d.Amount)));
    }

    [Fact]
    public async Task APromotionNotSelected_IsNotApplied()
    {
        Add("Invierno 10%", PromotionType.PercentOff, 10);

        var result = await CreateAsync(products: [_shirt]);

        Assert.Equal((0m, 100m), (result.Ticket!.Discounts, result.Ticket.Total));
    }

    [Fact]
    public async Task SelectingAPromotionSwitchedOff_OfAnotherBranch_OrOfAnotherDay_IsRefused()
    {
        var off = Add("Apagada", PromotionType.PercentOff, 10, enabled: false);
        var leones = Add("Leones", PromotionType.PercentOff, 10, branch: _otherBranch.Id);
        var tuesday = Add("Martes", PromotionType.PercentOff, 10, days: ValidDays.Tuesday);
        var coupon = Add("Apertura", PromotionType.Coupon, 10);

        foreach (var promo in new[] { off, leones, tuesday, coupon })
        {
            var result = await CreateAsync(selected: [promo], products: [_shirt]);
            Assert.Equal((TicketError.PromotionNotValid, DiscountIssue.NotValidNow, promo.Id), (result.Error!.Value, result.Issue!.Value, result.PromotionId!.Value));
        }
        Assert.Equal(10m, (await CreateAsync(cashier: _otherCashier, selected: [leones], products: [_shirt])).Ticket!.Discounts);
    }

    [Fact]
    public async Task ASelectedServicePromotion_AppliesOnlyToThatServicesGarments()
    {
        var promo = Add("Planchado 2x1", PromotionType.BuyTwoPayOne, scope: PromotionScope.Services, targets: _ironing.Id);

        var result = await CreateAsync(selected: [promo], products: [_shirt, _ironedShirt, _ironedShirt]);

        Assert.Equal((200m, 50m, 150m), (result.Ticket!.Subtotal, result.Ticket.Discounts, result.Ticket.Total));
    }

    [Fact]
    public async Task ASelectedPromotionThatGivesNothing_OrANonCombinableWithOthers_IsRefused()
    {
        var twoForOne = Add("Planchado 2x1", PromotionType.BuyTwoPayOne, scope: PromotionScope.Services, targets: _ironing.Id);
        var alone = Add("Solo 50%", PromotionType.PercentOff, 50, combinable: false);
        var winter = Add("Invierno 10%", PromotionType.PercentOff, 10);

        var nothing = await CreateAsync(selected: [twoForOne], products: [_shirt]);
        var together = await CreateAsync(selected: [alone, winter], products: [_shirt]);

        Assert.Equal((TicketError.PromotionNotValid, DiscountIssue.NotApplied, twoForOne.Id), (nothing.Error!.Value, nothing.Issue!.Value, nothing.PromotionId!.Value));
        Assert.Equal((TicketError.PromotionNotValid, DiscountIssue.NotApplied), (together.Error!.Value, together.Issue!.Value));
    }

    [Fact]
    public async Task CombinableSelectedPromotions_AddUp()
    {
        var coats = Add("Abrigos 50%", PromotionType.PercentOff, 50, scope: PromotionScope.Products, targets: _coat.Id);
        var winter = Add("Invierno 10%", PromotionType.PercentOff, 10);

        var ticket = (await CreateAsync(selected: [winter, coats], products: [_shirt, _coat])).Ticket!;

        // Coat 200 − 100 = 100; then 10% of 100 + 100 = 20.
        Assert.Equal((120m, 180m), (ticket.Discounts, ticket.Total));
    }

    // ---------- Once per customer ----------

    [Fact]
    public async Task ACustomerGetsEachPromotionOnce()
    {
        var promo = Add("Invierno 10%", PromotionType.PercentOff, 10);
        Assert.True((await CreateAsync(selected: [promo], products: [_shirt])).Succeeded);

        var again = await CreateAsync(selected: [promo], products: [_coat]);
        var otherGuest = await CreateAsync(guest: _otherGuest, selected: [promo], products: [_coat]);

        Assert.Equal((TicketError.PromotionNotValid, DiscountIssue.AlreadyUsed, promo.Id), (again.Error!.Value, again.Issue!.Value, again.PromotionId!.Value));
        Assert.Equal(20m, otherGuest.Ticket!.Discounts);
    }

    [Fact]
    public async Task ACustomerGetsACouponPromotionOnce_EvenWithAnotherCode()
    {
        var promo = Add("Apertura", PromotionType.Coupon, 10);
        AddCoupon(promo, "APERTURA1");
        AddCoupon(promo, "APERTURA2");
        Assert.True((await CreateAsync("APERTURA1", products: [_shirt])).Succeeded);

        var again = await CreateAsync("APERTURA2", products: [_shirt]);

        Assert.Equal((TicketError.CouponNotValid, DiscountIssue.AlreadyUsed), (again.Error!.Value, again.Issue!.Value));
        Assert.True((await CreateAsync("APERTURA1", guest: _otherGuest, products: [_shirt])).Succeeded);
    }

    [Fact]
    public async Task ACustomerAtSeveralTerminalsAtOnce_GetsThePromotionOnlyOnce()
    {
        var promo = Add("Invierno 10%", PromotionType.PercentOff, 10);
        // One cashier per branch: in one branch the folio's unique index would already make the tickets wait for each other.
        var cashiers = await CashiersInSixBranchesAsync();

        var results = await Task.WhenAll(cashiers.Select(c => CreateAsync(cashier: c, selected: [promo], products: [_shirt])));

        Assert.Single(results, r => r.Succeeded);
        Assert.All(results.Where(r => !r.Succeeded), r => Assert.Equal(DiscountIssue.AlreadyUsed, r.Issue));
    }

    // ---------- Coupons ----------

    [Fact]
    public async Task Create_WithACoupon_GivesItsPromotion_TypedInAnyCase_AndCountsAUse()
    {
        var promo = Add("Apertura", PromotionType.Coupon, 10);
        var coupon = AddCoupon(promo, "APERTURASAT");

        var result = await CreateAsync(" aperturasat ", products: [_shirt]);

        Assert.Equal(10m, result.Ticket!.Discounts);
        await using var db = _database.CreateDbContext();
        Assert.Equal(coupon.Id, (await db.TicketDiscounts.SingleAsync()).CouponId);
    }

    [Fact]
    public async Task Create_WithACouponThatDoesNotWork_IsRefused_SayingWhy()
    {
        var promo = Add("Apertura", PromotionType.Coupon, 10);
        AddCoupon(promo, "CADUCO", expiresOn: Today.AddDays(-1));
        AddCoupon(promo, "APAGADO", enabled: false);
        AddCoupon(promo, "UNAVEZ", maxUses: 1);
        Assert.True((await CreateAsync("UNAVEZ", guest: _otherGuest, products: [_shirt])).Succeeded);

        foreach (var (code, issue) in new[] { ("NOEXISTE", DiscountIssue.NotFound), ("CADUCO", DiscountIssue.Expired), ("APAGADO", DiscountIssue.Inactive), ("UNAVEZ", DiscountIssue.UsedUp) })
        {
            var result = await CreateAsync(code, products: [_shirt]);
            Assert.Equal((TicketError.CouponNotValid, issue), (result.Error!.Value, result.Issue!.Value));
        }
        await using var db = _database.CreateDbContext();
        Assert.Equal(1, await db.Tickets.CountAsync());
    }

    [Fact]
    public async Task ACouponOfAnotherBranch_OrWithANonCombinableSelection_IsRefused()
    {
        var leones = Add("Leones", PromotionType.Coupon, 10, branch: _otherBranch.Id);
        AddCoupon(leones, "LEONES");
        var small = Add("Cupón 5%", PromotionType.Coupon, 5);
        AddCoupon(small, "CINCO");
        var alone = Add("2x1", PromotionType.BuyTwoPayOne, combinable: false);

        Assert.Equal(DiscountIssue.NotValidNow, (await CreateAsync("LEONES", products: [_shirt])).Issue);
        var together = await CreateAsync("CINCO", selected: [alone], products: [_shirt, _shirt]);
        Assert.Equal((TicketError.CouponNotValid, DiscountIssue.NotApplied), (together.Error!.Value, together.Issue!.Value));
    }

    [Fact]
    public async Task TheLastUseOfACoupon_GoesToOnlyOneOfTicketsCreatedAtOnce()
    {
        var promo = Add("Apertura", PromotionType.Coupon, 10);
        AddCoupon(promo, "UNAVEZ", maxUses: 1);
        var cashiers = await CashiersInSixBranchesAsync();
        // Different customers, so only the coupon's last use is contested.
        var guests = new List<Guest>();
        await using (var db = _database.CreateDbContext())
        {
            for (var i = 0; i < cashiers.Count; i++) guests.Add(new Guest { Phone = $"551000000{i}", FullName = $"Cliente {i}" });
            db.Guests.AddRange(guests);
            await db.SaveChangesAsync();
        }

        var results = await Task.WhenAll(cashiers.Select((c, i) => CreateAsync("UNAVEZ", cashier: c, guest: guests[i], products: [_shirt])));

        Assert.Single(results, r => r.Succeeded);
        Assert.All(results.Where(r => !r.Succeeded), r => Assert.Equal(DiscountIssue.UsedUp, r.Issue));
        await using var check = _database.CreateDbContext();
        Assert.Equal(1, await check.TicketDiscounts.CountAsync());
    }

    [Fact]
    public async Task TheTicket_ListsItsDiscounts_InTheOrderTheyWereApplied()
    {
        var all = Add("A todo el ticket", PromotionType.PercentOff, 10);
        var coats = Add("Z abrigos", PromotionType.PercentOff, 50, scope: PromotionScope.Products, targets: _coat.Id);
        AddCoupon(Add("B cupón", PromotionType.Coupon, 10), "BCUPON");

        var ticket = (await CreateAsync("BCUPON", selected: [all, coats], products: [_shirt, _coat])).Ticket!;

        var saved = await _tickets.GetAsync(ticket.Id);
        // Coat 200 − 100 = 100; then 10% of 100 + 100 = 20; then 10% of 180 = 18.
        Assert.Equal([("Z abrigos", 100m), ("A todo el ticket", 20m), ("B cupón", 18m)],
            saved!.DiscountLines.Select(d => (d.Description, d.Amount)));
    }

    // ---------- Payment and preview ----------

    [Fact]
    public async Task TheAdvance_CanBeTheDiscountedTotal_ButNotMore()
    {
        var half = Add("Mitad", PromotionType.PercentOff, 50);
        await OpenShiftAsync();

        var tooMuch = await CreateAsync(advance: new NewPayment(60, PaymentMethod.Cash), selected: [half], products: [_shirt]);
        var exact = await CreateAsync(advance: new NewPayment(50, PaymentMethod.Cash), selected: [half], products: [_shirt]);

        Assert.Equal(TicketError.PaymentExceedsTotal, tooMuch.Error);
        Assert.Equal(0m, exact.Ticket!.BalanceDue);
    }

    [Fact]
    public async Task Preview_ListsTodaysPromotions_WithWhatEachTakesOff_AndTheSelectedDiscounts()
    {
        var coats = Add("Abrigos", PromotionType.PercentOff, 50, scope: PromotionScope.Products, targets: _coat.Id);
        Add("Planchado 2x1", PromotionType.BuyTwoPayOne, scope: PromotionScope.Services, targets: _ironing.Id);
        var used = Add("Bienvenida", PromotionType.PercentOff, 10);
        Add("Apagada", PromotionType.PercentOff, 10, enabled: false);
        var opening = Add("Apertura", PromotionType.Coupon, 10);
        AddCoupon(opening, "APERTURASAT");
        Assert.True((await CreateAsync(selected: [used], products: [_shirt])).Succeeded);
        PricedGarment[] garments = [new(0, _shirt.Id, _dryCleaning.Id, 100), new(1, _coat.Id, _dryCleaning.Id, 200)];

        var preview = await _promotions.PreviewAsync(_branch.Id, _guest.Id, garments, [coats.Id], "aperturasat");
        var wrong = await _promotions.PreviewAsync(_branch.Id, _guest.Id, garments, [], "NOEXISTE");

        // Coupon-type promotions are not listed: they come in through their code.
        Assert.Equal([("Abrigos", 100m, (DiscountIssue?)null), ("Bienvenida", 30m, DiscountIssue.AlreadyUsed), ("Planchado 2x1", 0m, DiscountIssue.NotApplied)],
            preview.Options.Select(o => (o.Promotion.Name, o.Amount, o.Issue)));
        Assert.Equal([("Abrigos", 100m), ("Apertura", 20m)], preview.Discounts.Select(d => (d.Promotion.Name, d.Amount)));
        Assert.Null(preview.CouponIssue);
        Assert.Equal(DiscountIssue.NotFound, wrong.CouponIssue);
        Assert.Empty(wrong.Discounts);
    }

    [Fact]
    public async Task Preview_GivesTheCouponsPromotion_AndWhatItTakesOffAlone_EvenWhenTheSelectionPushesItOut()
    {
        var bigger = Add("Mitad", PromotionType.PercentOff, 50, combinable: false);
        var opening = Add("Apertura", PromotionType.Coupon, 20, combinable: false);
        AddCoupon(opening, "APERTURA");
        PricedGarment[] garments = [new(0, _shirt.Id, _dryCleaning.Id, 100)];

        var alone = await _promotions.PreviewAsync(_branch.Id, _guest.Id, garments, [], "apertura");
        var pushedOut = await _promotions.PreviewAsync(_branch.Id, _guest.Id, garments, [bigger.Id], "APERTURA");
        var none = await _promotions.PreviewAsync(_branch.Id, _guest.Id, garments, [bigger.Id], null);
        var wrong = await _promotions.PreviewAsync(_branch.Id, _guest.Id, garments, [], "NOEXISTE");

        Assert.Equal(("Apertura", 20m, (DiscountIssue?)null), (alone.CouponOption!.Promotion.Name, alone.CouponOption.Amount, alone.CouponOption.Issue));
        // Both are non-combinable: the bigger one goes alone, and the coupon still says what it would take off by itself.
        Assert.Equal([("Mitad", 50m)], pushedOut.Discounts.Select(d => (d.Promotion.Name, d.Amount)));
        Assert.Equal(DiscountIssue.NotApplied, pushedOut.CouponIssue);
        Assert.Equal(("Apertura", 20m, (DiscountIssue?)null), (pushedOut.CouponOption!.Promotion.Name, pushedOut.CouponOption.Amount, pushedOut.CouponOption.Issue));
        Assert.Null(none.CouponOption);
        Assert.Null(wrong.CouponOption);
    }

    [Fact]
    public async Task Preview_CouponThatGivesNothingToTheseGarments_IsNotApplied_Alone()
    {
        var coats = Add("Abrigos cupón", PromotionType.Coupon, 20, scope: PromotionScope.Products, targets: _coat.Id);
        AddCoupon(coats, "ABRIGO");

        var preview = await _promotions.PreviewAsync(_branch.Id, _guest.Id, [new(0, _shirt.Id, _dryCleaning.Id, 100)], [], "ABRIGO");

        Assert.Equal(DiscountIssue.NotApplied, preview.CouponIssue);
        Assert.Equal((0m, (DiscountIssue?)DiscountIssue.NotApplied), (preview.CouponOption!.Amount, preview.CouponOption.Issue));
    }
}

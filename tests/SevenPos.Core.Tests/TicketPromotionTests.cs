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

/// <summary>Promotions and coupons on a new ticket (docs/features/promotions.md, ADR 0019).</summary>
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

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;
    private DateOnly Today => BusinessTime.Today(_clock);

    public TicketPromotionTests()
    {
        _tickets = new TicketService(_database, new PriceListService(_database, _clock), _clock);
        _promotions = new PromotionService(_database, _clock);
        _branch = new Branch { Name = "Santa Fe", Code = "SFE", PriceListId = _listA.Id };
        _otherBranch = new Branch { Name = "Leones", Code = "LEO", PriceListId = _listA.Id };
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
        db.Guests.Add(_guest);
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

    private Task<TicketCreation> CreateAsync(string? coupon = null, User? cashier = null, NewPayment? advance = null, params Product[] products) =>
        _tickets.CreateAsync(new NewTicket((cashier ?? _cashier).Id, _guest.Id,
            products.Select(p => new NewGarment(p.Id, [])).ToList(), advance, coupon));

    private async Task OpenShiftAsync()
    {
        await using var db = _database.CreateDbContext();
        db.Shifts.Add(new Shift { BranchId = _branch.Id, UserId = _cashier.Id, OpenedAtUtc = Now.AddHours(-2), OpeningCash = 500 });
        await db.SaveChangesAsync();
    }

    // ---------- Promotions on a new ticket ----------

    [Fact]
    public async Task Create_WithACurrentPromotion_StoresTheDiscount_AndLowersTheTotal()
    {
        var promo = Add("Invierno 10%", PromotionType.PercentOff, 10);

        var result = await CreateAsync(products: [_shirt, _coat]);

        var ticket = result.Ticket!;
        Assert.Equal((300m, 30m, 270m, 270m), (ticket.Subtotal, ticket.Discounts, ticket.Total, ticket.BalanceDue));
        var saved = await _tickets.GetAsync(ticket.Id);
        Assert.Equal([(promo.Id, "Invierno 10%", 30m)], saved!.DiscountLines.Select(d => (d.PromotionId, d.Description, d.Amount)));
    }

    [Fact]
    public async Task Create_IgnoresPromotionsSwitchedOff_OfAnotherBranch_OrOfAnotherDay()
    {
        Add("Apagada", PromotionType.PercentOff, 10, enabled: false);
        Add("Leones", PromotionType.PercentOff, 10, branch: _otherBranch.Id);
        Add("Martes", PromotionType.PercentOff, 10, days: ValidDays.Tuesday);

        var result = await CreateAsync(products: [_shirt]);

        Assert.Equal(0m, result.Ticket!.Discounts);
        Assert.Equal(10m, (await CreateAsync(cashier: _otherCashier, products: [_shirt])).Ticket!.Discounts);
    }

    [Fact]
    public async Task Create_AppliesAServicePromotion_OnlyToThatServicesGarments()
    {
        Add("Planchado 2x1", PromotionType.BuyTwoPayOne, scope: PromotionScope.Services, targets: _ironing.Id);

        var result = await CreateAsync(products: [_shirt, _ironedShirt, _ironedShirt]);

        Assert.Equal((200m, 50m, 150m), (result.Ticket!.Subtotal, result.Ticket.Discounts, result.Ticket.Total));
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
    public async Task CouponPromotions_ApplyOnlyWithACode()
    {
        Add("Apertura", PromotionType.Coupon, 10);

        Assert.Equal(0m, (await CreateAsync(products: [_shirt])).Ticket!.Discounts);
    }

    [Fact]
    public async Task Create_WithACouponThatDoesNotWork_IsRefused_SayingWhy()
    {
        var promo = Add("Apertura", PromotionType.Coupon, 10);
        AddCoupon(promo, "CADUCO", expiresOn: Today.AddDays(-1));
        AddCoupon(promo, "APAGADO", enabled: false);
        var usedUp = AddCoupon(promo, "UNAVEZ", maxUses: 1);
        Assert.True((await CreateAsync("UNAVEZ", products: [_shirt])).Succeeded);

        foreach (var (code, error) in new[] { ("NOEXISTE", CouponError.NotFound), ("CADUCO", CouponError.Expired), ("APAGADO", CouponError.Inactive), ("UNAVEZ", CouponError.UsedUp) })
        {
            var result = await CreateAsync(code, products: [_shirt]);
            Assert.Equal((TicketError.CouponNotValid, error), (result.Error!.Value, result.CouponError!.Value));
        }
        await using var db = _database.CreateDbContext();
        Assert.Equal(1, await db.Tickets.CountAsync());
    }

    [Fact]
    public async Task ACouponOfAnotherBranch_OrBeatenByANonCombinablePromotion_IsRefused()
    {
        var leones = Add("Leones", PromotionType.Coupon, 10, branch: _otherBranch.Id);
        AddCoupon(leones, "LEONES");
        var small = Add("Cupón 5%", PromotionType.Coupon, 5);
        AddCoupon(small, "CINCO");
        Add("2x1", PromotionType.BuyTwoPayOne, combinable: false);

        Assert.Equal(CouponError.NotValidNow, (await CreateAsync("LEONES", products: [_shirt])).CouponError);
        Assert.Equal(CouponError.NotApplied, (await CreateAsync("CINCO", products: [_shirt, _shirt])).CouponError);
    }

    [Fact]
    public async Task TheLastUseOfACoupon_GoesToOnlyOneOfTicketsCreatedAtOnce()
    {
        var promo = Add("Apertura", PromotionType.Coupon, 10);
        AddCoupon(promo, "UNAVEZ", maxUses: 1);
        // One cashier per branch: in one branch the folio's unique index would already make the tickets wait for each other.
        var cashiers = new List<User> { _cashier, _otherCashier };
        await using (var setup = _database.CreateDbContext())
        {
            for (var i = 0; i < 4; i++)
            {
                var branch = new Branch { Name = $"Sucursal {i}", Code = $"S{i}", PriceListId = _listA.Id };
                var cashier = new User { Name = $"Cajero {i}", PinHash = "x", Role = UserRole.Cashier, BranchId = branch.Id };
                setup.Branches.Add(branch);
                setup.Users.Add(cashier);
                cashiers.Add(cashier);
            }
            await setup.SaveChangesAsync();
        }

        var results = await Task.WhenAll(cashiers.Select(c => CreateAsync("UNAVEZ", cashier: c, products: [_shirt])));

        Assert.Single(results, r => r.Succeeded);
        Assert.All(results.Where(r => !r.Succeeded), r => Assert.Equal(CouponError.UsedUp, r.CouponError));
        await using var db = _database.CreateDbContext();
        Assert.Equal(1, await db.TicketDiscounts.CountAsync());
    }

    [Fact]
    public async Task TheTicket_ListsItsDiscounts_InTheOrderTheyWereApplied()
    {
        Add("A todo el ticket", PromotionType.PercentOff, 10);
        Add("Z abrigos", PromotionType.PercentOff, 50, scope: PromotionScope.Products, targets: _coat.Id);
        AddCoupon(Add("B cupón", PromotionType.Coupon, 10), "BCUPON");

        var ticket = (await CreateAsync("BCUPON", products: [_shirt, _coat])).Ticket!;

        var saved = await _tickets.GetAsync(ticket.Id);
        // Coat 200 − 100 = 100; then 10% of 100 + 100 = 20; then 10% of 180 = 18.
        Assert.Equal([("Z abrigos", 100m), ("A todo el ticket", 20m), ("B cupón", 18m)],
            saved!.DiscountLines.Select(d => (d.Description, d.Amount)));
    }

    // ---------- Payment and preview ----------

    [Fact]
    public async Task TheAdvance_CanBeTheDiscountedTotal_ButNotMore()
    {
        Add("Mitad", PromotionType.PercentOff, 50);
        await OpenShiftAsync();

        var tooMuch = await CreateAsync(advance: new NewPayment(60, PaymentMethod.Cash), products: [_shirt]);
        var exact = await CreateAsync(advance: new NewPayment(50, PaymentMethod.Cash), products: [_shirt]);

        Assert.Equal(TicketError.PaymentExceedsTotal, tooMuch.Error);
        Assert.Equal(0m, exact.Ticket!.BalanceDue);
    }

    [Fact]
    public async Task Preview_ShowsTheDiscountsTheTicketWillGet()
    {
        Add("Abrigos", PromotionType.PercentOff, 50, scope: PromotionScope.Products, targets: _coat.Id);
        var promo = Add("Apertura", PromotionType.Coupon, 10);
        AddCoupon(promo, "APERTURASAT");

        var preview = await _promotions.PreviewAsync(_branch.Id,
            [new PricedGarment(0, _shirt.Id, _dryCleaning.Id, 100), new PricedGarment(1, _coat.Id, _dryCleaning.Id, 200)], "aperturasat");
        var wrong = await _promotions.PreviewAsync(_branch.Id, [new PricedGarment(0, _shirt.Id, _dryCleaning.Id, 100)], "NOEXISTE");

        Assert.Equal([("Abrigos", 100m), ("Apertura", 20m)], preview.Discounts.Select(d => (d.Promotion.Name, d.Amount)));
        Assert.Null(preview.CouponError);
        Assert.Equal(CouponError.NotFound, wrong.CouponError);
    }
}

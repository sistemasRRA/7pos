using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using SevenPos.Core.Catalog;
using SevenPos.Core.Common;
using SevenPos.Core.Guests;
using SevenPos.Core.Organization;
using SevenPos.Core.Promotions;
using SevenPos.Core.Tickets;

namespace SevenPos.Core.Tests;

/// <summary>One test per rule of Admin › Promociones and Cupones in docs/features/promotions.md (ADR 0019).</summary>
public class PromotionAdminServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    // Monday 14 December 2026, noon in Mexico City.
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 14, 18, 0, 0, TimeSpan.Zero));
    private readonly PromotionAdminService _promotions;

    private readonly Branch _santaFe = new() { Name = "Santa Fe", Code = "SFE" };
    private readonly ServiceLine _ironing = new() { Name = "Planchado", SortOrder = 1 };
    private readonly Category _clothes = new() { Name = "Prendas" };
    private readonly Product _shirt;
    private readonly User _marketing, _admin, _cashier;

    private DateOnly Today => BusinessTime.Today(_clock);

    public PromotionAdminServiceTests()
    {
        _promotions = new PromotionAdminService(_database, _clock);
        _shirt = new Product { ServiceLineId = _ironing.Id, CategoryId = _clothes.Id, Name = "CAMISA", BasePrice = 49 };
        _marketing = new User { Name = "Mónica", PinHash = "x", Role = UserRole.Marketing, BranchId = _santaFe.Id };
        _admin = new User { Name = "Ana", PinHash = "x", Role = UserRole.Admin, BranchId = _santaFe.Id };
        _cashier = new User { Name = "Carlos", PinHash = "x", Role = UserRole.Cashier, BranchId = _santaFe.Id };

        using var db = _database.CreateDbContext();
        db.Branches.Add(_santaFe);
        db.ServiceLines.Add(_ironing);
        db.Categories.Add(_clothes);
        db.Products.Add(_shirt);
        db.Users.AddRange(_marketing, _admin, _cashier);
        db.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    private PromotionForm Form(string name = "Promo Invernal", PromotionType type = PromotionType.VolumeFixedPrice,
        PromotionScope scope = PromotionScope.Ticket, decimal? percent = null, int? min = 6, decimal? fixedPrice = 200,
        Guid[]? targets = null, int startsIn = -12, int endsIn = 19, ValidDays days = ValidDays.All, Guid? branch = null,
        bool enabled = true, bool combinable = false) =>
        new(name, type, scope, percent, min, fixedPrice, targets ?? [], Today.AddDays(startsIn), Today.AddDays(endsIn), days, branch, enabled, combinable);

    private PromotionForm CouponPromo(string name = "APERTURASATELITE", int endsIn = 30) =>
        Form(name, PromotionType.Coupon, percent: 10, min: null, fixedPrice: null, endsIn: endsIn, combinable: true);

    private async Task<Guid> CreateAsync(PromotionForm form)
    {
        var result = await _promotions.CreatePromotionAsync(_marketing.Id, form);
        Assert.True(result.Succeeded, result.Error?.ToString());
        return result.Id!.Value;
    }

    private async Task<List<string>> AuditAsync()
    {
        await using var db = _database.CreateDbContext();
        return await db.AuditLogs.Select(a => a.Action).OrderBy(a => a).ToListAsync();
    }

    /// <summary>A ticket of the branch that got the promotion (and coupon), as TicketService saves it.</summary>
    private async Task UseAsync(Guid promotionId, Guid? couponId = null)
    {
        await using var db = _database.CreateDbContext();
        var guest = new Guest { FullName = "Lucía", Phone = $"55{Random.Shared.Next(10000000, 99999999)}" };
        var ticket = new Ticket
        {
            Folio = await db.Tickets.CountAsync() + 1, PublicOrderId = Guid.NewGuid().ToString("N")[..8], BranchId = _santaFe.Id,
            GuestId = guest.Id, CashierId = _cashier.Id, Subtotal = 100, Discounts = 10, Total = 90, BalanceDue = 90,
        };
        db.Guests.Add(guest);
        db.Tickets.Add(ticket);
        db.TicketDiscounts.Add(new TicketDiscount { TicketId = ticket.Id, PromotionId = promotionId, CouponId = couponId, Description = "x", Amount = 10 });
        await db.SaveChangesAsync();
    }

    // ---------- Who edits ----------

    [Theory]
    [InlineData(UserRole.Cashier)]
    [InlineData(UserRole.Manager)]
    public async Task Edits_ByBranchStaff_AreRefused(UserRole role)
    {
        await using (var db = _database.CreateDbContext())
        {
            (await db.Users.SingleAsync(u => u.Id == _cashier.Id)).Role = role;
            await db.SaveChangesAsync();
        }

        Assert.Equal(PromotionError.NotAllowed, (await _promotions.CreatePromotionAsync(_cashier.Id, Form())).Error);
        Assert.Equal(PromotionError.NotAllowed, (await _promotions.CreateCouponAsync(_cashier.Id, new CouponForm("X1", Guid.NewGuid(), null, 0, true))).Error);
        Assert.Empty(await AuditAsync());
    }

    [Fact]
    public async Task Admin_CanEditPromotions()
    {
        Assert.True((await _promotions.CreatePromotionAsync(_admin.Id, Form())).Succeeded);
    }

    // ---------- Promociones ----------

    [Fact]
    public async Task CreatePromotion_SavesIt_WithItsBranch_AndAudits()
    {
        await CreateAsync(Form(branch: _santaFe.Id));

        var row = (await _promotions.GetPromotionsAsync()).Rows.Single();
        Assert.Equal(("Promo Invernal", PromotionType.VolumeFixedPrice, 6, 200m, "Santa Fe"), (row.Name, row.Type, row.MinGarments!.Value, row.FixedPrice!.Value, row.Branch));
        Assert.Null(row.Percent);
        Assert.Equal(["PROMOTION_CREATED"], await AuditAsync());
    }

    [Fact]
    public async Task Promotions_ShowTheirStatus_AndTheCards()
    {
        var current = await CreateAsync(Form("Vigente"));
        await CreateAsync(Form("Programada", startsIn: 3));
        await CreateAsync(Form("Vencida", startsIn: -30, endsIn: -1));
        await CreateAsync(Form("Apagada", enabled: false));
        await UseAsync(current);
        await UseAsync(current);

        var list = await _promotions.GetPromotionsAsync();

        Assert.Equal(
            [("Apagada", PromotionStatus.Disabled), ("Programada", PromotionStatus.Scheduled), ("Vencida", PromotionStatus.Ended), ("Vigente", PromotionStatus.Current)],
            list.Rows.Select(r => (r.Name, r.Status)).OrderBy(r => r.Name));
        Assert.Equal((4, 1, 2), (list.Rows.Count, list.Current, list.Uses));
    }

    [Theory]
    [InlineData(PromotionType.PercentOff, null, null, null, PromotionError.InvalidPercent)]
    [InlineData(PromotionType.PercentOff, 0.0, null, null, PromotionError.InvalidPercent)]
    [InlineData(PromotionType.PercentOff, 100.5, null, null, PromotionError.InvalidPercent)]
    [InlineData(PromotionType.VolumePercentOff, 10.0, 1, null, PromotionError.InvalidMinGarments)]
    [InlineData(PromotionType.VolumeFixedPrice, null, 6, 0.0, PromotionError.InvalidFixedPrice)]
    [InlineData(PromotionType.Coupon, 10.005, null, null, PromotionError.InvalidPercent)]
    public async Task CreatePromotion_ChecksTheValuesOfItsType(PromotionType type, double? percent, int? min, double? fixedPrice, PromotionError error)
    {
        var form = Form(type: type, percent: (decimal?)percent, min: min, fixedPrice: (decimal?)fixedPrice);

        Assert.Equal(error, (await _promotions.CreatePromotionAsync(_marketing.Id, form)).Error);
    }

    [Fact]
    public async Task CreatePromotion_KeepsOnlyTheValuesItsTypeUses()
    {
        await CreateAsync(Form("2x1", PromotionType.BuyTwoPayOne, percent: 50, min: 6, fixedPrice: 200));

        var row = (await _promotions.GetPromotionsAsync()).Rows.Single();
        Assert.Equal((null, null, null), (row.Percent, row.MinGarments, row.FixedPrice));
    }

    [Fact]
    public async Task CreatePromotion_ForServicesOrProducts_NeedsThemAndSavesThem()
    {
        Assert.Equal(PromotionError.TargetsRequired, (await _promotions.CreatePromotionAsync(_marketing.Id, Form(scope: PromotionScope.Services))).Error);
        Assert.Equal(PromotionError.TargetNotFound,
            (await _promotions.CreatePromotionAsync(_marketing.Id, Form(scope: PromotionScope.Products, targets: [_ironing.Id]))).Error);

        await CreateAsync(Form("Planchado", scope: PromotionScope.Services, targets: [_ironing.Id]));
        await CreateAsync(Form("Camisas", scope: PromotionScope.Products, targets: [_shirt.Id]));

        var rows = (await _promotions.GetPromotionsAsync()).Rows.OrderBy(r => r.Name).ToList();
        Assert.Equal(["CAMISA · Planchado"], rows[0].Targets.Select(t => t.Name));
        Assert.Equal(["Planchado"], rows[1].Targets.Select(t => t.Name));
    }

    [Fact]
    public async Task CreatePromotion_ChecksNameDatesDaysAndBranch()
    {
        Assert.Equal(PromotionError.NameRequired, (await _promotions.CreatePromotionAsync(_marketing.Id, Form(" "))).Error);
        Assert.Equal(PromotionError.InvalidDates, (await _promotions.CreatePromotionAsync(_marketing.Id, Form(startsIn: 5, endsIn: 4))).Error);
        Assert.Equal(PromotionError.DaysRequired, (await _promotions.CreatePromotionAsync(_marketing.Id, Form(days: ValidDays.None))).Error);
        Assert.Equal(PromotionError.BranchNotFound, (await _promotions.CreatePromotionAsync(_marketing.Id, Form(branch: Guid.NewGuid()))).Error);
        await CreateAsync(Form("Invierno"));
        Assert.Equal(PromotionError.DuplicateName, (await _promotions.CreatePromotionAsync(_marketing.Id, Form("INVIERNO"))).Error);
    }

    [Fact]
    public async Task UpdatePromotion_ChangesItAndItsTargets_AndAudits()
    {
        var id = await CreateAsync(Form("Planchado", scope: PromotionScope.Services, targets: [_ironing.Id]));

        var result = await _promotions.UpdatePromotionAsync(_marketing.Id, id,
            Form("Camisas 10%", PromotionType.PercentOff, PromotionScope.Products, percent: 10, targets: [_shirt.Id], combinable: true));

        Assert.True(result.Succeeded);
        var row = (await _promotions.GetPromotionsAsync()).Rows.Single();
        Assert.Equal(("Camisas 10%", PromotionType.PercentOff, 10m, true), (row.Name, row.Type, row.Percent!.Value, row.Combinable));
        Assert.Equal([_shirt.Id], row.Targets.Select(t => t.Id));
        Assert.Equal(["PROMOTION_CREATED", "PROMOTION_UPDATED"], await AuditAsync());
    }

    [Fact]
    public async Task UpdatePromotion_OutOfTheCouponType_IsRefusedWhileItHasCoupons()
    {
        var id = await CreateAsync(CouponPromo());
        await _promotions.CreateCouponAsync(_marketing.Id, new CouponForm("APERTURASAT", id, null, 0, true));

        var result = await _promotions.UpdatePromotionAsync(_marketing.Id, id, Form("APERTURASATELITE", PromotionType.PercentOff, percent: 10));

        Assert.Equal(PromotionError.HasCoupons, result.Error);
    }

    [Fact]
    public async Task DeactivatePromotion_TakesItOutOfTheList_AndItsCouponsStopWorking()
    {
        var id = await CreateAsync(CouponPromo());
        await _promotions.CreateCouponAsync(_marketing.Id, new CouponForm("APERTURASAT", id, null, 0, true));

        Assert.True((await _promotions.DeactivatePromotionAsync(_marketing.Id, id)).Succeeded);

        Assert.Empty((await _promotions.GetPromotionsAsync()).Rows);
        Assert.Equal(CouponStatus.Disabled, (await _promotions.GetCouponsAsync()).Rows.Single().Status);
        Assert.Equal(PromotionError.NotFound, (await _promotions.UpdatePromotionAsync(_marketing.Id, id, CouponPromo())).Error);
    }

    // ---------- Cupones ----------

    [Fact]
    public async Task CreateCoupon_StoresTheCodeUpperCase_LinkedToACouponPromotion()
    {
        var promo = await CreateAsync(CouponPromo());

        var result = await _promotions.CreateCouponAsync(_marketing.Id, new CouponForm("  navidad2026facebook ", promo, Today.AddDays(19), 0, true));

        Assert.True(result.Succeeded);
        var row = (await _promotions.GetCouponsAsync()).Rows.Single();
        Assert.Equal(("NAVIDAD2026FACEBOOK", "APERTURASATELITE", 0, CouponStatus.Active), (row.Code, row.Promotion, row.Uses, row.Status));
        Assert.Equal(["COUPON_CREATED", "PROMOTION_CREATED"], await AuditAsync());
    }

    [Fact]
    public async Task CreateCoupon_ChecksCodePromotionAndUses()
    {
        var coupon = await CreateAsync(CouponPromo());
        var volume = await CreateAsync(Form());
        await _promotions.CreateCouponAsync(_marketing.Id, new CouponForm("VERANO2026", coupon, null, 0, true));

        Assert.Equal(PromotionError.CodeRequired, (await _promotions.CreateCouponAsync(_marketing.Id, new CouponForm(" ", coupon, null, 0, true))).Error);
        Assert.Equal(PromotionError.InvalidCode, (await _promotions.CreateCouponAsync(_marketing.Id, new CouponForm("VERANO 2026!", coupon, null, 0, true))).Error);
        Assert.Equal(PromotionError.DuplicateCode, (await _promotions.CreateCouponAsync(_marketing.Id, new CouponForm("verano2026", coupon, null, 0, true))).Error);
        Assert.Equal(PromotionError.PromotionNotFound, (await _promotions.CreateCouponAsync(_marketing.Id, new CouponForm("INVIERNO", volume, null, 0, true))).Error);
        Assert.Equal(PromotionError.InvalidMaxUses, (await _promotions.CreateCouponAsync(_marketing.Id, new CouponForm("INVIERNO", coupon, null, -1, true))).Error);
    }

    [Fact]
    public async Task Coupons_ShowTheirStatus_UsesAndTheActiveCard()
    {
        var promo = await CreateAsync(CouponPromo());
        var ended = await CreateAsync(CouponPromo("Vieja", endsIn: -1));
        await _promotions.CreateCouponAsync(_marketing.Id, new CouponForm("ACTIVO", promo, null, 0, true));
        await _promotions.CreateCouponAsync(_marketing.Id, new CouponForm("APAGADO", promo, null, 0, false));
        await _promotions.CreateCouponAsync(_marketing.Id, new CouponForm("CADUCO", promo, Today.AddDays(-1), 0, true));
        await _promotions.CreateCouponAsync(_marketing.Id, new CouponForm("PROMOVIEJA", ended, null, 0, true));
        var used = await _promotions.CreateCouponAsync(_marketing.Id, new CouponForm("UNAVEZ", promo, null, 1, true));
        await UseAsync(promo, used.Id);

        var list = await _promotions.GetCouponsAsync();

        Assert.Equal(
            [("ACTIVO", CouponStatus.Active, 0), ("APAGADO", CouponStatus.Disabled, 0), ("CADUCO", CouponStatus.Expired, 0),
             ("PROMOVIEJA", CouponStatus.Expired, 0), ("UNAVEZ", CouponStatus.UsedUp, 1)],
            list.Rows.Select(r => (r.Code, r.Status, r.Uses)).OrderBy(r => r.Code));
        Assert.Equal(1, list.Active);
    }

    [Fact]
    public async Task UpdateAndDeactivateCoupon_AreAudited_AndADeletedCodeCanBeUsedAgain()
    {
        var promo = await CreateAsync(CouponPromo());
        var id = (await _promotions.CreateCouponAsync(_marketing.Id, new CouponForm("VERANO", promo, null, 0, true))).Id!.Value;

        Assert.True((await _promotions.UpdateCouponAsync(_marketing.Id, id, new CouponForm("VERANO", promo, Today.AddDays(5), 100, true))).Succeeded);
        Assert.Equal((100, Today.AddDays(5)), (await _promotions.GetCouponsAsync()).Rows.Select(r => (r.MaxUses, r.ExpiresOn!.Value)).Single());
        Assert.True((await _promotions.DeactivateCouponAsync(_marketing.Id, id)).Succeeded);
        Assert.Empty((await _promotions.GetCouponsAsync()).Rows);
        Assert.True((await _promotions.CreateCouponAsync(_marketing.Id, new CouponForm("VERANO", promo, null, 0, true))).Succeeded);
        Assert.Equal(["COUPON_CREATED", "COUPON_CREATED", "COUPON_DEACTIVATED", "COUPON_UPDATED", "PROMOTION_CREATED"], await AuditAsync());
    }
}

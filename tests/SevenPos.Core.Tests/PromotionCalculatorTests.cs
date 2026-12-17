using SevenPos.Core.Promotions;

namespace SevenPos.Core.Tests;

/// <summary>The promotion rules of docs/features/promotions.md that need no database (ADR 0019).</summary>
public class PromotionCalculatorTests
{
    private static readonly Guid DryCleaning = Guid.NewGuid(), Ironing = Guid.NewGuid();
    private static readonly Guid Shirt = Guid.NewGuid(), Coat = Guid.NewGuid(), IronedShirt = Guid.NewGuid();
    private static readonly Guid Leones = Guid.NewGuid(), SantaFe = Guid.NewGuid();
    private static readonly DateOnly Monday = new(2026, 12, 14);

    private static PricedGarment G(int index, Guid product, decimal price, Guid? line = null) =>
        new(index, product, line ?? (product == IronedShirt ? Ironing : DryCleaning), price);

    private static Promotion P(string name, PromotionType type, decimal? percent = null, int? min = null, decimal? fixedPrice = null,
        bool combinable = true, PromotionScope scope = PromotionScope.Ticket, Guid[]? services = null, Guid[]? products = null) => new()
    {
        Name = name, Type = type, Percent = percent, MinGarments = min, FixedPrice = fixedPrice, Combinable = combinable, Scope = scope,
        StartsOn = Monday.AddDays(-7), EndsOn = Monday.AddDays(7), Enabled = true,
        Targets = [.. (services ?? []).Select(s => new PromotionTarget { ServiceLineId = s }), .. (products ?? []).Select(p => new PromotionTarget { ProductId = p })],
    };

    private static List<(string, decimal)> Apply(IReadOnlyList<PricedGarment> garments, params Promotion[] promotions) =>
        PromotionCalculator.Apply(garments, promotions).Select(d => (d.Promotion.Name, d.Amount)).ToList();

    // ---------- When a promotion applies ----------

    [Fact]
    public void AppliesOnlyWhenEnabled_BetweenItsDates_OnItsDays_InItsBranch()
    {
        var promo = P("Invierno", PromotionType.PercentOff, 10);
        promo.Days = ValidDays.Monday | ValidDays.Tuesday;
        promo.BranchId = SantaFe;

        Assert.True(PromotionCalculator.IsValid(promo, SantaFe, Monday));
        Assert.False(PromotionCalculator.IsValid(promo, Leones, Monday));
        Assert.False(PromotionCalculator.IsValid(promo, SantaFe, Monday.AddDays(3)));
        Assert.False(PromotionCalculator.IsValid(promo, SantaFe, promo.EndsOn.AddDays(1)));
        Assert.True(PromotionCalculator.IsValid(promo, SantaFe, promo.EndsOn.AddDays(-6)));
        promo.Enabled = false;
        Assert.False(PromotionCalculator.IsValid(promo, SantaFe, Monday));
    }

    [Fact]
    public void TheWholeNetwork_AppliesInEveryBranch()
    {
        Assert.True(PromotionCalculator.IsValid(P("Red", PromotionType.PercentOff, 10), Leones, Monday));
    }

    // ---------- The five types ----------

    [Fact]
    public void PercentOff_TakesThePercentageOfEveryGarment_RoundedToCents()
    {
        Assert.Equal([("10%", 18.90m)], Apply([G(0, Shirt, 89), G(1, Coat, 100)], P("10%", PromotionType.PercentOff, 10)));
        Assert.Equal([("15%", 4.95m)], Apply([G(0, Shirt, 32.99m)], P("15%", PromotionType.PercentOff, 15)));
    }

    [Fact]
    public void BuyTwoPayOne_MakesTheCheaperOfEachPairFree()
    {
        // 150, 100, 89, 60: pairs (150, 100) and (89, 60) → 100 + 60 free.
        var garments = new[] { G(0, Shirt, 89), G(1, Coat, 150), G(2, Coat, 100), G(3, Shirt, 60) };

        Assert.Equal([("2x1", 160m)], Apply(garments, P("2x1", PromotionType.BuyTwoPayOne)));
        Assert.Empty(Apply([G(0, Shirt, 89)], P("2x1", PromotionType.BuyTwoPayOne)));
    }

    [Fact]
    public void VolumePercentOff_NeedsTheMinimumGarments()
    {
        var promo = P("Volumen", PromotionType.VolumePercentOff, 20, min: 3);

        Assert.Empty(Apply([G(0, Shirt, 100), G(1, Shirt, 100)], promo));
        Assert.Equal([("Volumen", 60m)], Apply([G(0, Shirt, 100), G(1, Shirt, 100), G(2, Shirt, 100)], promo));
    }

    [Fact]
    public void VolumeFixedPrice_EachGarmentCostsTheFixedPrice_NeverMore()
    {
        var promo = P("Invernal", PromotionType.VolumeFixedPrice, min: 3, fixedPrice: 80);

        // 100 → 80 (−20), 120 → 80 (−40), 70 stays 70.
        Assert.Equal([("Invernal", 60m)], Apply([G(0, Shirt, 100), G(1, Coat, 120), G(2, Shirt, 70)], promo));
        Assert.Empty(Apply([G(0, Shirt, 100), G(1, Coat, 120)], promo));
    }

    [Fact]
    public void CouponType_GivesItsPercentage()
    {
        Assert.Equal([("Apertura", 10m)], Apply([G(0, Shirt, 100)], P("Apertura", PromotionType.Coupon, 10)));
    }

    // ---------- What it applies to ----------

    [Fact]
    public void ScopeServices_CountsAndDiscountsOnlyThoseServicesGarments()
    {
        var promo = P("Planchado 2x1", PromotionType.BuyTwoPayOne, scope: PromotionScope.Services, services: [Ironing]);

        Assert.Equal([("Planchado 2x1", 49m)],
            Apply([G(0, Shirt, 89), G(1, IronedShirt, 49), G(2, IronedShirt, 49), G(3, Coat, 150)], promo));
    }

    [Fact]
    public void ScopeProducts_DiscountsOnlyThoseProducts()
    {
        var promo = P("Abrigos", PromotionType.PercentOff, 50, scope: PromotionScope.Products, products: [Coat]);

        Assert.Equal([("Abrigos", 75m)], Apply([G(0, Shirt, 89), G(1, Coat, 150)], promo));
    }

    // ---------- Combining ----------

    [Fact]
    public void CombinablePromotions_AddUp_EachOnWhatIsLeft_ProductsBeforeTheTicket()
    {
        var coats = P("Abrigos", PromotionType.PercentOff, 50, scope: PromotionScope.Products, products: [Coat]);
        var ticket = P("Ticket", PromotionType.PercentOff, 10);

        // Coat 200 → −100 → 100; the ticket's 10% is then of 100 + 100 = 200 → −20.
        Assert.Equal([("Abrigos", 100m), ("Ticket", 20m)], Apply([G(0, Shirt, 100), G(1, Coat, 200)], ticket, coats));
    }

    [Fact]
    public void ANonCombinablePromotion_IsGivenAlone_WhenItIsTheLargerDiscount()
    {
        var small = P("5%", PromotionType.PercentOff, 5);
        var smallToo = P("Otro 5%", PromotionType.PercentOff, 5);
        var big = P("2x1", PromotionType.BuyTwoPayOne, combinable: false);

        Assert.Equal([("2x1", 100m)], Apply([G(0, Shirt, 100), G(1, Shirt, 100)], small, smallToo, big));
    }

    [Fact]
    public void TheCombinablePromotionsTogether_WinWhenTheyGiveMore()
    {
        var a = P("30%", PromotionType.PercentOff, 30);
        var b = P("Otro 30%", PromotionType.PercentOff, 30);
        var alone = P("40% solo", PromotionType.PercentOff, 40, combinable: false);

        // Together: 30 + 21 = 51 > 40.
        Assert.Equal([("30%", 30m), ("Otro 30%", 21m)], Apply([G(0, Shirt, 100)], a, b, alone));
    }

    [Fact]
    public void TheCoupon_GoesLast_AndDiscountsNeverGoBelowZero()
    {
        var all = P("Todo gratis", PromotionType.PercentOff, 100);
        var coupon = P("Cupón", PromotionType.Coupon, 50);

        Assert.Equal([("Todo gratis", 100m)], Apply([G(0, Shirt, 100)], coupon, all));
    }

    [Fact]
    public void Allocations_SayHowMuchEachGarmentGot()
    {
        var discount = PromotionCalculator.Apply([G(0, Shirt, 100), G(1, Coat, 200)], [P("10%", PromotionType.PercentOff, 10)]).Single();

        Assert.Equal([(0, 10m), (1, 20m)], discount.Allocations.Select(a => (a.GarmentIndex, a.Amount)));
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void CanCombine_OnlyWhenBothAreCombinable(bool first, bool second, bool expected)
    {
        Assert.Equal(expected, PromotionCalculator.CanCombine(
            P("A", PromotionType.PercentOff, 10, combinable: first), P("B", PromotionType.PercentOff, 20, combinable: second)));
    }
}

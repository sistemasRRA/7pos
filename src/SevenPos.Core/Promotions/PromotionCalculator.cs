namespace SevenPos.Core.Promotions;

/// <summary>A garment of the ticket being priced: its position, product, service and price with extras.</summary>
public record PricedGarment(int Index, Guid ProductId, Guid ServiceLineId, decimal Price);

/// <summary>How much of a discount went to one garment.</summary>
public record DiscountAllocation(int GarmentIndex, decimal Amount);

/// <summary>A promotion the ticket gets, how much in all and per garment.</summary>
public record AppliedDiscount(Promotion Promotion, decimal Amount, IReadOnlyList<DiscountAllocation> Allocations);

/// <summary>
/// Which promotions a ticket gets and how much (ADR 0019). Pure: no database, no clock.
/// Rules: docs/features/promotions.md.
/// </summary>
public static class PromotionCalculator
{
    /// <summary>Enabled, not deleted, between its dates, on one of its days, and in its branch (or the whole network).</summary>
    public static bool IsValid(Promotion promotion, Guid branchId, DateOnly day) =>
        promotion is { IsActive: true, Enabled: true }
        && day >= promotion.StartsOn && day <= promotion.EndsOn
        && promotion.Days.HasFlag(DayFlag(day.DayOfWeek))
        && (promotion.BranchId is null || promotion.BranchId == branchId);

    public static ValidDays DayFlag(DayOfWeek day) => (ValidDays)(1 << (int)day);

    /// <summary>Whether two promotions can go on the same ticket: a non-combinable one always goes alone.</summary>
    public static bool CanCombine(Promotion first, Promotion second) => first.Combinable && second.Combinable;

    /// <summary>
    /// The discounts for these garments. The customer gets the larger of: every combinable promotion together,
    /// or the best non-combinable one alone. Together, they go products and services first, then the ticket,
    /// then the coupon, each on what is left of each garment, so no garment goes below $0.
    /// </summary>
    public static IReadOnlyList<AppliedDiscount> Apply(IReadOnlyList<PricedGarment> garments, IReadOnlyList<Promotion> promotions)
    {
        var options = new List<IReadOnlyList<Promotion>> { promotions.Where(p => p.Combinable).OrderBy(Tier).ThenBy(p => p.Name).ToList() };
        options.AddRange(promotions.Where(p => !p.Combinable).OrderBy(Tier).ThenBy(p => p.Name).Select(p => (IReadOnlyList<Promotion>)[p]));

        IReadOnlyList<AppliedDiscount> best = [];
        foreach (var option in options)
        {
            var discounts = ApplyInOrder(garments, option);
            if (discounts.Sum(d => d.Amount) > best.Sum(d => d.Amount)) best = discounts;
        }
        return best;
    }

    /// <summary>ADR 0013's order: products and services, then the ticket, then the coupon.</summary>
    /// <summary>The order discounts are applied in (ADR 0013): products and services, then the ticket, then the coupon.</summary>
    internal static int Tier(Promotion promotion) =>
        promotion.Type == PromotionType.Coupon ? 2 : promotion.Scope == PromotionScope.Ticket ? 1 : 0;

    private static List<AppliedDiscount> ApplyInOrder(IReadOnlyList<PricedGarment> garments, IReadOnlyList<Promotion> promotions)
    {
        var left = garments.ToDictionary(g => g.Index, g => g.Price);
        var applied = new List<AppliedDiscount>();
        foreach (var promotion in promotions)
        {
            var inScope = garments.Where(g => InScope(promotion, g)).ToList();
            var allocations = Discount(promotion, inScope, left)
                .Where(a => a.Amount > 0)
                .Select(a => a with { Amount = Math.Min(a.Amount, left[a.GarmentIndex]) })
                .ToList();
            if (allocations.Count == 0) continue;
            foreach (var a in allocations) left[a.GarmentIndex] -= a.Amount;
            applied.Add(new AppliedDiscount(promotion, allocations.Sum(a => a.Amount), allocations));
        }
        return applied;
    }

    private static bool InScope(Promotion promotion, PricedGarment garment) => promotion.Scope switch
    {
        PromotionScope.Services => promotion.Targets.Any(t => t.IsActive && t.ServiceLineId == garment.ServiceLineId),
        PromotionScope.Products => promotion.Targets.Any(t => t.IsActive && t.ProductId == garment.ProductId),
        _ => true,
    };

    private static IEnumerable<DiscountAllocation> Discount(Promotion promotion, List<PricedGarment> garments, Dictionary<int, decimal> left)
    {
        var enough = garments.Count >= (promotion.MinGarments ?? 0);
        return promotion.Type switch
        {
            PromotionType.PercentOff or PromotionType.Coupon => Percent(promotion, garments, left),
            PromotionType.VolumePercentOff when enough => Percent(promotion, garments, left),
            PromotionType.VolumeFixedPrice when enough => garments.Select(g =>
                new DiscountAllocation(g.Index, Math.Max(0, left[g.Index] - (promotion.FixedPrice ?? left[g.Index])))),
            // Of every two, the cheaper is free: sorted from the most expensive, every second garment.
            PromotionType.BuyTwoPayOne => garments
                .OrderByDescending(g => left[g.Index]).ThenBy(g => g.Index)
                .Where((_, position) => position % 2 == 1)
                .Select(g => new DiscountAllocation(g.Index, left[g.Index])),
            _ => [],
        };
    }

    private static IEnumerable<DiscountAllocation> Percent(Promotion promotion, List<PricedGarment> garments, Dictionary<int, decimal> left) =>
        garments.Select(g => new DiscountAllocation(g.Index, PriceCalculator.Round(left[g.Index] * (promotion.Percent ?? 0) / 100m)));
}

using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;

namespace SevenPos.Core.Promotions;

/// <summary>Why a typed coupon gives no discount. Shown to the cashier in Nueva venta.</summary>
public enum CouponError { NotFound, Expired, Inactive, UsedUp, NotValidNow, NotApplied }

/// <summary>The discounts a ticket would get now, and why its coupon (if any) gives nothing.</summary>
public record PromotionPreview(IReadOnlyList<AppliedDiscount> Discounts, CouponError? CouponError);

/// <summary>Which promotions a new ticket gets. Rules: docs/features/promotions.md, ADR 0019.</summary>
public class PromotionService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    /// <summary>What Nueva venta shows while the ticket is built. The ticket itself is recalculated on save.</summary>
    public async Task<PromotionPreview> PreviewAsync(Guid branchId, IReadOnlyList<PricedGarment> garments, string? couponCode)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var (discounts, _, error) = await EvaluateAsync(db, branchId, garments, couponCode, clock.GetUtcNow().UtcDateTime, lockCoupon: false);
        return new(discounts, error);
    }

    /// <summary>
    /// The discounts for these garments in this branch at <paramref name="nowUtc"/>, the coupon used (if any)
    /// and why a typed coupon was refused. With <paramref name="lockCoupon"/> the coupon row is locked
    /// (SELECT … FOR UPDATE) until the caller's transaction ends, so two tickets can't both take its last use.
    /// </summary>
    internal static async Task<(IReadOnlyList<AppliedDiscount> Discounts, Coupon? Coupon, CouponError? Error)> EvaluateAsync(
        PosDbContext db, Guid branchId, IReadOnlyList<PricedGarment> garments, string? couponCode, DateTime nowUtc, bool lockCoupon)
    {
        var today = BusinessTime.LocalDate(nowUtc);
        // Coupon-type promotions only come in through their code, below.
        var promotions = (await db.Promotions
                .Include(p => p.Targets.Where(t => t.IsActive))
                .Where(p => p.IsActive && p.Enabled && p.Type != PromotionType.Coupon
                    && p.StartsOn <= today && today <= p.EndsOn && (p.BranchId == null || p.BranchId == branchId))
                .AsNoTracking().ToListAsync())
            .Where(p => PromotionCalculator.IsValid(p, branchId, today))
            .ToList();

        var code = PromotionAdminService.NormalizeCode(couponCode ?? "");
        if (code.Length == 0) return (PromotionCalculator.Apply(garments, promotions), null, null);

        // The lock waits for any other ticket using this coupon to commit, so the use count below includes it.
        var coupon = lockCoupon
            ? await db.Coupons.FromSql($"SELECT * FROM coupons WHERE code = {code} AND is_active FOR UPDATE").AsNoTracking().SingleOrDefaultAsync()
            : await db.Coupons.AsNoTracking().SingleOrDefaultAsync(c => c.Code == code && c.IsActive);
        if (coupon is null) return (PromotionCalculator.Apply(garments, promotions), null, CouponError.NotFound);

        coupon.Promotion = await db.Promotions.Include(p => p.Targets.Where(t => t.IsActive)).AsNoTracking()
            .SingleAsync(p => p.Id == coupon.PromotionId);
        var uses = await db.TicketDiscounts.CountAsync(d => d.CouponId == coupon.Id);
        CouponError? error = PromotionAdminService.Status(coupon, uses, today) switch
        {
            CouponStatus.Disabled => CouponError.Inactive,
            CouponStatus.Expired => CouponError.Expired,
            CouponStatus.UsedUp => CouponError.UsedUp,
            _ => PromotionCalculator.IsValid(coupon.Promotion, branchId, today) ? null : CouponError.NotValidNow,
        };
        if (error is not null) return (PromotionCalculator.Apply(garments, promotions), null, error);

        var discounts = PromotionCalculator.Apply(garments, [.. promotions, coupon.Promotion]);
        return discounts.Any(d => d.Promotion.Id == coupon.PromotionId)
            ? (discounts, coupon, null)
            : (discounts, null, CouponError.NotApplied);
    }
}

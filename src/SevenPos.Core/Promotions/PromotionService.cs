using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;

namespace SevenPos.Core.Promotions;

/// <summary>
/// Why a selected promotion or a typed coupon gives no discount. Shown to the cashier in Nueva venta.
/// AlreadyUsed: this customer already got that promotion on another ticket.
/// </summary>
public enum DiscountIssue { NotFound, Expired, Inactive, UsedUp, NotValidNow, NotApplied, AlreadyUsed }

/// <summary>A promotion the cashier can select, with what it alone takes off these garments, or why it can't be chosen.</summary>
public record PromotionOption(Promotion Promotion, decimal Amount, DiscountIssue? Issue);

/// <summary>
/// What Nueva venta shows: today's promotions to choose from, the discounts of the ones selected
/// plus the coupon, and why the coupon (if any) gives nothing. CouponOption: the typed coupon's promotion and what it
/// takes off alone (NotApplied if nothing), when the code itself can be used by this customer; Nueva venta uses it to
/// remove the selections it doesn't combine with.
/// </summary>
public record PromotionPreview(
    IReadOnlyList<PromotionOption> Options, IReadOnlyList<AppliedDiscount> Discounts, DiscountIssue? CouponIssue, PromotionOption? CouponOption);

/// <summary>Which promotions a new ticket gets. Rules: docs/features/promotions.md, ADR 0019.</summary>
public class PromotionService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    /// <summary>What Nueva venta shows while the ticket is built. The ticket itself is evaluated again on save.</summary>
    public async Task<PromotionPreview> PreviewAsync(Guid branchId, Guid guestId, IReadOnlyList<PricedGarment> garments,
        IReadOnlyCollection<Guid> selectedIds, string? couponCode)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var result = await EvaluateAsync(db, branchId, guestId, garments, selectedIds, couponCode, clock.GetUtcNow().UtcDateTime, lockRows: false);
        return new(result.Options, result.Discounts, result.CouponIssue, result.CouponOption);
    }

    /// <summary>The result of <see cref="EvaluateAsync"/>. PromotionId and PromotionIssue: the first selected promotion refused.</summary>
    internal record Evaluation(
        IReadOnlyList<PromotionOption> Options, IReadOnlyList<AppliedDiscount> Discounts, Coupon? Coupon,
        DiscountIssue? CouponIssue, PromotionOption? CouponOption, Guid? PromotionId, DiscountIssue? PromotionIssue);

    /// <summary>
    /// For these garments, in this branch, for this customer, at <paramref name="nowUtc"/>: today's promotions to choose
    /// from, and the discounts of the selected ones plus the typed coupon. A selected promotion must be valid now, unused
    /// by this customer and give a discount; so must the coupon. Nothing applies unless selected (spec 2026-12-16).
    /// With <paramref name="lockRows"/>, the customer's row and the coupon's are locked (SELECT … FOR UPDATE) until the
    /// caller's transaction ends, so two terminals can't give the customer the same promotion or take a coupon's last use.
    /// </summary>
    internal static async Task<Evaluation> EvaluateAsync(
        PosDbContext db, Guid branchId, Guid guestId, IReadOnlyList<PricedGarment> garments,
        IReadOnlyCollection<Guid> selectedIds, string? couponCode, DateTime nowUtc, bool lockRows)
    {
        var today = BusinessTime.LocalDate(nowUtc);
        var code = PromotionAdminService.NormalizeCode(couponCode ?? "");

        // The lock waits for another ticket of this customer to commit, so the uses read below include it.
        if (lockRows && (selectedIds.Count > 0 || code.Length > 0))
            await db.Guests.FromSql($"SELECT * FROM guests WHERE id = {guestId} FOR UPDATE").AsNoTracking().ToListAsync();
        var used = (await db.TicketDiscounts
                .Where(d => d.IsActive && db.Tickets.Any(t => t.Id == d.TicketId && t.GuestId == guestId))
                .Select(d => d.PromotionId).Distinct().ToListAsync())
            .ToHashSet();

        // Coupon-type promotions are not listed: they only come in through their code.
        var available = (await db.Promotions
                .Include(p => p.Targets.Where(t => t.IsActive))
                .Where(p => p.IsActive && p.Enabled && p.Type != PromotionType.Coupon
                    && p.StartsOn <= today && today <= p.EndsOn && (p.BranchId == null || p.BranchId == branchId))
                .AsNoTracking().ToListAsync())
            .Where(p => PromotionCalculator.IsValid(p, branchId, today))
            .OrderBy(p => p.Name)
            .ToList();
        var options = available.Select(p =>
        {
            var amount = PromotionCalculator.Apply(garments, [p]).Sum(d => d.Amount);
            return new PromotionOption(p, amount, used.Contains(p.Id) ? DiscountIssue.AlreadyUsed : amount == 0 ? DiscountIssue.NotApplied : null);
        }).ToList();

        var chosen = new List<Promotion>();
        (Guid Id, DiscountIssue Issue)? refused = null;
        foreach (var id in selectedIds.Distinct())
        {
            var promotion = available.FirstOrDefault(p => p.Id == id);
            DiscountIssue? issue = promotion is null ? DiscountIssue.NotValidNow : used.Contains(id) ? DiscountIssue.AlreadyUsed : null;
            if (issue is { } found) refused ??= (id, found);
            else chosen.Add(promotion!);
        }

        var (coupon, couponIssue) = code.Length == 0 ? (null, null) : await CheckCouponAsync(db, code, branchId, today, used, lockRows);
        PromotionOption? couponOption = null;
        if (coupon is not null)
        {
            chosen.Add(coupon.Promotion!);
            var alone = PromotionCalculator.Apply(garments, [coupon.Promotion!]).Sum(d => d.Amount);
            couponOption = new(coupon.Promotion!, alone, alone == 0 ? DiscountIssue.NotApplied : null);
        }

        var discounts = PromotionCalculator.Apply(garments, chosen);
        var applied = discounts.Select(d => d.Promotion.Id).ToHashSet();
        // A selection that gives nothing, or that a non-combinable choice pushed out.
        foreach (var promotion in chosen.Where(p => !applied.Contains(p.Id) && p.Id != coupon?.PromotionId))
            refused ??= (promotion.Id, DiscountIssue.NotApplied);
        if (coupon is not null && !applied.Contains(coupon.PromotionId)) (coupon, couponIssue) = (null, DiscountIssue.NotApplied);

        return new(options, discounts, coupon, couponIssue, couponOption, refused?.Id, refused?.Issue);
    }

    /// <summary>The active coupon with this code and its promotion, or why it can't be used now by this customer.</summary>
    private static async Task<(Coupon? Coupon, DiscountIssue? Issue)> CheckCouponAsync(
        PosDbContext db, string code, Guid branchId, DateOnly today, HashSet<Guid> used, bool lockRow)
    {
        // The lock waits for any other ticket using this coupon to commit, so the use count below includes it.
        var coupon = lockRow
            ? await db.Coupons.FromSql($"SELECT * FROM coupons WHERE code = {code} AND is_active FOR UPDATE").AsNoTracking().SingleOrDefaultAsync()
            : await db.Coupons.AsNoTracking().SingleOrDefaultAsync(c => c.Code == code && c.IsActive);
        if (coupon is null) return (null, DiscountIssue.NotFound);

        coupon.Promotion = await db.Promotions.Include(p => p.Targets.Where(t => t.IsActive)).AsNoTracking()
            .SingleAsync(p => p.Id == coupon.PromotionId);
        var uses = await db.TicketDiscounts.CountAsync(d => d.CouponId == coupon.Id);
        DiscountIssue? issue = PromotionAdminService.Status(coupon, uses, today) switch
        {
            CouponStatus.Disabled => DiscountIssue.Inactive,
            CouponStatus.Expired => DiscountIssue.Expired,
            CouponStatus.UsedUp => DiscountIssue.UsedUp,
            _ when !PromotionCalculator.IsValid(coupon.Promotion, branchId, today) => DiscountIssue.NotValidNow,
            _ when used.Contains(coupon.PromotionId) => DiscountIssue.AlreadyUsed,
            _ => null,
        };
        return issue is null ? (coupon, null) : (null, issue);
    }
}

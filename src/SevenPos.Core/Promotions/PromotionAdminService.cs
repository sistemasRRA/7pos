using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;

namespace SevenPos.Core.Promotions;

public enum PromotionError
{
    NotAllowed, NotFound, NameRequired, NameTooLong, DuplicateName, InvalidPercent, InvalidMinGarments, InvalidFixedPrice,
    TargetsRequired, TargetNotFound, InvalidDates, DaysRequired, BranchNotFound, HasCoupons,
    CodeRequired, InvalidCode, DuplicateCode, PromotionNotFound, InvalidMaxUses,
}

public record PromotionResult(Guid? Id, PromotionError? Error)
{
    public bool Succeeded => Error is null;
}

/// <summary>The promotion pop-up. Values the type doesn't use are ignored; TargetIds are services or products, per Scope.</summary>
public record PromotionForm(
    string Name, PromotionType Type, PromotionScope Scope, decimal? Percent, int? MinGarments, decimal? FixedPrice,
    IReadOnlyCollection<Guid> TargetIds, DateOnly StartsOn, DateOnly EndsOn, ValidDays Days, Guid? BranchId, bool Enabled, bool Combinable);

/// <summary>Vigente, Programada (starts later), Vencida (ended) or Inactiva (switched off).</summary>
public enum PromotionStatus { Current, Scheduled, Ended, Disabled }

/// <summary>A service or product a promotion applies to, with its name.</summary>
public record TargetRef(Guid Id, string Name);

/// <summary>A row of Admin › Promociones. Uses: tickets that got it.</summary>
public record PromotionRow(
    Guid Id, string Name, PromotionType Type, PromotionScope Scope, decimal? Percent, int? MinGarments, decimal? FixedPrice,
    IReadOnlyList<TargetRef> Targets, DateOnly StartsOn, DateOnly EndsOn, ValidDays Days, Guid? BranchId, string? Branch,
    bool Enabled, bool Combinable, int Uses, PromotionStatus Status);

/// <summary>The promotions and the cards: how many, how many are in effect today, and their uses.</summary>
public record PromotionList(IReadOnlyList<PromotionRow> Rows, int Current, int Uses);

/// <summary>The coupon pop-up. The code is stored upper case; MaxUses 0 = unlimited.</summary>
public record CouponForm(string Code, Guid PromotionId, DateOnly? ExpiresOn, int MaxUses, bool Enabled);

/// <summary>Activo, Inactivo (switched off or its promotion is), Vencido (expired or its promotion ended) or Agotado (no uses left).</summary>
public enum CouponStatus { Active, Disabled, Expired, UsedUp }

public record CouponRow(Guid Id, string Code, Guid PromotionId, string Promotion, DateOnly? ExpiresOn, int MaxUses, int Uses, bool Enabled, CouponStatus Status);

public record CouponList(IReadOnlyList<CouponRow> Rows, int Active);

/// <summary>
/// Admin › Promociones and Cupones (ADR 0019): catalog editors (Admin and Marketing, ADR 0017) create, edit and
/// delete (deactivate) promotions and coupons. Every change is audited. Rules: docs/features/promotions.md.
/// </summary>
public class PromotionAdminService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    public const int MaxCodeLength = 30;

    /// <summary>Letters, numbers and dashes: the cashier types it or reads it from a flyer.</summary>
    private static readonly Regex CodePattern = new("^[A-Z0-9-]+$", RegexOptions.Compiled);

    // ---------- Promociones ----------

    /// <summary>The promotions (not deleted), newest first, with their status today and their uses.</summary>
    public async Task<PromotionList> GetPromotionsAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var today = BusinessTime.Today(clock);
        var promotions = await db.Promotions.Where(p => p.IsActive)
            .Include(p => p.Targets.Where(t => t.IsActive))
            .OrderByDescending(p => p.StartsOn).ThenBy(p => p.Name)
            .AsNoTracking().ToListAsync();
        var ids = promotions.Select(p => p.Id).ToList();
        var uses = await db.TicketDiscounts.Where(d => ids.Contains(d.PromotionId))
            .GroupBy(d => d.PromotionId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count);
        var branches = await db.Branches.ToDictionaryAsync(b => b.Id, b => b.Name);
        var names = await TargetNamesAsync(db, promotions.SelectMany(p => p.Targets));

        var rows = promotions.Select(p => new PromotionRow(
            p.Id, p.Name, p.Type, p.Scope, p.Percent, p.MinGarments, p.FixedPrice,
            p.Targets.Select(t => new TargetRef(t.ServiceLineId ?? t.ProductId!.Value, names.GetValueOrDefault(t.ServiceLineId ?? t.ProductId!.Value, "?")))
                .OrderBy(t => t.Name).ToList(),
            p.StartsOn, p.EndsOn, p.Days, p.BranchId, p.BranchId is { } b ? branches.GetValueOrDefault(b) : null,
            p.Enabled, p.Combinable, uses.GetValueOrDefault(p.Id), Status(p, today))).ToList();
        return new PromotionList(rows, rows.Count(r => r.Status == PromotionStatus.Current), rows.Sum(r => r.Uses));
    }

    public async Task<PromotionResult> CreatePromotionAsync(Guid actorUserId, PromotionForm form)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, PromotionError.NotAllowed);
        var (clean, error) = await CheckAsync(db, form, exceptId: null);
        if (error is not null) return new(null, error);

        var promotion = new Promotion { Name = clean };
        Fill(promotion, form);
        db.Promotions.Add(promotion);
        foreach (var target in Targets(promotion.Id, form)) db.PromotionTargets.Add(target);
        db.AuditLogs.Add(Audit(actor, "PROMOTION_CREATED", null, Describe(promotion, form)));
        await db.SaveChangesAsync();
        return new(promotion.Id, null);
    }

    public async Task<PromotionResult> UpdatePromotionAsync(Guid actorUserId, Guid promotionId, PromotionForm form)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, PromotionError.NotAllowed);
        var promotion = await db.Promotions.Include(p => p.Targets).SingleOrDefaultAsync(p => p.Id == promotionId && p.IsActive);
        if (promotion is null) return new(null, PromotionError.NotFound);
        var (clean, error) = await CheckAsync(db, form, exceptId: promotion.Id);
        if (error is not null) return new(null, error);
        if (promotion.Type == PromotionType.Coupon && form.Type != PromotionType.Coupon
            && await db.Coupons.AnyAsync(c => c.PromotionId == promotion.Id && c.IsActive))
            return new(null, PromotionError.HasCoupons);

        var before = Describe(promotion, null);
        promotion.Name = clean;
        Fill(promotion, form);
        // The old targets are kept as history (soft delete); the form's become the active ones.
        foreach (var old in promotion.Targets) old.IsActive = false;
        foreach (var target in Targets(promotion.Id, form)) db.PromotionTargets.Add(target);
        db.AuditLogs.Add(Audit(actor, "PROMOTION_UPDATED", before, Describe(promotion, form)));
        await db.SaveChangesAsync();
        return new(promotion.Id, null);
    }

    /// <summary>"Eliminar": the promotion and its coupons stop applying; tickets keep their discounts.</summary>
    public async Task<PromotionResult> DeactivatePromotionAsync(Guid actorUserId, Guid promotionId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, PromotionError.NotAllowed);
        var promotion = await db.Promotions.SingleOrDefaultAsync(p => p.Id == promotionId && p.IsActive);
        if (promotion is null) return new(null, PromotionError.NotFound);

        promotion.IsActive = false;
        db.AuditLogs.Add(Audit(actor, "PROMOTION_DEACTIVATED", Describe(promotion, null), null));
        await db.SaveChangesAsync();
        return new(promotion.Id, null);
    }

    // ---------- Cupones ----------

    /// <summary>The coupons (not deleted), by code, with their uses and status today.</summary>
    public async Task<CouponList> GetCouponsAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var today = BusinessTime.Today(clock);
        var coupons = await db.Coupons.Where(c => c.IsActive).Include(c => c.Promotion)
            .OrderBy(c => c.Code).AsNoTracking().ToListAsync();
        var ids = coupons.Select(c => c.Id).ToList();
        var uses = await db.TicketDiscounts.Where(d => d.CouponId != null && ids.Contains(d.CouponId.Value))
            .GroupBy(d => d.CouponId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count);
        var rows = coupons.Select(c => new CouponRow(c.Id, c.Code, c.PromotionId, c.Promotion!.Name, c.ExpiresOn, c.MaxUses,
            uses.GetValueOrDefault(c.Id), c.Enabled, Status(c, uses.GetValueOrDefault(c.Id), today))).ToList();
        return new CouponList(rows, rows.Count(r => r.Status == CouponStatus.Active));
    }

    public async Task<PromotionResult> CreateCouponAsync(Guid actorUserId, CouponForm form)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, PromotionError.NotAllowed);
        var (code, promotion, error) = await CheckAsync(db, form, exceptId: null);
        if (error is not null) return new(null, error);

        var coupon = new Coupon { Code = code, PromotionId = promotion!.Id, ExpiresOn = form.ExpiresOn, MaxUses = form.MaxUses, Enabled = form.Enabled };
        db.Coupons.Add(coupon);
        db.AuditLogs.Add(Audit(actor, "COUPON_CREATED", null, Describe(coupon, promotion)));
        await db.SaveChangesAsync();
        return new(coupon.Id, null);
    }

    public async Task<PromotionResult> UpdateCouponAsync(Guid actorUserId, Guid couponId, CouponForm form)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, PromotionError.NotAllowed);
        var coupon = await db.Coupons.Include(c => c.Promotion).SingleOrDefaultAsync(c => c.Id == couponId && c.IsActive);
        if (coupon is null) return new(null, PromotionError.NotFound);
        var (code, promotion, error) = await CheckAsync(db, form, exceptId: coupon.Id);
        if (error is not null) return new(null, error);

        var before = Describe(coupon, coupon.Promotion!);
        (coupon.Code, coupon.PromotionId, coupon.ExpiresOn, coupon.MaxUses, coupon.Enabled) = (code, promotion!.Id, form.ExpiresOn, form.MaxUses, form.Enabled);
        db.AuditLogs.Add(Audit(actor, "COUPON_UPDATED", before, Describe(coupon, promotion)));
        await db.SaveChangesAsync();
        return new(coupon.Id, null);
    }

    public async Task<PromotionResult> DeactivateCouponAsync(Guid actorUserId, Guid couponId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, PromotionError.NotAllowed);
        var coupon = await db.Coupons.Include(c => c.Promotion).SingleOrDefaultAsync(c => c.Id == couponId && c.IsActive);
        if (coupon is null) return new(null, PromotionError.NotFound);

        coupon.IsActive = false;
        db.AuditLogs.Add(Audit(actor, "COUPON_DEACTIVATED", Describe(coupon, coupon.Promotion!), null));
        await db.SaveChangesAsync();
        return new(coupon.Id, null);
    }

    // ---------- Status ----------

    public static PromotionStatus Status(Promotion promotion, DateOnly today) =>
        !promotion.Enabled ? PromotionStatus.Disabled
        : today < promotion.StartsOn ? PromotionStatus.Scheduled
        : today > promotion.EndsOn ? PromotionStatus.Ended
        : PromotionStatus.Current;

    /// <summary>Inactivo when it or its promotion is off or deleted; Vencido past its date or its promotion's end; Agotado with no uses left.</summary>
    public static CouponStatus Status(Coupon coupon, int uses, DateOnly today) =>
        !coupon.Enabled || coupon.Promotion is not { IsActive: true, Enabled: true } ? CouponStatus.Disabled
        : coupon.ExpiresOn < today || coupon.Promotion.EndsOn < today ? CouponStatus.Expired
        : coupon.MaxUses > 0 && uses >= coupon.MaxUses ? CouponStatus.UsedUp
        : CouponStatus.Active;

    /// <summary>Upper case without spaces around, as codes are stored and typed.</summary>
    public static string NormalizeCode(string? code) => (code ?? "").Trim().ToUpperInvariant();

    // ---------- Helpers ----------

    private static async Task<(string Name, PromotionError? Error)> CheckAsync(PosDbContext db, PromotionForm form, Guid? exceptId)
    {
        switch (CatalogAdminService.CheckName(form.Name, out var clean))
        {
            case CatalogError.NameRequired: return (clean, PromotionError.NameRequired);
            case CatalogError.NameTooLong: return (clean, PromotionError.NameTooLong);
        }
        var names = await db.Promotions.Where(p => p.IsActive && p.Id != exceptId).Select(p => p.Name).ToListAsync();
        if (names.Any(n => string.Equals(n, clean, StringComparison.OrdinalIgnoreCase))) return (clean, PromotionError.DuplicateName);

        if (UsesPercent(form.Type) && (form.Percent is not { } percent || !ValidPercent(percent))) return (clean, PromotionError.InvalidPercent);
        if (UsesMinimum(form.Type) && form.MinGarments is not >= 2) return (clean, PromotionError.InvalidMinGarments);
        if (form.Type == PromotionType.VolumeFixedPrice && (form.FixedPrice is not > 0 || decimal.Round(form.FixedPrice.Value, 2) != form.FixedPrice))
            return (clean, PromotionError.InvalidFixedPrice);

        var ids = form.TargetIds.Distinct().ToList();
        if (form.Scope != PromotionScope.Ticket)
        {
            if (ids.Count == 0) return (clean, PromotionError.TargetsRequired);
            var found = form.Scope == PromotionScope.Services
                ? await db.ServiceLines.CountAsync(l => ids.Contains(l.Id) && l.IsActive)
                : await db.Products.CountAsync(x => ids.Contains(x.Id) && x.IsActive);
            if (found != ids.Count) return (clean, PromotionError.TargetNotFound);
        }

        if (form.EndsOn < form.StartsOn) return (clean, PromotionError.InvalidDates);
        if ((form.Days & ValidDays.All) == ValidDays.None) return (clean, PromotionError.DaysRequired);
        if (form.BranchId is { } branch && !await db.Branches.AnyAsync(b => b.Id == branch && b.IsActive)) return (clean, PromotionError.BranchNotFound);
        return (clean, null);
    }

    private async Task<(string Code, Promotion? Promotion, PromotionError? Error)> CheckAsync(PosDbContext db, CouponForm form, Guid? exceptId)
    {
        var code = NormalizeCode(form.Code);
        if (code.Length == 0) return (code, null, PromotionError.CodeRequired);
        if (code.Length > MaxCodeLength || !CodePattern.IsMatch(code)) return (code, null, PromotionError.InvalidCode);
        if (await db.Coupons.AnyAsync(c => c.IsActive && c.Code == code && c.Id != exceptId)) return (code, null, PromotionError.DuplicateCode);
        var promotion = await db.Promotions.SingleOrDefaultAsync(p => p.Id == form.PromotionId && p.IsActive && p.Type == PromotionType.Coupon);
        if (promotion is null) return (code, null, PromotionError.PromotionNotFound);
        if (form.MaxUses < 0) return (code, null, PromotionError.InvalidMaxUses);
        return (code, promotion, null);
    }

    private static bool UsesPercent(PromotionType type) => type is PromotionType.PercentOff or PromotionType.VolumePercentOff or PromotionType.Coupon;
    private static bool UsesMinimum(PromotionType type) => type is PromotionType.VolumePercentOff or PromotionType.VolumeFixedPrice;
    private static bool ValidPercent(decimal percent) => percent > 0 && percent <= 100 && decimal.Round(percent, 2) == percent;

    /// <summary>Copies the form, keeping only the values its type uses.</summary>
    private static void Fill(Promotion promotion, PromotionForm form)
    {
        promotion.Type = form.Type;
        promotion.Scope = form.Scope;
        promotion.Percent = UsesPercent(form.Type) ? form.Percent : null;
        promotion.MinGarments = UsesMinimum(form.Type) ? form.MinGarments : null;
        promotion.FixedPrice = form.Type == PromotionType.VolumeFixedPrice ? form.FixedPrice : null;
        promotion.StartsOn = form.StartsOn;
        promotion.EndsOn = form.EndsOn;
        promotion.Days = form.Days & ValidDays.All;
        promotion.BranchId = form.BranchId;
        promotion.Enabled = form.Enabled;
        promotion.Combinable = form.Combinable;
    }

    private static IEnumerable<PromotionTarget> Targets(Guid promotionId, PromotionForm form) => form.Scope switch
    {
        PromotionScope.Services => form.TargetIds.Distinct().Select(id => new PromotionTarget { PromotionId = promotionId, ServiceLineId = id }),
        PromotionScope.Products => form.TargetIds.Distinct().Select(id => new PromotionTarget { PromotionId = promotionId, ProductId = id }),
        _ => [],
    };

    /// <summary>Services by name; products as "CAMISA · Planchado", since the same garment is in several services.</summary>
    private static async Task<Dictionary<Guid, string>> TargetNamesAsync(PosDbContext db, IEnumerable<PromotionTarget> targets)
    {
        var lineIds = targets.Where(t => t.ServiceLineId is not null).Select(t => t.ServiceLineId!.Value).Distinct().ToList();
        var productIds = targets.Where(t => t.ProductId is not null).Select(t => t.ProductId!.Value).Distinct().ToList();
        var lines = await db.ServiceLines.Where(l => lineIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Name);
        var products = await db.Products.Where(x => productIds.Contains(x.Id))
            .Select(x => new { x.Id, Name = x.Name + " · " + x.ServiceLine!.Name }).ToDictionaryAsync(x => x.Id, x => x.Name);
        return lines.Concat(products).ToDictionary(kv => kv.Key, kv => kv.Value);
    }

    private static object Describe(Promotion promotion, PromotionForm? form) => new
    {
        name = promotion.Name, type = promotion.Type.ToString(), scope = promotion.Scope.ToString(),
        percent = promotion.Percent, minGarments = promotion.MinGarments, fixedPrice = promotion.FixedPrice,
        targets = form?.TargetIds, startsOn = promotion.StartsOn, endsOn = promotion.EndsOn, days = promotion.Days.ToString(),
        branchId = promotion.BranchId, enabled = promotion.Enabled, combinable = promotion.Combinable,
    };

    private static object Describe(Coupon coupon, Promotion promotion) => new
    {
        code = coupon.Code, promotion = promotion.Name, expiresOn = coupon.ExpiresOn, maxUses = coupon.MaxUses, enabled = coupon.Enabled,
    };

    private AuditLog Audit(User actor, string action, object? oldValue, object? newValue) => new()
    {
        UserId = actor.Id,
        BranchId = actor.BranchId,
        Action = action,
        OldValue = oldValue is null ? null : JsonSerializer.Serialize(oldValue),
        NewValue = newValue is null ? null : JsonSerializer.Serialize(newValue),
        CreatedAtUtc = clock.GetUtcNow().UtcDateTime,
    };
}

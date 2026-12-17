using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;

namespace SevenPos.Core.Catalog;

/// <summary>A product a branch can sell, with its current list price (IVA included).</summary>
public record CatalogEntry(Product Product, decimal Price);

/// <summary>A product in a price list, for the catalog editors: current price and the next scheduled one.</summary>
public record ListPrice(Product Product, decimal? CurrentPrice, decimal? NextPrice, DateTime? NextEffectiveFromUtc);

public record PriceHistoryEntry(decimal Price, DateTime EffectiveFromUtc, string SetBy);

/// <summary>
/// DerivedList: lists AA, B and C follow list A and have no prices of their own.
/// PriceTooLow: a list A price must leave list C above $0 (ADR 0016).
/// </summary>
public enum PriceChangeError { NotAllowed, PriceListNotFound, ProductNotFound, InvalidPrice, EffectiveDateInPast, DerivedList, PriceTooLow }

public enum BranchListError { NotAllowed, BranchNotFound, PriceListNotFound }

public record PriceChangeResult(PriceListItem? Item, PriceChangeError? Error)
{
    public bool Succeeded => Item is not null;
}

/// <summary>
/// Price lists. Only list A stores prices; AA, B and C are list A plus a fixed amount,
/// including scheduled prices and history. Rules: docs/features/price-lists.md, ADR 0011, ADR 0016.
/// </summary>
public class PriceListService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    /// <summary>
    /// What a branch can sell right now: active products that have a price in the
    /// branch's list, at the latest price already in effect. Sorted by category, then name.
    /// </summary>
    public async Task<List<CatalogEntry>> GetBranchCatalogAsync(Guid branchId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var priceListId = await db.Branches.Where(b => b.Id == branchId).Select(b => b.PriceListId).SingleOrDefaultAsync();
        if (priceListId is null) return [];

        var prices = await CurrentPricesAsync(db, priceListId.Value);
        var products = await db.Products
            .Where(p => p.IsActive && prices.Keys.Contains(p.Id))
            .Include(p => p.ServiceLine)
            .Include(p => p.Category)
            .Include(p => p.Modifiers.Where(pm => pm.IsActive && pm.Modifier!.IsActive && pm.Modifier.Group!.IsActive))
                .ThenInclude(pm => pm.Modifier).ThenInclude(m => m!.Group)
            .AsNoTracking()
            .AsSplitQuery()
            .ToListAsync();

        return products
            .OrderBy(p => p.ServiceLine!.SortOrder).ThenBy(p => p.Category!.Name).ThenBy(p => p.Name)
            .Select(p => new CatalogEntry(p, prices[p.Id]))
            .ToList();
    }

    public async Task<List<PriceList>> GetPriceListsAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.PriceLists.Where(l => l.IsActive).OrderBy(l => l.Name).AsNoTracking().ToListAsync();
    }

    /// <summary>Every active product with its current price in the list (if any) and the next scheduled one.</summary>
    public async Task<List<ListPrice>> GetListPricesAsync(Guid priceListId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var current = await CurrentPricesAsync(db, priceListId);
        var now = clock.GetUtcNow().UtcDateTime;
        var source = await SourceOfAsync(db, priceListId);
        var upcoming = source is not { } src ? [] : await db.PriceListItems
            .Where(i => i.PriceListId == src.ListAId && i.EffectiveFromUtc > now)
            .GroupBy(i => i.ProductId)
            .Select(g => g.OrderBy(i => i.EffectiveFromUtc).First())
            .AsNoTracking()
            .ToDictionaryAsync(i => i.ProductId, i => (Price: i.Price + src.Adjustment, i.EffectiveFromUtc));
        var products = await db.Products
            .Where(p => p.IsActive)
            .Include(p => p.ServiceLine)
            .Include(p => p.Category)
            .OrderBy(p => p.ServiceLine!.SortOrder).ThenBy(p => p.Name)
            .AsNoTracking()
            .ToListAsync();

        return products.Select(p => new ListPrice(
            p,
            current.TryGetValue(p.Id, out var price) ? price : null,
            upcoming.TryGetValue(p.Id, out var next) ? next.Price : null,
            upcoming.TryGetValue(p.Id, out next) ? next.EffectiveFromUtc : null)).ToList();
    }

    /// <summary>Active branches with the list (area) each one sells from, by name.</summary>
    public async Task<List<Branch>> GetBranchesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Branches.Where(b => b.IsActive).Include(b => b.PriceList)
            .OrderBy(b => b.Name).AsNoTracking().ToListAsync();
    }

    /// <summary>
    /// Sets which price list a branch sells from: the list of the area where it is located.
    /// Only a catalog editor (Admin or Marketing, ADR 0017); written to the audit log as BRANCH_PRICE_LIST_CHANGED.
    /// Returns null when it worked.
    /// </summary>
    public async Task<BranchListError?> AssignBranchListAsync(Guid actorUserId, Guid branchId, Guid priceListId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == actorUserId);
        if (!CatalogEditors.CanEdit(actor)) return BranchListError.NotAllowed;

        var branch = await db.Branches.Include(b => b.PriceList).SingleOrDefaultAsync(b => b.Id == branchId && b.IsActive);
        if (branch is null) return BranchListError.BranchNotFound;

        var list = await db.PriceLists.SingleOrDefaultAsync(l => l.Id == priceListId && l.IsActive);
        if (list is null) return BranchListError.PriceListNotFound;
        if (branch.PriceListId == list.Id) return null;

        db.AuditLogs.Add(new AuditLog
        {
            UserId = actor.Id,
            BranchId = branch.Id,
            Action = "BRANCH_PRICE_LIST_CHANGED",
            OldValue = branch.PriceList is null ? null : JsonSerializer.Serialize(new { branch = branch.Name, priceList = branch.PriceList.Name }),
            NewValue = JsonSerializer.Serialize(new { branch = branch.Name, priceList = list.Name }),
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime,
        });
        branch.PriceListId = list.Id;
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>
    /// All prices a product has had in a list, newest first, with who set each one.
    /// For AA, B and C: list A's history moved by the list's amount.
    /// </summary>
    public async Task<List<PriceHistoryEntry>> GetHistoryAsync(Guid priceListId, Guid productId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await SourceOfAsync(db, priceListId) is not { } source) return [];
        return await db.PriceListItems
            .Where(i => i.PriceListId == source.ListAId && i.ProductId == productId)
            .OrderByDescending(i => i.EffectiveFromUtc)
            .Join(db.Users, i => i.SetByUserId, u => u.Id, (i, u) => new PriceHistoryEntry(i.Price + source.Adjustment, i.EffectiveFromUtc, u.Name))
            .ToListAsync();
    }

    /// <summary>
    /// Sets a product's price in a list, now or from a future moment. Only a catalog editor
    /// (Admin or Marketing, ADR 0017) may do it; the role is read from the database, never trusted from
    /// the caller. Adds a row (history is never overwritten) and writes PRICE_CHANGED.
    /// </summary>
    public async Task<PriceChangeResult> SetPriceAsync(Guid actorUserId, Guid priceListId, Guid productId, decimal price, DateTime? effectiveFromUtc = null)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await using var db = await dbFactory.CreateDbContextAsync();

        var actor = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == actorUserId);
        if (!CatalogEditors.CanEdit(actor)) return new(null, PriceChangeError.NotAllowed);

        var priceList = await db.PriceLists.AsNoTracking().SingleOrDefaultAsync(l => l.Id == priceListId && l.IsActive);
        if (priceList is null) return new(null, PriceChangeError.PriceListNotFound);

        var product = await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Id == productId);
        if (product is null) return new(null, PriceChangeError.ProductNotFound);

        if (PriceTiers.IsDerived(priceList.Tier)) return new(null, PriceChangeError.DerivedList);

        if (CheckPrice(price) is { } priceError) return new(null, priceError);

        var effectiveFrom = effectiveFromUtc ?? now;
        if (effectiveFrom < now) return new(null, PriceChangeError.EffectiveDateInPast);

        var hadPrice = (await CurrentPricesAsync(db, priceListId)).TryGetValue(productId, out var previous);
        var item = AddPrice(db, actor, priceList, product, price, hadPrice ? previous : null, effectiveFrom, now);
        await db.SaveChangesAsync();
        return new(item, null);
    }

    /// <summary>A list A price must be a whole number of cents, and above what list C takes off (ADR 0016).</summary>
    internal static PriceChangeError? CheckPrice(decimal price) =>
        price <= 0 || price != Math.Round(price, 2) ? PriceChangeError.InvalidPrice
        : price <= PriceTiers.MinimumListAPrice ? PriceChangeError.PriceTooLow
        : null;

    /// <summary>Adds a price row (history is never overwritten) and its PRICE_CHANGED audit entry, unsaved.</summary>
    internal static PriceListItem AddPrice(PosDbContext db, User actor, PriceList priceList, Product product, decimal price,
        decimal? previous, DateTime effectiveFromUtc, DateTime now)
    {
        var item = new PriceListItem
        {
            PriceListId = priceList.Id, ProductId = product.Id, Price = price,
            EffectiveFromUtc = effectiveFromUtc, SetByUserId = actor.Id,
        };
        db.PriceListItems.Add(item);
        db.AuditLogs.Add(new AuditLog
        {
            UserId = actor.Id,
            BranchId = actor.BranchId,
            Action = "PRICE_CHANGED",
            OldValue = previous is { } old ? Describe(priceList, product, old, null) : null,
            NewValue = Describe(priceList, product, price, effectiveFromUtc),
            CreatedAtUtc = now,
        });
        return item;
    }

    /// <summary>
    /// Product id → the latest price already in effect in the list: list A's price plus the
    /// list's amount. A price that would not be above $0 is left out (not for sale).
    /// </summary>
    private async Task<Dictionary<Guid, decimal>> CurrentPricesAsync(PosDbContext db, Guid priceListId)
    {
        if (await SourceOfAsync(db, priceListId) is not { } source) return [];
        var now = clock.GetUtcNow().UtcDateTime;
        var prices = await db.PriceListItems
            .Where(i => i.PriceListId == source.ListAId && i.EffectiveFromUtc <= now)
            .GroupBy(i => i.ProductId)
            .Select(g => g.OrderByDescending(i => i.EffectiveFromUtc).First())
            .ToDictionaryAsync(i => i.ProductId, i => i.Price + source.Adjustment);
        return prices.Where(p => p.Value > 0).ToDictionary();
    }

    /// <summary>
    /// Where a list's prices come from: list A itself, or for AA, B and C the active list A
    /// plus the fixed amount. Null when the list does not exist or there is no active list A.
    /// </summary>
    private static async Task<(Guid ListAId, decimal Adjustment)?> SourceOfAsync(PosDbContext db, Guid priceListId)
    {
        var tier = await db.PriceLists.Where(l => l.Id == priceListId).Select(l => (PriceTier?)l.Tier).SingleOrDefaultAsync();
        if (tier is null) return null;
        if (!PriceTiers.IsDerived(tier.Value)) return (priceListId, 0m);
        var listA = await db.PriceLists.Where(l => l.IsActive && l.Tier == PriceTier.A).Select(l => (Guid?)l.Id).SingleOrDefaultAsync();
        return listA is null ? null : (listA.Value, PriceTiers.Adjustment(tier.Value));
    }

    private static string Describe(PriceList list, Product product, decimal price, DateTime? effectiveFromUtc) =>
        JsonSerializer.Serialize(new { priceList = list.Name, product = product.Name, price, effectiveFromUtc });
}

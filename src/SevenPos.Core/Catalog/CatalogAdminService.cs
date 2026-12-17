using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;
using SevenPos.Core.Organization;

namespace SevenPos.Core.Catalog;

public enum CatalogError
{
    NotAllowed, NotFound, NameRequired, NameTooLong, DuplicateName, ServiceNotFound, CategoryNotFound,
    InvalidPrice, PriceTooLow, HasProducts, InvalidValue, ServiceRequired, ModifierNotAvailable,
    InvalidPromiseDays, InvalidMinKilos,
}

/// <summary>The id of what was created or changed, or why not.</summary>
public record CatalogResult(Guid? Id, CatalogError? Error)
{
    public bool Succeeded => Error is null;
}

/// <summary>A row of Admin › Servicios.</summary>
public record ServiceRow(Guid Id, string Name, int Products, int MaxPromiseDays = DeliveryPromise.StandardMaxDays);

/// <summary>What Admin › Productos searches by: part of the name, a service, a group (category).</summary>
public record ProductFilter(string? Search = null, Guid? ServiceLineId = null, Guid? CategoryId = null);

/// <summary>A row of Admin › Productos. Price is the list A price in effect (null if it has none), per kilo when it has MinKilos.</summary>
public record ProductRow(Guid Id, string Name, Guid ServiceLineId, string Service, Guid CategoryId, string Category, decimal? Price, int? MinKilos = null);

/// <summary>The products that match, and how many active products there are in all ("12 de 164").</summary>
public record ProductList(IReadOnlyList<ProductRow> Rows, int Total);

/// <summary>
/// The product pop-up: name, service, group, list A price and the modifiers it offers.
/// ModifierIds null keeps the default: on create, the service's options by the importer's rule;
/// on edit, the current ones (or the new service's defaults if the service changes).
/// MinKilos: sold by the kilo with that minimum; null, by the piece.
/// </summary>
public record ProductForm(string Name, Guid ServiceLineId, Guid CategoryId, decimal Price, IReadOnlyCollection<Guid>? ModifierIds = null, int? MinKilos = null);

/// <summary>A modifier the product pop-up can tick, and whether a new product of the chosen group gets it by default.</summary>
public record ModifierChoice(Guid Id, string Name, ChargeType Type, decimal Value, bool Default);

/// <summary>A category of the product pop-up's Modificadores section, in step order.</summary>
public record ModifierChoiceGroup(Guid Id, string Name, IReadOnlyList<ModifierChoice> Options);

/// <summary>
/// Admin › Servicios and Productos: catalog editors (Admin and Marketing, ADR 0017) create, edit and deactivate
/// service lines and products. Nothing is deleted, so old tickets keep what they sold. Every change is audited.
/// Rules: docs/features/catalog-admin.md.
/// </summary>
public class CatalogAdminService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    public const int MaxNameLength = 100;

    // ---------- Servicios ----------

    /// <summary>The active service lines in their order, with how many active products each has.</summary>
    public async Task<List<ServiceRow>> GetServicesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.ServiceLines
            .Where(s => s.IsActive)
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
            .Select(s => new ServiceRow(s.Id, s.Name, db.Products.Count(p => p.ServiceLineId == s.Id && p.IsActive), s.MaxPromiseDays))
            .ToListAsync();
    }

    /// <summary>Adds a service line at the end of the order.</summary>
    public async Task<CatalogResult> CreateServiceAsync(Guid actorUserId, string name, int maxPromiseDays = DeliveryPromise.StandardMaxDays)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, CatalogError.NotAllowed);
        if (CheckName(name, out var clean) is { } nameError) return new(null, nameError);
        if (!IsValidPromise(maxPromiseDays)) return new(null, CatalogError.InvalidPromiseDays);
        if (await ServiceNameTakenAsync(db, clean, exceptId: null)) return new(null, CatalogError.DuplicateName);

        var last = await db.ServiceLines.MaxAsync(s => (int?)s.SortOrder) ?? 0;
        var line = new ServiceLine { Name = clean, SortOrder = last + 1, MaxPromiseDays = maxPromiseDays };
        db.ServiceLines.Add(line);
        db.AuditLogs.Add(Audit(actor, "SERVICE_CREATED", null, new { name = clean, maxPromiseDays }));
        await db.SaveChangesAsync();
        return new(line.Id, null);
    }

    /// <summary>Changes the name and the latest promise, in days (null keeps it).</summary>
    public async Task<CatalogResult> UpdateServiceAsync(Guid actorUserId, Guid serviceLineId, string name, int? maxPromiseDays = null)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, CatalogError.NotAllowed);
        var line = await db.ServiceLines.SingleOrDefaultAsync(s => s.Id == serviceLineId && s.IsActive);
        if (line is null) return new(null, CatalogError.NotFound);
        if (CheckName(name, out var clean) is { } nameError) return new(null, nameError);
        var days = maxPromiseDays ?? line.MaxPromiseDays;
        if (!IsValidPromise(days)) return new(null, CatalogError.InvalidPromiseDays);
        if (await ServiceNameTakenAsync(db, clean, exceptId: line.Id)) return new(null, CatalogError.DuplicateName);
        if (line.Name == clean && line.MaxPromiseDays == days) return new(line.Id, null);

        db.AuditLogs.Add(Audit(actor, "SERVICE_UPDATED", new { name = line.Name, maxPromiseDays = line.MaxPromiseDays }, new { name = clean, maxPromiseDays = days }));
        (line.Name, line.MaxPromiseDays) = (clean, days);
        await db.SaveChangesAsync();
        return new(line.Id, null);
    }

    /// <summary>Only a service without active products: deactivate or move its products first.</summary>
    public async Task<CatalogResult> DeactivateServiceAsync(Guid actorUserId, Guid serviceLineId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, CatalogError.NotAllowed);
        var line = await db.ServiceLines.SingleOrDefaultAsync(s => s.Id == serviceLineId && s.IsActive);
        if (line is null) return new(null, CatalogError.NotFound);
        if (await db.Products.AnyAsync(p => p.ServiceLineId == line.Id && p.IsActive)) return new(null, CatalogError.HasProducts);

        line.IsActive = false;
        db.AuditLogs.Add(Audit(actor, "SERVICE_DEACTIVATED", new { name = line.Name }, null));
        await db.SaveChangesAsync();
        return new(line.Id, null);
    }

    // ---------- Productos ----------

    /// <summary>The active groups (categories) for the product pop-up and the filter.</summary>
    public async Task<List<Category>> GetCategoriesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Categories.Where(c => c.IsActive).OrderBy(c => c.Name).AsNoTracking().ToListAsync();
    }

    /// <summary>The active products matching <paramref name="filter"/>, by service order and name, with their list A price.</summary>
    public async Task<ProductList> GetProductsAsync(ProductFilter filter)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var now = clock.GetUtcNow().UtcDateTime;
        var listAId = await ListAIdAsync(db);

        var active = db.Products.Where(p => p.IsActive);
        var products = active;
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = LikePattern.Contains(filter.Search.Trim());
            products = products.Where(p => EF.Functions.ILike(p.Name, pattern, @"\"));
        }
        if (filter.ServiceLineId is { } line) products = products.Where(p => p.ServiceLineId == line);
        if (filter.CategoryId is { } category) products = products.Where(p => p.CategoryId == category);

        var rows = await products
            .OrderBy(p => p.ServiceLine!.SortOrder).ThenBy(p => p.ServiceLine!.Name).ThenBy(p => p.Name)
            .Select(p => new ProductRow(p.Id, p.Name, p.ServiceLineId, p.ServiceLine!.Name, p.CategoryId, p.Category!.Name,
                db.PriceListItems
                    .Where(i => i.PriceListId == listAId && i.ProductId == p.Id && i.EffectiveFromUtc <= now)
                    .OrderByDescending(i => i.EffectiveFromUtc)
                    .Select(i => (decimal?)i.Price)
                    .FirstOrDefault(), p.MinKilos))
            .ToListAsync();
        return new ProductList(rows, await active.CountAsync());
    }

    /// <summary>
    /// A new product with its list A price, offering the options ticked in the pop-up, or by default the
    /// options of its service (all but the bed sizes, which only bed items get, like the importer).
    /// </summary>
    public async Task<CatalogResult> CreateProductAsync(Guid actorUserId, ProductForm form)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, CatalogError.NotAllowed);
        var (clean, line, category, listA, error) = await CheckProductAsync(db, form, exceptId: null);
        if (error is not null) return new(null, error);

        var offered = await ModifiersToOfferAsync(db, form, line!, category!);
        if (offered is null) return new(null, CatalogError.ModifierNotAvailable);

        var now = clock.GetUtcNow().UtcDateTime;
        var product = new Product { Name = clean, ServiceLineId = line!.Id, CategoryId = category!.Id, BasePrice = form.Price, MinKilos = form.MinKilos };
        db.Products.Add(product);
        foreach (var option in offered) product.Modifiers.Add(new ProductModifier { ModifierId = option.Id });
        db.AuditLogs.Add(Audit(actor, "PRODUCT_CREATED", null, Describe(product, line, category, offered)));
        PriceListService.AddPrice(db, actor, listA!, product, form.Price, previous: null, now, now);
        await db.SaveChangesAsync();
        return new(product.Id, null);
    }

    /// <summary>
    /// Changes the name, service, group, list A price and the options offered. A new price is a new row, so
    /// the history stays. Moving to another service without ticking options gives the new service's defaults.
    /// </summary>
    public async Task<CatalogResult> UpdateProductAsync(Guid actorUserId, Guid productId, ProductForm form)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, CatalogError.NotAllowed);
        var product = await db.Products
            .Include(p => p.ServiceLine).Include(p => p.Category).Include(p => p.Modifiers).ThenInclude(pm => pm.Modifier)
            .SingleOrDefaultAsync(p => p.Id == productId && p.IsActive);
        if (product is null) return new(null, CatalogError.NotFound);
        var (clean, line, category, listA, error) = await CheckProductAsync(db, form, exceptId: product.Id);
        if (error is not null) return new(null, error);

        var current = product.Modifiers.Where(pm => pm.IsActive && pm.Modifier!.IsActive).Select(pm => pm.Modifier!).ToList();
        var offered = form.ModifierIds is null && product.ServiceLineId == line!.Id
            ? current
            : await ModifiersToOfferAsync(db, form, line!, category!);
        if (offered is null) return new(null, CatalogError.ModifierNotAvailable);

        var now = clock.GetUtcNow().UtcDateTime;
        var before = Describe(product, product.ServiceLine!, product.Category!, current);
        var ids = offered.Select(o => o.Id).ToHashSet();
        foreach (var pm in product.Modifiers.Where(pm => pm.Modifier!.IsActive)) pm.IsActive = ids.Contains(pm.ModifierId);
        // Added explicitly: our ids are set in code, so EF would take a new child of a loaded product for an existing row.
        foreach (var id in ids.Where(id => product.Modifiers.All(pm => pm.ModifierId != id)))
            db.ProductModifiers.Add(new ProductModifier { ProductId = product.Id, ModifierId = id });
        product.Name = clean;
        product.ServiceLineId = line!.Id;
        product.CategoryId = category!.Id;
        product.MinKilos = form.MinKilos;
        db.AuditLogs.Add(Audit(actor, "PRODUCT_UPDATED", before, Describe(product, line, category, offered)));

        var price = await db.PriceListItems
            .Where(i => i.PriceListId == listA!.Id && i.ProductId == product.Id && i.EffectiveFromUtc <= now)
            .OrderByDescending(i => i.EffectiveFromUtc).Select(i => (decimal?)i.Price).FirstOrDefaultAsync();
        if (price != form.Price)
        {
            product.BasePrice = form.Price;
            PriceListService.AddPrice(db, actor, listA!, product, form.Price, price, now, now);
        }
        await db.SaveChangesAsync();
        return new(product.Id, null);
    }

    /// <summary>Takes a product out of the catalog: branches stop selling it; old tickets keep it.</summary>
    public async Task<CatalogResult> DeactivateProductAsync(Guid actorUserId, Guid productId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, CatalogError.NotAllowed);
        var product = await db.Products.Include(p => p.ServiceLine).Include(p => p.Category)
            .SingleOrDefaultAsync(p => p.Id == productId && p.IsActive);
        if (product is null) return new(null, CatalogError.NotFound);

        product.IsActive = false;
        db.AuditLogs.Add(Audit(actor, "PRODUCT_DEACTIVATED", Describe(product, product.ServiceLine!, product.Category!, null), null));
        await db.SaveChangesAsync();
        return new(product.Id, null);
    }

    /// <summary>
    /// The options that apply to a service, by category in step order, for the product pop-up's
    /// Modificadores section; Default says whether a new product of that group gets it.
    /// </summary>
    public async Task<List<ModifierChoiceGroup>> GetModifierChoicesAsync(Guid serviceLineId, Guid categoryId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var category = await db.Categories.AsNoTracking().SingleOrDefaultAsync(c => c.Id == categoryId)
            ?? new Category { Name = "" };
        var options = await OptionsOfLineAsync(db, serviceLineId);
        return options
            .GroupBy(o => o.Group!)
            .OrderBy(g => g.Key.SortOrder).ThenBy(g => g.Key.Name)
            .Select(g => new ModifierChoiceGroup(g.Key.Id, g.Key.Name, g
                .OrderBy(o => o.SortOrder).ThenBy(o => o.Name)
                .Select(o => new ModifierChoice(o.Id, o.Name, o.ChargeType, o.ChargeValue, CatalogImporter.OfferedByDefault(category, o)))
                .ToList()))
            .ToList();
    }

    /// <summary>The options a product offers now, for the product pop-up.</summary>
    public async Task<List<Guid>> GetOfferedModifierIdsAsync(Guid productId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.ProductModifiers
            .Where(pm => pm.ProductId == productId && pm.IsActive && pm.Modifier!.IsActive && pm.Modifier.Group!.IsActive)
            .Select(pm => pm.ModifierId)
            .ToListAsync();
    }

    // ---------- Helpers ----------

    /// <summary>The standard of 72 hours at least, so every ticket has a time to be promised for.</summary>
    private static bool IsValidPromise(int days) => days is >= DeliveryPromise.StandardMaxDays and <= DeliveryPromise.LongestMaxDays;

    internal static CatalogError? CheckName(string name, out string clean)
    {
        clean = string.Join(' ', (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length == 0) return CatalogError.NameRequired;
        if (clean.Length > MaxNameLength) return CatalogError.NameTooLong;
        return null;
    }

    /// <summary>Compared in .NET, ignoring case: PostgreSQL's lower() may not fold accented letters (Í, Ñ).</summary>
    private static async Task<bool> ServiceNameTakenAsync(PosDbContext db, string name, Guid? exceptId)
    {
        var names = await db.ServiceLines.Where(s => s.IsActive && s.Id != exceptId).Select(s => s.Name).ToListAsync();
        return names.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<(string Name, ServiceLine? Line, Category? Category, PriceList? ListA, CatalogError? Error)> CheckProductAsync(
        PosDbContext db, ProductForm form, Guid? exceptId)
    {
        if (CheckName(form.Name, out var clean) is { } nameError) return (clean, null, null, null, nameError);
        var line = await db.ServiceLines.SingleOrDefaultAsync(s => s.Id == form.ServiceLineId && s.IsActive);
        if (line is null) return (clean, null, null, null, CatalogError.ServiceNotFound);
        var category = await db.Categories.SingleOrDefaultAsync(c => c.Id == form.CategoryId && c.IsActive);
        if (category is null) return (clean, null, null, null, CatalogError.CategoryNotFound);

        var names = await db.Products.Where(p => p.ServiceLineId == line.Id && p.IsActive && p.Id != exceptId).Select(p => p.Name).ToListAsync();
        if (names.Any(n => string.Equals(n, clean, StringComparison.OrdinalIgnoreCase))) return (clean, null, null, null, CatalogError.DuplicateName);

        if (form.MinKilos is < 1 or > KiloPricing.LargestMinimum) return (clean, null, null, null, CatalogError.InvalidMinKilos);
        switch (PriceListService.CheckPrice(form.Price))
        {
            case PriceChangeError.PriceTooLow: return (clean, null, null, null, CatalogError.PriceTooLow);
            case not null: return (clean, null, null, null, CatalogError.InvalidPrice);
        }
        var listA = await db.PriceLists.SingleOrDefaultAsync(l => l.IsActive && l.Tier == PriceTier.A);
        if (listA is null) return (clean, null, null, null, CatalogError.NotFound);
        return (clean, line, category, listA, null);
    }

    private static Task<Guid?> ListAIdAsync(PosDbContext db) =>
        db.PriceLists.Where(l => l.IsActive && l.Tier == PriceTier.A).Select(l => (Guid?)l.Id).SingleOrDefaultAsync();

    /// <summary>The active options that apply to a service (ADR 0018), with their category.</summary>
    private static Task<List<Modifier>> OptionsOfLineAsync(PosDbContext db, Guid serviceLineId) =>
        db.Modifiers.Include(m => m.Group)
            .Where(m => m.IsActive && m.Group!.IsActive && m.ServiceLines.Any(s => s.IsActive && s.ServiceLineId == serviceLineId))
            .ToListAsync();

    /// <summary>
    /// The options ticked in the form, or the service's defaults when none were given. Null when an option
    /// doesn't apply to the service (or is gone).
    /// </summary>
    private static async Task<List<Modifier>?> ModifiersToOfferAsync(PosDbContext db, ProductForm form, ServiceLine line, Category category)
    {
        var options = await OptionsOfLineAsync(db, line.Id);
        if (form.ModifierIds is null) return options.Where(o => CatalogImporter.OfferedByDefault(category, o)).ToList();
        var wanted = form.ModifierIds.ToHashSet();
        var chosen = options.Where(o => wanted.Contains(o.Id)).ToList();
        return chosen.Count == wanted.Count ? chosen : null;
    }

    private static object Describe(Product product, ServiceLine line, Category category, IEnumerable<Modifier>? modifiers) => new
    {
        name = product.Name, service = line.Name, group = category.Name, minKilos = product.MinKilos,
        modifiers = modifiers?.OrderBy(m => m.Name).Select(m => m.Name).ToList(),
    };

    private AuditLog Audit(User actor, string action, object? oldValue, object? newValue) => new()
    {
        UserId = actor.Id,
        BranchId = actor.BranchId,
        Action = action,
        OldValue = oldValue is null ? null : System.Text.Json.JsonSerializer.Serialize(oldValue),
        NewValue = newValue is null ? null : System.Text.Json.JsonSerializer.Serialize(newValue),
        CreatedAtUtc = clock.GetUtcNow().UtcDateTime,
    };
}

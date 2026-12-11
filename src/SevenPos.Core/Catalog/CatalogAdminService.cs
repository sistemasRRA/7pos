using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;
using SevenPos.Core.Organization;

namespace SevenPos.Core.Catalog;

public enum CatalogError
{
    NotAllowed, NotFound, NameRequired, NameTooLong, DuplicateName, ServiceNotFound, CategoryNotFound,
    InvalidPrice, PriceTooLow, HasProducts,
}

/// <summary>The id of what was created or changed, or why not.</summary>
public record CatalogResult(Guid? Id, CatalogError? Error)
{
    public bool Succeeded => Error is null;
}

/// <summary>A row of Admin › Servicios.</summary>
public record ServiceRow(Guid Id, string Name, int Products);

/// <summary>What Admin › Productos searches by: part of the name, a service, a group (category).</summary>
public record ProductFilter(string? Search = null, Guid? ServiceLineId = null, Guid? CategoryId = null);

/// <summary>A row of Admin › Productos. Price is the list A price in effect (null if it has none).</summary>
public record ProductRow(Guid Id, string Name, Guid ServiceLineId, string Service, Guid CategoryId, string Category, decimal? Price);

/// <summary>The products that match, and how many active products there are in all ("12 de 164").</summary>
public record ProductList(IReadOnlyList<ProductRow> Rows, int Total);

/// <summary>The product pop-up: name, service, group and list A price.</summary>
public record ProductForm(string Name, Guid ServiceLineId, Guid CategoryId, decimal Price);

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
            .Select(s => new ServiceRow(s.Id, s.Name, db.Products.Count(p => p.ServiceLineId == s.Id && p.IsActive)))
            .ToListAsync();
    }

    /// <summary>Adds a service line at the end of the order.</summary>
    public async Task<CatalogResult> CreateServiceAsync(Guid actorUserId, string name)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, CatalogError.NotAllowed);
        if (CheckName(name, out var clean) is { } nameError) return new(null, nameError);
        if (await ServiceNameTakenAsync(db, clean, exceptId: null)) return new(null, CatalogError.DuplicateName);

        var last = await db.ServiceLines.MaxAsync(s => (int?)s.SortOrder) ?? 0;
        var line = new ServiceLine { Name = clean, SortOrder = last + 1 };
        db.ServiceLines.Add(line);
        db.AuditLogs.Add(Audit(actor, "SERVICE_CREATED", null, new { name = clean }));
        await db.SaveChangesAsync();
        return new(line.Id, null);
    }

    public async Task<CatalogResult> RenameServiceAsync(Guid actorUserId, Guid serviceLineId, string name)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, CatalogError.NotAllowed);
        var line = await db.ServiceLines.SingleOrDefaultAsync(s => s.Id == serviceLineId && s.IsActive);
        if (line is null) return new(null, CatalogError.NotFound);
        if (CheckName(name, out var clean) is { } nameError) return new(null, nameError);
        if (await ServiceNameTakenAsync(db, clean, exceptId: line.Id)) return new(null, CatalogError.DuplicateName);
        if (line.Name == clean) return new(line.Id, null);

        db.AuditLogs.Add(Audit(actor, "SERVICE_UPDATED", new { name = line.Name }, new { name = clean }));
        line.Name = clean;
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
                    .FirstOrDefault()))
            .ToListAsync();
        return new ProductList(rows, await active.CountAsync());
    }

    /// <summary>
    /// A new product with its list A price, offering the options of its service (all but the bed sizes,
    /// which only bed items get, like the importer).
    /// </summary>
    public async Task<CatalogResult> CreateProductAsync(Guid actorUserId, ProductForm form)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, CatalogError.NotAllowed);
        var (clean, line, category, listA, error) = await CheckProductAsync(db, form, exceptId: null);
        if (error is not null) return new(null, error);

        var now = clock.GetUtcNow().UtcDateTime;
        var product = new Product { Name = clean, ServiceLineId = line!.Id, CategoryId = category!.Id, BasePrice = form.Price };
        db.Products.Add(product);
        foreach (var option in await OptionsOfLineAsync(db, line.Id))
        {
            if (CatalogImporter.OfferedByDefault(category, option)) product.Modifiers.Add(new ProductModifier { ModifierId = option.Id });
        }
        db.AuditLogs.Add(Audit(actor, "PRODUCT_CREATED", null, Describe(product, line, category)));
        PriceListService.AddPrice(db, actor, listA!, product, form.Price, previous: null, now, now);
        await db.SaveChangesAsync();
        return new(product.Id, null);
    }

    /// <summary>
    /// Changes the name, service, group and list A price. A new price is a new row, so the history stays.
    /// Moving to another service swaps the product's options for the new service's.
    /// </summary>
    public async Task<CatalogResult> UpdateProductAsync(Guid actorUserId, Guid productId, ProductForm form)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, CatalogError.NotAllowed);
        var product = await db.Products
            .Include(p => p.ServiceLine).Include(p => p.Category).Include(p => p.Modifiers)
            .SingleOrDefaultAsync(p => p.Id == productId && p.IsActive);
        if (product is null) return new(null, CatalogError.NotFound);
        var (clean, line, category, listA, error) = await CheckProductAsync(db, form, exceptId: product.Id);
        if (error is not null) return new(null, error);

        var now = clock.GetUtcNow().UtcDateTime;
        var before = Describe(product, product.ServiceLine!, product.Category!);
        if (product.ServiceLineId != line!.Id)
        {
            var offered = (await OptionsOfLineAsync(db, line.Id)).Where(o => CatalogImporter.OfferedByDefault(category!, o)).Select(o => o.Id).ToHashSet();
            foreach (var pm in product.Modifiers) pm.IsActive = offered.Contains(pm.ModifierId);
            // Added explicitly: our ids are set in code, so EF would take a new child of a loaded product for an existing row.
            foreach (var id in offered.Where(id => product.Modifiers.All(pm => pm.ModifierId != id)))
                db.ProductModifiers.Add(new ProductModifier { ProductId = product.Id, ModifierId = id });
        }
        product.Name = clean;
        product.ServiceLineId = line.Id;
        product.CategoryId = category!.Id;
        db.AuditLogs.Add(Audit(actor, "PRODUCT_UPDATED", before, Describe(product, line, category)));

        var current = await db.PriceListItems
            .Where(i => i.PriceListId == listA!.Id && i.ProductId == product.Id && i.EffectiveFromUtc <= now)
            .OrderByDescending(i => i.EffectiveFromUtc).Select(i => (decimal?)i.Price).FirstOrDefaultAsync();
        if (current != form.Price)
        {
            product.BasePrice = form.Price;
            PriceListService.AddPrice(db, actor, listA!, product, form.Price, current, now, now);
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
        db.AuditLogs.Add(Audit(actor, "PRODUCT_DEACTIVATED", Describe(product, product.ServiceLine!, product.Category!), null));
        await db.SaveChangesAsync();
        return new(product.Id, null);
    }

    // ---------- Helpers ----------

    private static CatalogError? CheckName(string name, out string clean)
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

    private static Task<List<Modifier>> OptionsOfLineAsync(PosDbContext db, Guid serviceLineId) =>
        db.Modifiers.Where(m => m.IsActive && m.Group!.IsActive && m.Group.ServiceLineId == serviceLineId).ToListAsync();

    private static object Describe(Product product, ServiceLine line, Category category) =>
        new { name = product.Name, service = line.Name, group = category.Name };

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

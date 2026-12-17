using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;
using SevenPos.Core.Organization;

namespace SevenPos.Core.Catalog;

/// <summary>A service a modifier applies to.</summary>
public record ServiceRef(Guid Id, string Name);

/// <summary>A category of Admin › Modificadores (Tamaño, Textil…), with its step and how many active options it has.</summary>
public record ModifierCategoryRow(Guid Id, string Name, int Step, int Options);

/// <summary>What Admin › Modificadores searches by.</summary>
public record ModifierFilter(string? Search = null, Guid? CategoryId = null, Guid? ServiceLineId = null);

/// <summary>A row of Admin › Modificadores: the option, its category, its charge, where it applies and how many active products offer it.</summary>
public record ModifierRow(Guid Id, string Name, Guid CategoryId, string Category, int Step, ChargeType Type, decimal Value,
    IReadOnlyList<ServiceRef> AppliesTo, int Products);

public record ModifierList(IReadOnlyList<ModifierRow> Rows, int Total);

/// <summary>
/// The modifier pop-up. OfferToProducts gives the option to the active products of the services it newly
/// applies to (bed sizes only to bed items, like the importer).
/// </summary>
public record ModifierForm(string Name, Guid CategoryId, ChargeType Type, decimal Value, IReadOnlyCollection<Guid> ServiceLineIds,
    bool OfferToProducts = false);

/// <summary>
/// Admin › Modificadores: shared modifier options and their categories (ADR 0018). Catalog editors only
/// (ADR 0017). Nothing is deleted; every change is audited. Rules: docs/features/catalog-admin.md.
/// </summary>
public class ModifierAdminService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    /// <summary>The most a fixed charge can be, in pesos: a typo guard.</summary>
    public const decimal MaxFixedCharge = 10_000;

    // ---------- Categorías ----------

    /// <summary>The active categories in step order, with how many active options each has.</summary>
    public async Task<List<ModifierCategoryRow>> GetCategoriesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.ModifierGroups
            .Where(g => g.IsActive)
            .OrderBy(g => g.SortOrder).ThenBy(g => g.Name)
            .Select(g => new ModifierCategoryRow(g.Id, g.Name, g.SortOrder, g.Modifiers.Count(m => m.IsActive)))
            .ToListAsync();
    }

    /// <summary>A new category, asked last in the wizard.</summary>
    public async Task<CatalogResult> CreateCategoryAsync(Guid actorUserId, string name)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, CatalogError.NotAllowed);
        if (CatalogAdminService.CheckName(name, out var clean) is { } nameError) return new(null, nameError);
        var names = await db.ModifierGroups.Where(g => g.IsActive).Select(g => g.Name).ToListAsync();
        if (names.Any(n => string.Equals(n, clean, StringComparison.OrdinalIgnoreCase))) return new(null, CatalogError.DuplicateName);

        var last = await db.ModifierGroups.Where(g => g.IsActive).MaxAsync(g => (int?)g.SortOrder) ?? 0;
        var group = new ModifierGroup { Name = clean, SortOrder = last + 1 };
        db.ModifierGroups.Add(group);
        db.AuditLogs.Add(Audit(actor, "MODIFIER_CATEGORY_CREATED", null, new { name = clean, step = group.SortOrder }));
        await db.SaveChangesAsync();
        return new(group.Id, null);
    }

    // ---------- Modificadores ----------

    /// <summary>The active options matching <paramref name="filter"/>, by step and order, with where they apply and how many products offer them.</summary>
    public async Task<ModifierList> GetModifiersAsync(ModifierFilter filter)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var active = db.Modifiers.Where(m => m.IsActive && m.Group!.IsActive);
        var modifiers = active;
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = LikePattern.Contains(filter.Search.Trim());
            modifiers = modifiers.Where(m => EF.Functions.ILike(m.Name, pattern, @"\"));
        }
        if (filter.CategoryId is { } category) modifiers = modifiers.Where(m => m.ModifierGroupId == category);
        if (filter.ServiceLineId is { } line) modifiers = modifiers.Where(m => m.ServiceLines.Any(s => s.IsActive && s.ServiceLineId == line));

        var rows = await modifiers
            .OrderBy(m => m.Group!.SortOrder).ThenBy(m => m.Group!.Name).ThenBy(m => m.SortOrder).ThenBy(m => m.Name)
            .Select(m => new
            {
                m.Id, m.Name, m.ModifierGroupId, Category = m.Group!.Name, Step = m.Group.SortOrder, m.ChargeType, m.ChargeValue,
                AppliesTo = m.ServiceLines.Where(s => s.IsActive && s.ServiceLine!.IsActive)
                    .OrderBy(s => s.ServiceLine!.SortOrder).ThenBy(s => s.ServiceLine!.Name)
                    .Select(s => new ServiceRef(s.ServiceLineId, s.ServiceLine!.Name)).ToList(),
                Products = db.ProductModifiers.Count(pm => pm.ModifierId == m.Id && pm.IsActive && pm.Product!.IsActive),
            })
            .ToListAsync();
        return new ModifierList(
            rows.Select(r => new ModifierRow(r.Id, r.Name, r.ModifierGroupId, r.Category, r.Step, r.ChargeType, r.ChargeValue, r.AppliesTo, r.Products)).ToList(),
            await active.CountAsync());
    }

    /// <summary>
    /// A new option of a category, for the services it applies to. With OfferToProducts, the active
    /// products of those services offer it (bed sizes only bed items); otherwise it is ticked per product.
    /// </summary>
    public async Task<CatalogResult> CreateModifierAsync(Guid actorUserId, ModifierForm form)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, CatalogError.NotAllowed);
        var (clean, group, lines, error) = await CheckAsync(db, form, exceptId: null);
        if (error is not null) return new(null, error);

        var last = await db.Modifiers.Where(m => m.ModifierGroupId == group!.Id && m.IsActive).MaxAsync(m => (int?)m.SortOrder) ?? 0;
        var modifier = new Modifier
        {
            ModifierGroupId = group!.Id, Name = clean, ChargeType = form.Type, ChargeValue = form.Value, SortOrder = last + 1,
        };
        db.Modifiers.Add(modifier);
        foreach (var line in lines!) db.ModifierServiceLines.Add(new ModifierServiceLine { ModifierId = modifier.Id, ServiceLineId = line.Id });
        if (form.OfferToProducts) await OfferAsync(db, modifier, lines.Select(l => l.Id).ToList(), existing: []);
        db.AuditLogs.Add(Audit(actor, "MODIFIER_CREATED", null, Describe(modifier, group, lines)));
        await db.SaveChangesAsync();
        return new(modifier.Id, null);
    }

    /// <summary>
    /// Changes the name, category, charge and services. A new charge applies from the next sale in every
    /// service (sold garments keep what they paid). Taking a service out takes the option off that
    /// service's products; with OfferToProducts, the products of a newly added service offer it.
    /// </summary>
    public async Task<CatalogResult> UpdateModifierAsync(Guid actorUserId, Guid modifierId, ModifierForm form)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, CatalogError.NotAllowed);
        var modifier = await db.Modifiers
            .Include(m => m.Group).Include(m => m.ServiceLines).ThenInclude(s => s.ServiceLine)
            .SingleOrDefaultAsync(m => m.Id == modifierId && m.IsActive);
        if (modifier is null) return new(null, CatalogError.NotFound);
        var (clean, group, lines, error) = await CheckAsync(db, form, exceptId: modifier.Id);
        if (error is not null) return new(null, error);

        var before = Describe(modifier, modifier.Group!, modifier.ServiceLines.Where(s => s.IsActive).Select(s => s.ServiceLine!));
        var wanted = lines!.Select(l => l.Id).ToHashSet();
        var removed = modifier.ServiceLines.Where(s => s.IsActive && !wanted.Contains(s.ServiceLineId)).Select(s => s.ServiceLineId).ToList();
        var added = wanted.Where(id => !modifier.ServiceLines.Any(s => s.IsActive && s.ServiceLineId == id)).ToList();

        foreach (var link in modifier.ServiceLines) link.IsActive = wanted.Contains(link.ServiceLineId);
        foreach (var id in added.Where(id => modifier.ServiceLines.All(s => s.ServiceLineId != id)))
            db.ModifierServiceLines.Add(new ModifierServiceLine { ModifierId = modifier.Id, ServiceLineId = id });

        var offers = await db.ProductModifiers.Include(pm => pm.Product).Where(pm => pm.ModifierId == modifier.Id).ToListAsync();
        foreach (var offer in offers.Where(pm => pm.IsActive && removed.Contains(pm.Product!.ServiceLineId))) offer.IsActive = false;
        if (form.OfferToProducts) await OfferAsync(db, modifier, added, offers);

        if (modifier.ModifierGroupId != group!.Id)
        {
            modifier.ModifierGroupId = group.Id;
            modifier.SortOrder = (await db.Modifiers.Where(m => m.ModifierGroupId == group.Id && m.IsActive).MaxAsync(m => (int?)m.SortOrder) ?? 0) + 1;
        }
        modifier.Name = clean;
        modifier.ChargeType = form.Type;
        modifier.ChargeValue = form.Value;
        db.AuditLogs.Add(Audit(actor, "MODIFIER_UPDATED", before, Describe(modifier, group, lines!)));
        await db.SaveChangesAsync();
        return new(modifier.Id, null);
    }

    /// <summary>Takes an option out of the catalog: no product offers it any more; sold garments keep it.</summary>
    public async Task<CatalogResult> DeactivateModifierAsync(Guid actorUserId, Guid modifierId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await CatalogEditors.ActiveEditorAsync(db, actorUserId) is not { } actor) return new(null, CatalogError.NotAllowed);
        var modifier = await db.Modifiers
            .Include(m => m.Group).Include(m => m.ServiceLines).ThenInclude(s => s.ServiceLine)
            .SingleOrDefaultAsync(m => m.Id == modifierId && m.IsActive);
        if (modifier is null) return new(null, CatalogError.NotFound);

        modifier.IsActive = false;
        db.AuditLogs.Add(Audit(actor, "MODIFIER_DEACTIVATED",
            Describe(modifier, modifier.Group!, modifier.ServiceLines.Where(s => s.IsActive).Select(s => s.ServiceLine!)), null));
        await db.SaveChangesAsync();
        return new(modifier.Id, null);
    }

    // ---------- Helpers ----------

    /// <summary>Percentages of the list price up to 100%; fixed charges in pesos up to <see cref="MaxFixedCharge"/>; both above 0 with up to 2 decimals.</summary>
    public static bool ValidValue(ChargeType type, decimal value) =>
        value > 0 && decimal.Round(value, 2) == value && value <= (type == ChargeType.Percentage ? 100 : MaxFixedCharge);

    private static async Task<(string Name, ModifierGroup? Group, List<ServiceLine>? Lines, CatalogError? Error)> CheckAsync(
        PosDbContext db, ModifierForm form, Guid? exceptId)
    {
        if (CatalogAdminService.CheckName(form.Name, out var clean) is { } nameError) return (clean, null, null, nameError);
        var group = await db.ModifierGroups.SingleOrDefaultAsync(g => g.Id == form.CategoryId && g.IsActive);
        if (group is null) return (clean, null, null, CatalogError.CategoryNotFound);
        var names = await db.Modifiers.Where(m => m.ModifierGroupId == group.Id && m.IsActive && m.Id != exceptId).Select(m => m.Name).ToListAsync();
        if (names.Any(n => string.Equals(n, clean, StringComparison.OrdinalIgnoreCase))) return (clean, null, null, CatalogError.DuplicateName);
        if (!ValidValue(form.Type, form.Value)) return (clean, null, null, CatalogError.InvalidValue);

        var ids = form.ServiceLineIds.Distinct().ToList();
        if (ids.Count == 0) return (clean, null, null, CatalogError.ServiceRequired);
        var lines = await db.ServiceLines.Where(l => ids.Contains(l.Id) && l.IsActive).OrderBy(l => l.SortOrder).ThenBy(l => l.Name).ToListAsync();
        if (lines.Count != ids.Count) return (clean, null, null, CatalogError.ServiceNotFound);
        return (clean, group, lines, null);
    }

    /// <summary>The active products of these services offer the option (bed sizes only bed items), reusing a row taken back before.</summary>
    private static async Task OfferAsync(PosDbContext db, Modifier modifier, List<Guid> lineIds, List<ProductModifier> existing)
    {
        if (lineIds.Count == 0) return;
        var products = await db.Products.Include(p => p.Category)
            .Where(p => p.IsActive && lineIds.Contains(p.ServiceLineId)).ToListAsync();
        foreach (var product in products.Where(p => CatalogImporter.OfferedByDefault(p.Category!, modifier)))
        {
            if (existing.SingleOrDefault(pm => pm.ProductId == product.Id) is { } offer) offer.IsActive = true;
            else db.ProductModifiers.Add(new ProductModifier { ProductId = product.Id, ModifierId = modifier.Id });
        }
    }

    private static object Describe(Modifier modifier, ModifierGroup group, IEnumerable<ServiceLine> lines) => new
    {
        name = modifier.Name, category = group.Name, type = modifier.ChargeType.ToString(), value = modifier.ChargeValue,
        services = lines.Select(l => l.Name).ToList(),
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

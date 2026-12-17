using Microsoft.EntityFrameworkCore;

namespace SevenPos.Core.Data;

/// <summary>
/// Sample data for development only (never loaded in production, see Program.cs).
/// Each step checks for its own data, so a database created by an older version of
/// the app is completed instead of skipped.
/// </summary>
public static class SeedData
{
    /// <summary>The line the first sample catalog lived in (and where the migration put older catalogs).</summary>
    private const string OldSampleLine = "General";

    /// <summary>Sample PINs: Admin 1234, Mercadotecnia 5678. Catalog: Marketing's 2026 lists; every branch sells from Lista A. A sample dollar.</summary>
    public static async Task LoadAsync(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await LoadBranchAndAdminAsync(db);
        await EnsureMarketingUserAsync(db);
        await EnsureCatalog2026Async(db, new CatalogImporter(dbFactory, clock));
        await EnsureLaundryAsync(db, new CatalogAdminService(dbFactory, clock));
        await EnsureSampleCurrencyAsync(db, clock);
    }

    /// <summary>A dollar with a sample rate, so Cobrar shows the "Moneda" choice. Once: if the Admin deactivates it, it stays off.</summary>
    private static async Task EnsureSampleCurrencyAsync(PosDbContext db, TimeProvider clock)
    {
        if (await db.Currencies.AnyAsync()) return;
        db.Currencies.Add(new Currency
        {
            Code = "USD", Name = "Dólar estadounidense", Symbol = "US$", Rate = 17.92m,
            RateUpdatedAtUtc = clock.GetUtcNow().UtcDateTime,
        });
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Lavandería by the kilo: $69, minimum 6 (docs/specs/2026-12-17-promise-laundry-menu.md), sold by every branch from
    /// list A. Once: if the catalog editors deactivate it, it stays off.
    /// </summary>
    private static async Task EnsureLaundryAsync(PosDbContext db, CatalogAdminService catalog)
    {
        const string name = "Lavandería";
        if (await db.ServiceLines.AnyAsync(l => l.Name == name)) return;

        var category = await db.Categories.FirstOrDefaultAsync(c => c.Name == name && c.IsActive);
        if (category is null)
        {
            db.Categories.Add(category = new Category { Name = name });
            await db.SaveChangesAsync();
        }
        var marketing = await db.Users.FirstAsync(u => u.Role == UserRole.Marketing && u.IsActive);
        var service = await catalog.CreateServiceAsync(marketing.Id, name);
        if (service.Id is not { } line) return;
        await catalog.CreateProductAsync(marketing.Id, new ProductForm("KILO LAVANDERÍA", line, category.Id, 69, MinKilos: 6));

        var listA = await db.PriceLists.SingleAsync(l => l.IsActive && l.Tier == PriceTier.A);
        foreach (var branch in await db.Branches.Where(b => b.IsActive).ToListAsync())
            db.BranchServiceLines.Add(new BranchServiceLine { BranchId = branch.Id, ServiceLineId = line, PriceListId = listA.Id });
        await db.SaveChangesAsync();
    }

    private static async Task LoadBranchAndAdminAsync(PosDbContext db)
    {
        if (await db.Branches.AnyAsync()) return;

        var branch = new Branch { Name = "Sucursal Demo", Code = "DEMO" };
        db.Branches.Add(branch);
        db.Users.Add(new User
        {
            Name = "Admin", Role = UserRole.Admin,
            PinHash = PinHasher.Hash("1234"), BranchId = branch.Id,
        });
        await db.SaveChangesAsync();
    }

    private static async Task EnsureMarketingUserAsync(PosDbContext db)
    {
        if (await db.Users.AnyAsync(u => u.Role == UserRole.Marketing)) return;
        var branch = await db.Branches.OrderBy(b => b.Name).FirstAsync();
        db.Users.Add(new User
        {
            Name = "Mercadotecnia", Role = UserRole.Marketing,
            PinHash = PinHasher.Hash("5678"), BranchId = branch.Id,
        });
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Loads Marketing's 2026 catalog once. A database from an older version has the first
    /// sample catalog (Camisa de vestir, Almidón…) in the "General" line: it is deactivated,
    /// never deleted, and every branch moves to Lista A.
    /// </summary>
    private static async Task EnsureCatalog2026Async(PosDbContext db, CatalogImporter importer)
    {
        if (await db.ServiceLines.AnyAsync(l => l.Name == "Tintorería")) return;

        var oldLine = await db.ServiceLines.SingleOrDefaultAsync(l => l.Name == OldSampleLine);
        if (oldLine is not null)
        {
            oldLine.IsActive = false;
            await db.Products.Where(p => p.ServiceLineId == oldLine.Id).ForEachAsync(p => p.IsActive = false);
            await db.Modifiers.Where(m => m.ServiceLines.Any(s => s.ServiceLineId == oldLine.Id)).ForEachAsync(m => m.IsActive = false);
            await db.SaveChangesAsync();
            await db.ModifierGroups.Where(g => !g.Modifiers.Any(m => m.IsActive)).ForEachAsync(g => g.IsActive = false);
            await db.PriceLists.Where(l => l.Name == "Lista General").ForEachAsync(l => l.IsActive = false);
            await db.SaveChangesAsync();
        }

        var marketing = await db.Users.FirstAsync(u => u.Role == UserRole.Marketing);
        await importer.Import2026Async(marketing.Id);

        // A branch's services from retired lines or lists stop; a branch left with none sells every service from list A.
        var listA = await db.PriceLists.SingleAsync(l => l.Name == "Lista A");
        await db.BranchServiceLines.Where(s => s.IsActive && (!s.ServiceLine!.IsActive || !s.PriceList!.IsActive))
            .ForEachAsync(s => s.IsActive = false);
        await db.SaveChangesAsync();
        var lines = await db.ServiceLines.Where(l => l.IsActive).Select(l => l.Id).ToListAsync();
        foreach (var branch in await db.Branches.Where(b => !b.Services.Any(s => s.IsActive)).ToListAsync())
            db.BranchServiceLines.AddRange(lines.Select(line => new BranchServiceLine { BranchId = branch.Id, ServiceLineId = line, PriceListId = listA.Id }));
        await db.SaveChangesAsync();
    }
}

using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;
using SevenPos.Core.Data;

namespace SevenPos.Core.Catalog;

public enum CatalogImportError { NotAllowed }

/// <summary>What an import added. Rows it could not load are listed in Skipped, with the reason.</summary>
public record CatalogImportResult(int Products, int Groups, int Options, int Prices, IReadOnlyList<string> Skipped, CatalogImportError? Error = null)
{
    public bool Succeeded => Error is null;
}

/// <summary>
/// Loads Marketing's price lists (CSV, as transcribed in docs/specs) into the catalog:
/// service lines, shared modifier groups and options with the lines they apply to, categories, products, which options each
/// product offers, and one price per list. Running it again only adds what is missing or
/// changed. Rules: docs/features/real-catalog.md.
/// </summary>
public class CatalogImporter(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    /// <summary>
    /// Lines whose 2026 data is clear enough to sell. Sastrería and 7shoes wait for the client's answers
    /// (docs/specs/2026-11-26-modifier-groups-and-full-list-a.md). Lavandería's price and minimum changed
    /// after the PDF (docs/specs/2026-12-17-promise-laundry-menu.md), so it is not read from it.
    /// </summary>
    public static readonly IReadOnlyList<string> ReadyServiceLines2026 = ["Tintorería", "Planchado", "7PLUS"];

    /// <summary>Client: leather and premium take up to 20 days; every other service has the standard 72 hours.</summary>
    public const string LongServiceLine = "7PLUS";
    public const int LongServiceDays = 20;

    /// <summary>Client: only bed items offer the bed sizes.</summary>
    public const string BedCategory = "Ropa de cama y blancos";
    public static readonly IReadOnlySet<string> BedSizes = new HashSet<string> { "Matrimonial", "Queen / King" };

    /// <summary>Whether a new product of this category offers an option of its line: all of them but the bed sizes, which only bed items get.</summary>
    public static bool OfferedByDefault(Category category, Modifier option) =>
        !BedSizes.Contains(option.Name) || category.Name == BedCategory;

    private static readonly (string Column, string ListName, PriceTier Tier)[] ListColumns =
        [("list_a", "Lista A", PriceTier.A), ("list_aa", "Lista AA", PriceTier.AA), ("list_b", "Lista B", PriceTier.B), ("list_c", "Lista C", PriceTier.C)];

    /// <summary>Loads the 2026 lists embedded in this assembly, for the ready service lines.</summary>
    public async Task<CatalogImportResult> Import2026Async(Guid actorUserId)
    {
        using var products = OpenResource("catalog-2026-products.csv");
        using var modifiers = OpenResource("catalog-2026-modifiers.csv");
        return await ImportAsync(actorUserId, products, modifiers, ReadyServiceLines2026);
    }

    public async Task<CatalogImportResult> ImportAsync(Guid actorUserId, TextReader products, TextReader modifiers, IReadOnlyList<string> serviceLines)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == actorUserId);
        if (actor is not { IsActive: true, Role: UserRole.Marketing }) return new(0, 0, 0, 0, [], CatalogImportError.NotAllowed);

        // First, before anything else is added: this step saves the lists' tiers on its own.
        var listA = await EnsureListsAsync(db);
        var now = clock.GetUtcNow().UtcDateTime;
        int newProducts = 0, newGroups = 0, newOptions = 0, newPrices = 0;
        var skipped = new List<string>();

        // Service lines, in the order requested.
        var lines = new Dictionary<string, ServiceLine>();
        for (var i = 0; i < serviceLines.Count; i++)
        {
            var name = serviceLines[i];
            var line = await db.ServiceLines.SingleOrDefaultAsync(l => l.Name == name);
            if (line is null) db.ServiceLines.Add(line = new ServiceLine
            {
                Name = name, SortOrder = i + 1,
                MaxPromiseDays = name == LongServiceLine ? LongServiceDays : DeliveryPromise.StandardMaxDays,
            });
            lines[name] = line;
        }
        var lineIds = lines.Values.Select(l => l.Id).ToList();

        // Categories and options are shared by every line (ADR 0018). A new category takes the step
        // number of the row that brings it (the first line's, Tintorería's); each line the CSV lists
        // an option for is added to its "Aplica a".
        var groups = await db.ModifierGroups.Where(g => g.IsActive)
            .Include(g => g.Modifiers.Where(m => m.IsActive)).ThenInclude(m => m.ServiceLines.Where(s => s.IsActive))
            .ToListAsync();
        var appliesTo = groups.SelectMany(g => g.Modifiers).SelectMany(m => m.ServiceLines)
            .Select(s => (s.ModifierId, s.ServiceLineId)).ToHashSet();
        foreach (var row in ReadCsv(modifiers).Where(r => lines.ContainsKey(r["service"])))
        {
            if (!int.TryParse(row["step"], out var step))
            {
                skipped.Add($"{row["service"]} · {row["group"]}: {row["option"]}: no step number");
                continue;
            }
            var line = lines[row["service"]];
            var group = groups.SingleOrDefault(g => g.Name == row["group"]);
            if (group is null)
            {
                group = new ModifierGroup { Name = row["group"], SortOrder = step };
                groups.Add(group);
                db.ModifierGroups.Add(group);
                newGroups++;
            }
            var chargeType = row["charge_type"] == "fixed" ? ChargeType.Fixed : ChargeType.Percentage;
            var value = decimal.Parse(row["value"], CultureInfo.InvariantCulture);
            var option = group.Modifiers.SingleOrDefault(m => m.Name == row["option"]);
            if (option is null)
            {
                option = new Modifier
                {
                    ModifierGroupId = group.Id, Name = row["option"], ChargeType = chargeType, ChargeValue = value,
                    SortOrder = group.Modifiers.Count + 1,
                };
                // Added explicitly: our ids are set in code, so EF would take a new child of a loaded group for an existing row.
                db.Modifiers.Add(option);
                if (!group.Modifiers.Contains(option)) group.Modifiers.Add(option);
                newOptions++;
            }
            else if (option.ChargeType != chargeType || option.ChargeValue != value)
            {
                skipped.Add($"{line.Name} · {group.Name}: {option.Name}: {row["value"]} differs from the shared {option.ChargeValue:0.##}, which is kept");
            }
            if (appliesTo.Add((option.Id, line.Id)))
                db.ModifierServiceLines.Add(new ModifierServiceLine { ModifierId = option.Id, ServiceLineId = line.Id });
        }

        // Products, their options and their prices.
        var categories = await db.Categories.ToDictionaryAsync(c => c.Name);
        var existing = await db.Products.Include(p => p.Modifiers)
            .Where(p => lineIds.Contains(p.ServiceLineId)).ToListAsync();
        var currentPrices = await CurrentPricesAsync(db, now);
        var seen = new HashSet<(string Line, string Product)>();

        foreach (var row in ReadCsv(products).Where(r => lines.ContainsKey(r["service"])))
        {
            var line = lines[row["service"]];
            var name = row["product"];
            var prices = ListColumns
                .Where(c => row[c.Column] != "")
                .Select(c => (c.ListName, c.Tier, Price: decimal.Parse(row[c.Column], CultureInfo.InvariantCulture)))
                .ToList();

            if (!seen.Add((line.Name, name)))
            {
                skipped.Add($"{line.Name} · {name} (${prices.FirstOrDefault().Price:0}): repeated product");
                continue;
            }
            if (prices.FirstOrDefault() is not { Tier: PriceTier.A, Price: > 0 } a || prices.Any(p => p.Price <= 0))
            {
                skipped.Add($"{line.Name} · {name}: price $0");
                continue;
            }
            // ADR 0016: the other lists are list A plus a fixed amount; a column that says otherwise is reported.
            foreach (var other in prices.Where(p => p.Tier != PriceTier.A))
            {
                var rule = a.Price + PriceTiers.Adjustment(other.Tier);
                if (other.Price != rule) skipped.Add($"{line.Name} · {name}: {other.ListName} ${other.Price:0.##} ignored, the rule gives ${rule:0.##}");
            }

            if (!categories.TryGetValue(row["group"], out var category))
                db.Categories.Add(categories[row["group"]] = category = new Category { Name = row["group"] });

            var product = existing.SingleOrDefault(p => p.ServiceLineId == line.Id && p.Name == name);
            if (product is null)
            {
                product = new Product { ServiceLineId = line.Id, CategoryId = category.Id, Name = name, BasePrice = a.Price };
                existing.Add(product);
                db.Products.Add(product);
                newProducts++;
            }

            foreach (var option in groups.SelectMany(g => g.Modifiers).Where(m => appliesTo.Contains((m.Id, line.Id))))
            {
                if (!OfferedByDefault(category, option)) continue;
                if (product.Modifiers.Any(pm => pm.ModifierId == option.Id)) continue;
                var offer = new ProductModifier { ProductId = product.Id, ModifierId = option.Id };
                db.ProductModifiers.Add(offer);
                if (!product.Modifiers.Contains(offer)) product.Modifiers.Add(offer);
            }

            if (currentPrices.TryGetValue((listA.Id, product.Id), out var current) && current == a.Price) continue;
            db.PriceListItems.Add(new PriceListItem
            {
                PriceListId = listA.Id, ProductId = product.Id, Price = a.Price,
                EffectiveFromUtc = now, SetByUserId = actor.Id,
            });
            newPrices++;
        }

        db.AuditLogs.Add(new AuditLog
        {
            UserId = actor.Id,
            BranchId = actor.BranchId,
            Action = "CATALOG_IMPORTED",
            NewValue = JsonSerializer.Serialize(new
            {
                serviceLines, products = newProducts, groups = newGroups, options = newOptions, prices = newPrices, skipped,
            }),
            CreatedAtUtc = now,
        });
        await db.SaveChangesAsync();
        return new(newProducts, newGroups, newOptions, newPrices, skipped);
    }

    /// <summary>
    /// Makes sure the four client lists exist with their tier, and returns list A. A list
    /// named like the client's ("Lista AA") is reused and given its tier; otherwise the
    /// active list of that tier is reused; otherwise the list is created.
    /// </summary>
    private static async Task<PriceList> EnsureListsAsync(PosDbContext db)
    {
        var all = await db.PriceLists.ToListAsync();
        var byTier = new Dictionary<PriceTier, PriceList>();
        foreach (var (_, listName, tier) in ListColumns)
            if (all.SingleOrDefault(l => l.Name == listName) is { } named) byTier[tier] = named;
        foreach (var (_, _, tier) in ListColumns)
            if (!byTier.ContainsKey(tier) && all.FirstOrDefault(l => l.IsActive && l.Tier == tier && !byTier.ContainsValue(l)) is { } same)
                byTier[tier] = same;

        // Retier the reused lists first, then add the missing ones: one active list per tier at every step.
        foreach (var (tier, list) in byTier) list.Tier = tier;
        await db.SaveChangesAsync();
        foreach (var (_, listName, tier) in ListColumns.Where(c => !byTier.ContainsKey(c.Tier)))
            db.PriceLists.Add(byTier[tier] = new PriceList { Name = listName, Tier = tier });
        return byTier[PriceTier.A];
    }

    /// <summary>(list, product) → the price in effect now.</summary>
    private static async Task<Dictionary<(Guid, Guid), decimal>> CurrentPricesAsync(PosDbContext db, DateTime now)
    {
        var items = await db.PriceListItems.Where(i => i.EffectiveFromUtc <= now)
            .Select(i => new { i.PriceListId, i.ProductId, i.Price, i.EffectiveFromUtc })
            .ToListAsync();
        return items
            .GroupBy(i => (i.PriceListId, i.ProductId))
            .ToDictionary(g => g.Key, g => g.MaxBy(i => i.EffectiveFromUtc)!.Price);
    }

    /// <summary>Reads a CSV with a header row; quoted fields may contain commas.</summary>
    private static IEnumerable<Dictionary<string, string>> ReadCsv(TextReader reader)
    {
        using var parser = new TextFieldParser(reader) { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = true };
        parser.SetDelimiters(",");
        var header = parser.ReadFields() ?? [];
        while (!parser.EndOfData)
        {
            var fields = parser.ReadFields();
            if (fields is null || fields.All(f => f == "")) continue;
            yield return header.Select((h, i) => (h, Value: i < fields.Length ? fields[i] : "")).ToDictionary(x => x.h, x => x.Value);
        }
    }

    private static StreamReader OpenResource(string name) => new(
        typeof(CatalogImporter).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException($"Embedded resource {name} not found."));
}

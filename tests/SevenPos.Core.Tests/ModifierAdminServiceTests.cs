using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using SevenPos.Core.Catalog;
using SevenPos.Core.Organization;

namespace SevenPos.Core.Tests;

/// <summary>One test per rule of Modificadores in docs/features/catalog-admin.md (ADR 0018).</summary>
public class ModifierAdminServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 11, 18, 0, 0, TimeSpan.Zero));
    private readonly ModifierAdminService _modifiers;
    private readonly PriceListService _prices;

    private readonly PriceList _listA = new() { Name = "Lista A", Tier = PriceTier.A };
    private readonly Branch _branch;
    private readonly ServiceLine _dryCleaning = new() { Name = "Tintorería", SortOrder = 1 };
    private readonly ServiceLine _ironing = new() { Name = "Planchado", SortOrder = 2 };
    private readonly ModifierGroup _size = new() { Name = "Tamaño", SortOrder = 1 };
    private readonly ModifierGroup _fabric = new() { Name = "Textil", SortOrder = 2 };
    private readonly ModifierGroup _filling = new() { Name = "Relleno", SortOrder = 4 };
    private readonly Modifier _medium, _kingSize, _linen;
    private readonly Category _clothes = new() { Name = "Prendas" };
    private readonly Category _bedding = new() { Name = CatalogImporter.BedCategory };
    private readonly Product _shirt, _quilt, _ironedShirt;
    private readonly User _marketing, _admin, _cashier;

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public ModifierAdminServiceTests()
    {
        _modifiers = new ModifierAdminService(_database, _clock);
        _prices = new PriceListService(_database, _clock);
        _branch = new Branch { Name = "Leones", Code = "LEO", Services = TestBranches.Selling(_listA, _dryCleaning, _ironing) };
        _medium = new Modifier { ModifierGroupId = _size.Id, Name = "Mediano", ChargeType = ChargeType.Percentage, ChargeValue = 15, SortOrder = 1 };
        _kingSize = new Modifier { ModifierGroupId = _size.Id, Name = "Queen / King", ChargeType = ChargeType.Percentage, ChargeValue = 20, SortOrder = 2 };
        _linen = new Modifier { ModifierGroupId = _fabric.Id, Name = "Lino", ChargeType = ChargeType.Percentage, ChargeValue = 15, SortOrder = 1 };
        _shirt = new Product { ServiceLineId = _dryCleaning.Id, CategoryId = _clothes.Id, Name = "CAMISA", BasePrice = 89 };
        _quilt = new Product { ServiceLineId = _dryCleaning.Id, CategoryId = _bedding.Id, Name = "EDREDON", BasePrice = 235 };
        _ironedShirt = new Product { ServiceLineId = _ironing.Id, CategoryId = _clothes.Id, Name = "CAMISA", BasePrice = 49 };
        _marketing = new User { Name = "Mónica", PinHash = "x", Role = UserRole.Marketing, BranchId = _branch.Id };
        _admin = new User { Name = "Ana", PinHash = "x", Role = UserRole.Admin, BranchId = _branch.Id };
        _cashier = new User { Name = "Carlos", PinHash = "x", Role = UserRole.Cashier, BranchId = _branch.Id };

        using var db = _database.CreateDbContext();
        db.PriceLists.Add(_listA);
        db.Branches.Add(_branch);
        db.ServiceLines.AddRange(_dryCleaning, _ironing);
        db.ModifierGroups.AddRange(_size, _fabric, _filling);
        db.Modifiers.AddRange(_medium, _kingSize, _linen);
        db.ModifierServiceLines.AddRange(
            new ModifierServiceLine { ModifierId = _medium.Id, ServiceLineId = _dryCleaning.Id },
            new ModifierServiceLine { ModifierId = _medium.Id, ServiceLineId = _ironing.Id },
            new ModifierServiceLine { ModifierId = _kingSize.Id, ServiceLineId = _dryCleaning.Id },
            new ModifierServiceLine { ModifierId = _linen.Id, ServiceLineId = _dryCleaning.Id },
            new ModifierServiceLine { ModifierId = _linen.Id, ServiceLineId = _ironing.Id });
        db.Categories.AddRange(_clothes, _bedding);
        db.Products.AddRange(_shirt, _quilt, _ironedShirt);
        db.ProductModifiers.AddRange(
            new ProductModifier { ProductId = _shirt.Id, ModifierId = _medium.Id },
            new ProductModifier { ProductId = _shirt.Id, ModifierId = _linen.Id },
            new ProductModifier { ProductId = _quilt.Id, ModifierId = _medium.Id },
            new ProductModifier { ProductId = _quilt.Id, ModifierId = _kingSize.Id },
            new ProductModifier { ProductId = _ironedShirt.Id, ModifierId = _medium.Id },
            new ProductModifier { ProductId = _ironedShirt.Id, ModifierId = _linen.Id });
        db.Users.AddRange(_marketing, _admin, _cashier);
        db.PriceListItems.AddRange(
            new PriceListItem { PriceListId = _listA.Id, ProductId = _shirt.Id, Price = 100, EffectiveFromUtc = Now.AddDays(-1), SetByUserId = _marketing.Id },
            new PriceListItem { PriceListId = _listA.Id, ProductId = _quilt.Id, Price = 235, EffectiveFromUtc = Now.AddDays(-1), SetByUserId = _marketing.Id },
            new PriceListItem { PriceListId = _listA.Id, ProductId = _ironedShirt.Id, Price = 49, EffectiveFromUtc = Now.AddDays(-1), SetByUserId = _marketing.Id });
        db.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    private ModifierForm Form(string name = "Seda", ModifierGroup? category = null, ChargeType type = ChargeType.Percentage,
        decimal value = 20, ServiceLine[]? services = null, bool offer = false) =>
        new(name, (category ?? _fabric).Id, type, value, (services ?? [_dryCleaning]).Select(s => s.Id).ToList(), offer);

    private async Task<List<string>> OfferedAsync(Guid productId)
    {
        await using var db = _database.CreateDbContext();
        return await db.ProductModifiers.Where(pm => pm.ProductId == productId && pm.IsActive)
            .Select(pm => pm.Modifier!.Name).OrderBy(n => n).ToListAsync();
    }

    private async Task<List<string>> AuditAsync()
    {
        await using var db = _database.CreateDbContext();
        // Sorted by name: entries saved together have the same time.
        return await db.AuditLogs.Select(a => a.Action).OrderBy(a => a).ToListAsync();
    }

    // ---------- Who edits (ADR 0017) ----------

    [Theory]
    [InlineData(UserRole.Cashier)]
    [InlineData(UserRole.Manager)]
    public async Task Edits_ByBranchStaff_AreRefused_AndSaveNothing(UserRole role)
    {
        await using (var db = _database.CreateDbContext())
        {
            (await db.Users.SingleAsync(u => u.Id == _cashier.Id)).Role = role;
            await db.SaveChangesAsync();
        }

        Assert.Equal(CatalogError.NotAllowed, (await _modifiers.CreateCategoryAsync(_cashier.Id, "Espesor")).Error);
        Assert.Equal(CatalogError.NotAllowed, (await _modifiers.CreateModifierAsync(_cashier.Id, Form())).Error);
        Assert.Equal(CatalogError.NotAllowed, (await _modifiers.UpdateModifierAsync(_cashier.Id, _linen.Id, Form("Lino", value: 90))).Error);
        Assert.Equal(CatalogError.NotAllowed, (await _modifiers.DeactivateModifierAsync(_cashier.Id, _linen.Id)).Error);
        Assert.Empty(await AuditAsync());
    }

    // ---------- Categorías ----------

    [Fact]
    public async Task Categories_ListTheActiveOnesInStepOrder_WithHowManyOptions()
    {
        var categories = await _modifiers.GetCategoriesAsync();

        Assert.Equal([("Tamaño", 1, 2), ("Textil", 2, 1), ("Relleno", 4, 0)], categories.Select(c => (c.Name, c.Step, c.Options)));
    }

    [Fact]
    public async Task CreateCategory_GoesLastInTheStepOrder_AndRefusesARepeatedName()
    {
        Assert.True((await _modifiers.CreateCategoryAsync(_admin.Id, "  Espesor ")).Succeeded);
        Assert.Equal(CatalogError.DuplicateName, (await _modifiers.CreateCategoryAsync(_admin.Id, "TEXTIL")).Error);

        Assert.Equal(["Tamaño", "Textil", "Relleno", "Espesor"], (await _modifiers.GetCategoriesAsync()).Select(c => c.Name));
        Assert.Equal(["MODIFIER_CATEGORY_CREATED"], await AuditAsync());
    }

    // ---------- Modificadores: the list ----------

    [Fact]
    public async Task Modifiers_ListTheActiveOnesByStep_WithTheirServicesAndHowManyProductsOfferThem()
    {
        var list = await _modifiers.GetModifiersAsync(new ModifierFilter());

        Assert.Equal(
            [("Mediano", "Tamaño", "Tintorería, Planchado", 3), ("Queen / King", "Tamaño", "Tintorería", 1), ("Lino", "Textil", "Tintorería, Planchado", 2)],
            list.Rows.Select(r => (r.Name, r.Category, string.Join(", ", r.AppliesTo.Select(s => s.Name)), r.Products)));
        Assert.Equal((ChargeType.Percentage, 15m), (list.Rows[0].Type, list.Rows[0].Value));
        Assert.Equal(3, list.Total);
    }

    [Fact]
    public async Task Modifiers_SearchByName_FilterByCategoryAndService()
    {
        Assert.Equal(["Lino"], (await _modifiers.GetModifiersAsync(new ModifierFilter(Search: "LIN"))).Rows.Select(r => r.Name));
        Assert.Equal(["Lino"], (await _modifiers.GetModifiersAsync(new ModifierFilter(CategoryId: _fabric.Id))).Rows.Select(r => r.Name));
        Assert.Equal(["Mediano", "Lino"], (await _modifiers.GetModifiersAsync(new ModifierFilter(ServiceLineId: _ironing.Id))).Rows.Select(r => r.Name));
    }

    // ---------- Modificadores: create, edit, deactivate ----------

    [Fact]
    public async Task CreateModifier_SavesItWithItsServices_WithoutOfferingItYet()
    {
        var result = await _modifiers.CreateModifierAsync(_admin.Id, Form("  Seda ", services: [_dryCleaning, _ironing]));

        Assert.True(result.Succeeded);
        var row = (await _modifiers.GetModifiersAsync(new ModifierFilter(Search: "Seda"))).Rows.Single();
        Assert.Equal(("Seda", "Textil", 20m, 0), (row.Name, row.Category, row.Value, row.Products));
        Assert.Equal([_dryCleaning.Id, _ironing.Id], row.AppliesTo.Select(s => s.Id));
        Assert.Equal(["MODIFIER_CREATED"], await AuditAsync());
    }

    [Fact]
    public async Task CreateModifier_OfferedToProducts_GoesToTheActiveProductsOfItsServices_FollowingTheBedRule()
    {
        await _modifiers.CreateModifierAsync(_admin.Id, Form("Seda", services: [_dryCleaning], offer: true));
        await _modifiers.CreateModifierAsync(_admin.Id, Form("Matrimonial", category: _size, value: 15, services: [_dryCleaning], offer: true));

        Assert.Equal(["Lino", "Mediano", "Seda"], await OfferedAsync(_shirt.Id));
        Assert.Equal(["Matrimonial", "Mediano", "Queen / King", "Seda"], await OfferedAsync(_quilt.Id));
        Assert.Equal(["Lino", "Mediano"], await OfferedAsync(_ironedShirt.Id));
    }

    [Theory]
    [InlineData("", ChargeType.Percentage, 20, CatalogError.NameRequired)]
    [InlineData("lino", ChargeType.Percentage, 20, CatalogError.DuplicateName)]
    [InlineData("Seda", ChargeType.Percentage, 0, CatalogError.InvalidValue)]
    [InlineData("Seda", ChargeType.Percentage, 100.5, CatalogError.InvalidValue)]
    [InlineData("Seda", ChargeType.Fixed, 10.005, CatalogError.InvalidValue)]
    [InlineData("Seda", ChargeType.Fixed, -5, CatalogError.InvalidValue)]
    public async Task CreateModifier_RefusesAnEmptyOrRepeatedName_OrABadValue(string name, ChargeType type, decimal value, CatalogError error)
    {
        Assert.Equal(error, (await _modifiers.CreateModifierAsync(_admin.Id, Form(name, type: type, value: value))).Error);
        Assert.Empty(await AuditAsync());
    }

    [Fact]
    public async Task CreateModifier_NeedsAServiceAndAKnownCategory()
    {
        Assert.Equal(CatalogError.ServiceRequired, (await _modifiers.CreateModifierAsync(_admin.Id, Form(services: []))).Error);
        Assert.Equal(CatalogError.ServiceNotFound,
            (await _modifiers.CreateModifierAsync(_admin.Id, Form() with { ServiceLineIds = [Guid.NewGuid()] })).Error);
        Assert.Equal(CatalogError.CategoryNotFound,
            (await _modifiers.CreateModifierAsync(_admin.Id, Form() with { CategoryId = Guid.NewGuid() })).Error);
    }

    [Fact]
    public async Task CreateModifier_TheSameNameIsAllowedInAnotherCategory()
    {
        Assert.True((await _modifiers.CreateModifierAsync(_admin.Id, Form("Seda"))).Succeeded);
        Assert.True((await _modifiers.CreateModifierAsync(_admin.Id, Form("Seda", category: _filling, value: 10))).Succeeded);
    }

    [Fact]
    public async Task UpdateModifier_ANewValue_IsChargedInEveryServiceFromTheNextSale()
    {
        var result = await _modifiers.UpdateModifierAsync(_marketing.Id, _linen.Id, Form("Lino", value: 25, services: [_dryCleaning, _ironing]));

        Assert.True(result.Succeeded);
        var catalog = await _prices.GetBranchCatalogAsync(_branch.Id);
        Assert.All(catalog.Where(e => e.Product.Name == "CAMISA"),
            e => Assert.Equal(25m, e.Product.Modifiers.Single(pm => pm.ModifierId == _linen.Id).Modifier!.ChargeValue));
        Assert.Equal(["MODIFIER_UPDATED"], await AuditAsync());
    }

    [Fact]
    public async Task UpdateModifier_TakingAServiceOut_TakesItOffThatServicesProducts()
    {
        await _modifiers.UpdateModifierAsync(_marketing.Id, _linen.Id, Form("Lino", value: 15, services: [_dryCleaning]));

        Assert.Equal(["Lino", "Mediano"], await OfferedAsync(_shirt.Id));
        Assert.Equal(["Mediano"], await OfferedAsync(_ironedShirt.Id));
    }

    [Fact]
    public async Task UpdateModifier_AddingAServiceWithOffer_GivesItToThatServicesProducts()
    {
        await _modifiers.UpdateModifierAsync(_marketing.Id, _kingSize.Id, Form("Queen / King", category: _size, services: [_dryCleaning, _ironing], offer: true));

        // Queen / King is a bed size: only bed items get it (Planchado has none here).
        Assert.Equal(["Lino", "Mediano"], await OfferedAsync(_ironedShirt.Id));

        await _modifiers.UpdateModifierAsync(_marketing.Id, _linen.Id, Form("Lino", value: 15, services: [_dryCleaning]));
        await _modifiers.UpdateModifierAsync(_marketing.Id, _linen.Id, Form("Lino", value: 15, services: [_dryCleaning, _ironing], offer: true));
        Assert.Equal(["Lino", "Mediano"], await OfferedAsync(_ironedShirt.Id));
    }

    [Fact]
    public async Task UpdateModifier_ToAnotherCategory_MovesIt_ButNotToARepeatedName()
    {
        Assert.True((await _modifiers.UpdateModifierAsync(_marketing.Id, _linen.Id, Form("Lino", category: _filling, value: 15, services: [_dryCleaning, _ironing]))).Succeeded);
        Assert.Equal(CatalogError.DuplicateName,
            (await _modifiers.UpdateModifierAsync(_marketing.Id, _kingSize.Id, Form("MEDIANO", category: _size, services: [_dryCleaning]))).Error);

        Assert.Equal("Relleno", (await _modifiers.GetModifiersAsync(new ModifierFilter(Search: "Lino"))).Rows.Single().Category);
    }

    [Fact]
    public async Task DeactivateModifier_TakesItOutOfTheListAndOfWhatBranchesSell()
    {
        Assert.True((await _modifiers.DeactivateModifierAsync(_marketing.Id, _linen.Id)).Succeeded);

        Assert.DoesNotContain((await _modifiers.GetModifiersAsync(new ModifierFilter())).Rows, r => r.Name == "Lino");
        var shirt = (await _prices.GetBranchCatalogAsync(_branch.Id)).Single(e => e.Product.Id == _shirt.Id);
        Assert.Equal(["Mediano"], shirt.Product.Modifiers.Select(pm => pm.Modifier!.Name));
        Assert.Equal(["MODIFIER_DEACTIVATED"], await AuditAsync());
        // A deactivated name can be used again.
        Assert.True((await _modifiers.CreateModifierAsync(_marketing.Id, Form("Lino"))).Succeeded);
    }

    [Fact]
    public async Task UnknownModifier_IsNotFound()
    {
        Assert.Equal(CatalogError.NotFound, (await _modifiers.UpdateModifierAsync(_marketing.Id, Guid.NewGuid(), Form())).Error);
        Assert.Equal(CatalogError.NotFound, (await _modifiers.DeactivateModifierAsync(_marketing.Id, Guid.NewGuid())).Error);
    }
}

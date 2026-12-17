using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using SevenPos.Core.Catalog;
using SevenPos.Core.Organization;

namespace SevenPos.Core.Tests;

/// <summary>One test per rule in docs/features/catalog-admin.md.</summary>
public class CatalogAdminServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 11, 18, 0, 0, TimeSpan.Zero));
    private readonly CatalogAdminService _catalog;
    private readonly PriceListService _prices;

    private readonly PriceList _listA = new() { Name = "Lista A", Tier = PriceTier.A };
    private readonly Branch _branch;
    private readonly ServiceLine _dryCleaning = new() { Name = "Tintorería", SortOrder = 1 };
    private readonly ServiceLine _ironing = new() { Name = "Planchado", SortOrder = 2 };
    private readonly ModifierGroup _size, _starch;
    private readonly Modifier _medium, _kingSize, _heavyStarch;
    private readonly Category _clothes = new() { Name = "Prendas" };
    private readonly Category _bedding = new() { Name = CatalogImporter.BedCategory };
    private readonly Product _shirt, _quilt, _oldCoat;
    private readonly User _marketing, _admin, _cashier;

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public CatalogAdminServiceTests()
    {
        _catalog = new CatalogAdminService(_database, _clock);
        _prices = new PriceListService(_database, _clock);
        _branch = new Branch { Name = "Leones", Code = "LEO", Services = TestBranches.Selling(_listA, _dryCleaning, _ironing) };
        // Shared modifiers (ADR 0018): Mediano applies to both services, Queen / King to Tintorería, Rígido to Planchado.
        _size = new ModifierGroup { Name = "Tamaño", SortOrder = 1 };
        _starch = new ModifierGroup { Name = "Almidón", SortOrder = 6 };
        _medium = new Modifier { ModifierGroupId = _size.Id, Name = "Mediano", ChargeType = ChargeType.Percentage, ChargeValue = 15, SortOrder = 1 };
        _kingSize = new Modifier { ModifierGroupId = _size.Id, Name = "Queen / King", ChargeType = ChargeType.Percentage, ChargeValue = 20, SortOrder = 2 };
        _heavyStarch = new Modifier { ModifierGroupId = _starch.Id, Name = "Rígido", ChargeType = ChargeType.Percentage, ChargeValue = 15, SortOrder = 1 };
        _shirt = new Product { ServiceLineId = _dryCleaning.Id, CategoryId = _clothes.Id, Name = "CAMISA", BasePrice = 89 };
        _quilt = new Product { ServiceLineId = _dryCleaning.Id, CategoryId = _bedding.Id, Name = "EDREDON", BasePrice = 235 };
        _oldCoat = new Product { ServiceLineId = _dryCleaning.Id, CategoryId = _clothes.Id, Name = "ABRIGO VIEJO", BasePrice = 90, IsActive = false };
        _marketing = new User { Name = "Mónica", PinHash = "x", Role = UserRole.Marketing, BranchId = _branch.Id };
        _admin = new User { Name = "Ana", PinHash = "x", Role = UserRole.Admin, BranchId = _branch.Id };
        _cashier = new User { Name = "Carlos", PinHash = "x", Role = UserRole.Cashier, BranchId = _branch.Id };

        using var db = _database.CreateDbContext();
        db.PriceLists.Add(_listA);
        db.Branches.Add(_branch);
        db.ServiceLines.AddRange(_dryCleaning, _ironing);
        db.ModifierGroups.AddRange(_size, _starch);
        db.Modifiers.AddRange(_medium, _kingSize, _heavyStarch);
        db.ModifierServiceLines.AddRange(
            new ModifierServiceLine { ModifierId = _medium.Id, ServiceLineId = _dryCleaning.Id },
            new ModifierServiceLine { ModifierId = _medium.Id, ServiceLineId = _ironing.Id },
            new ModifierServiceLine { ModifierId = _kingSize.Id, ServiceLineId = _dryCleaning.Id },
            new ModifierServiceLine { ModifierId = _heavyStarch.Id, ServiceLineId = _ironing.Id });
        db.Categories.AddRange(_clothes, _bedding);
        db.Products.AddRange(_shirt, _quilt, _oldCoat);
        db.Users.AddRange(_marketing, _admin, _cashier);
        db.PriceListItems.AddRange(
            new PriceListItem { PriceListId = _listA.Id, ProductId = _shirt.Id, Price = 89, EffectiveFromUtc = Now.AddDays(-1), SetByUserId = _marketing.Id },
            new PriceListItem { PriceListId = _listA.Id, ProductId = _quilt.Id, Price = 235, EffectiveFromUtc = Now.AddDays(-1), SetByUserId = _marketing.Id });
        db.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    private ProductForm Form(string name = "MANTEL", ServiceLine? line = null, Category? category = null, decimal price = 120,
        Modifier[]? modifiers = null) =>
        new(name, (line ?? _dryCleaning).Id, (category ?? _clothes).Id, price, modifiers?.Select(m => m.Id).ToList());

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

        Assert.Equal(CatalogError.NotAllowed, (await _catalog.CreateServiceAsync(_cashier.Id, "Sastrería")).Error);
        Assert.Equal(CatalogError.NotAllowed, (await _catalog.CreateProductAsync(_cashier.Id, Form())).Error);
        Assert.Equal(CatalogError.NotAllowed, (await _catalog.UpdateProductAsync(_cashier.Id, _shirt.Id, Form("CAMISA", price: 1000))).Error);
        Assert.Equal(CatalogError.NotAllowed, (await _catalog.DeactivateProductAsync(_cashier.Id, _shirt.Id)).Error);
        Assert.Equal(2, (await _catalog.GetServicesAsync()).Count);
        Assert.Empty(await AuditAsync());
    }

    [Fact]
    public async Task Edits_ByAnInactiveEditor_AreRefused()
    {
        await using (var db = _database.CreateDbContext())
        {
            (await db.Users.SingleAsync(u => u.Id == _admin.Id)).IsActive = false;
            await db.SaveChangesAsync();
        }

        Assert.Equal(CatalogError.NotAllowed, (await _catalog.CreateServiceAsync(_admin.Id, "Sastrería")).Error);
    }

    // ---------- Servicios ----------

    [Fact]
    public async Task Services_ListTheActiveLinesInOrder_WithHowManyActiveProducts()
    {
        var services = await _catalog.GetServicesAsync();

        Assert.Equal([("Tintorería", 2), ("Planchado", 0)], services.Select(s => (s.Name, s.Products)));
    }

    [Fact]
    public async Task CreateService_AddsItLast_AndAudits()
    {
        var result = await _catalog.CreateServiceAsync(_admin.Id, "  Sastrería ");

        Assert.True(result.Succeeded);
        Assert.Equal(["Tintorería", "Planchado", "Sastrería"], (await _catalog.GetServicesAsync()).Select(s => s.Name));
        Assert.Equal(["SERVICE_CREATED"], await AuditAsync());
    }

    [Theory]
    [InlineData("", CatalogError.NameRequired)]
    [InlineData("   ", CatalogError.NameRequired)]
    [InlineData("planchado", CatalogError.DuplicateName)]
    public async Task CreateService_RefusesAnEmptyOrRepeatedName(string name, CatalogError error)
    {
        Assert.Equal(error, (await _catalog.CreateServiceAsync(_marketing.Id, name)).Error);
    }

    [Fact]
    public async Task CreateService_RefusesANameTooLong()
    {
        var result = await _catalog.CreateServiceAsync(_marketing.Id, new string('x', CatalogAdminService.MaxNameLength + 1));

        Assert.Equal(CatalogError.NameTooLong, result.Error);
    }

    [Fact]
    public async Task RenameService_ChangesTheName_AndAudits_ButNotToAnotherServicesName()
    {
        Assert.True((await _catalog.UpdateServiceAsync(_marketing.Id, _ironing.Id, "Planchado exprés")).Succeeded);
        Assert.Equal(CatalogError.DuplicateName, (await _catalog.UpdateServiceAsync(_marketing.Id, _ironing.Id, "TINTORERÍA")).Error);

        Assert.Equal("Planchado exprés", (await _catalog.GetServicesAsync())[1].Name);
        Assert.Equal(["SERVICE_UPDATED"], await AuditAsync());
    }

    [Fact]
    public async Task Service_HasAMaximumPromise_Of3DaysUnlessAnEditorChangesIt()
    {
        Assert.Equal([3, 3], (await _catalog.GetServicesAsync()).Select(s => s.MaxPromiseDays));

        Assert.True((await _catalog.UpdateServiceAsync(_admin.Id, _ironing.Id, "Planchado", maxPromiseDays: 20)).Succeeded);
        Assert.True((await _catalog.CreateServiceAsync(_marketing.Id, "Pieles", maxPromiseDays: 15)).Succeeded);
        Assert.Equal([3, 20, 15], (await _catalog.GetServicesAsync()).Select(s => s.MaxPromiseDays));

        // Renaming keeps it.
        Assert.True((await _catalog.UpdateServiceAsync(_admin.Id, _ironing.Id, "Planchado fino")).Succeeded);
        Assert.Equal(20, (await _catalog.GetServicesAsync())[1].MaxPromiseDays);

        Assert.Equal(CatalogError.InvalidPromiseDays, (await _catalog.UpdateServiceAsync(_admin.Id, _ironing.Id, "Planchado", 2)).Error);
        Assert.Equal(CatalogError.InvalidPromiseDays, (await _catalog.CreateServiceAsync(_admin.Id, "Otro", 91)).Error);
        Assert.Equal(CatalogError.NotAllowed, (await _catalog.UpdateServiceAsync(_cashier.Id, _ironing.Id, "Planchado", 5)).Error);
    }

    [Fact]
    public async Task Product_CanBeSoldByTheKilo_WithAMinimum()
    {
        ProductForm Form(int? minKilos) => new("KILO", _ironing.Id, _clothes.Id, 69, MinKilos: minKilos);

        var created = await _catalog.CreateProductAsync(_admin.Id, Form(6));
        Assert.True(created.Succeeded);
        async Task<int?> MinKilosAsync() => (await _catalog.GetProductsAsync(new ProductFilter("KILO"))).Rows.Single().MinKilos;
        Assert.Equal(6, await MinKilosAsync());

        Assert.Equal(CatalogError.InvalidMinKilos, (await _catalog.UpdateProductAsync(_admin.Id, created.Id!.Value, Form(0))).Error);
        Assert.Equal(CatalogError.InvalidMinKilos, (await _catalog.UpdateProductAsync(_admin.Id, created.Id!.Value, Form(101))).Error);
        Assert.True((await _catalog.UpdateProductAsync(_admin.Id, created.Id!.Value, Form(null))).Succeeded);
        Assert.Null(await MinKilosAsync());
    }

    [Fact]
    public async Task DeactivateService_WithActiveProducts_IsRefused()
    {
        Assert.Equal(CatalogError.HasProducts, (await _catalog.DeactivateServiceAsync(_marketing.Id, _dryCleaning.Id)).Error);
    }

    [Fact]
    public async Task DeactivateService_WithoutProducts_LeavesTheList_AndAudits()
    {
        Assert.True((await _catalog.DeactivateServiceAsync(_marketing.Id, _ironing.Id)).Succeeded);

        Assert.Equal(["Tintorería"], (await _catalog.GetServicesAsync()).Select(s => s.Name));
        Assert.Equal(["SERVICE_DEACTIVATED"], await AuditAsync());
    }

    // ---------- Productos: the list ----------

    [Fact]
    public async Task Products_ListTheActiveOnes_WithServiceGroupAndListAPrice_AndTheTotal()
    {
        var list = await _catalog.GetProductsAsync(new ProductFilter());

        Assert.Equal(
            [new ProductRow(_shirt.Id, "CAMISA", _dryCleaning.Id, "Tintorería", _clothes.Id, "Prendas", 89m),
             new ProductRow(_quilt.Id, "EDREDON", _dryCleaning.Id, "Tintorería", _bedding.Id, CatalogImporter.BedCategory, 235m)],
            list.Rows);
        Assert.Equal(2, list.Total);
    }

    [Fact]
    public async Task Products_SearchByPartOfTheName_FilterByServiceAndGroup()
    {
        await _catalog.CreateProductAsync(_marketing.Id, Form("CAMISA", line: _ironing, price: 49));

        var search = await _catalog.GetProductsAsync(new ProductFilter(Search: "misa"));
        var ironing = await _catalog.GetProductsAsync(new ProductFilter(ServiceLineId: _ironing.Id));
        var bedding = await _catalog.GetProductsAsync(new ProductFilter(CategoryId: _bedding.Id));
        var wildcard = await _catalog.GetProductsAsync(new ProductFilter(Search: "%"));

        Assert.Equal([("CAMISA", "Tintorería"), ("CAMISA", "Planchado")], search.Rows.Select(r => (r.Name, r.Service)));
        Assert.Equal([49m], ironing.Rows.Select(r => r.Price));
        Assert.Equal(["EDREDON"], bedding.Rows.Select(r => r.Name));
        Assert.Empty(wildcard.Rows);
        Assert.Equal(3, search.Total);
    }

    // ---------- Productos: create, edit, deactivate ----------

    [Fact]
    public async Task CreateProduct_SavesItWithItsListAPrice_AndTheModifiersOfItsService()
    {
        var result = await _catalog.CreateProductAsync(_admin.Id, Form("  MANTEL ", price: 120));

        Assert.True(result.Succeeded);
        var entry = (await _prices.GetBranchCatalogAsync(_branch.Id)).Single(e => e.Product.Id == result.Id);
        Assert.Equal(("MANTEL", 120m), (entry.Product.Name, entry.Price));
        // The bed sizes go only to bed items, like the importer (docs/features/real-catalog.md rule 9).
        Assert.Equal(["Mediano"], entry.Product.Modifiers.Select(m => m.Modifier!.Name));
        Assert.Equal(["PRICE_CHANGED", "PRODUCT_CREATED"], await AuditAsync());
    }

    [Fact]
    public async Task CreateProduct_ForBedding_GetsTheBedSizesToo()
    {
        var result = await _catalog.CreateProductAsync(_admin.Id, Form("COBIJA", category: _bedding));

        await using var db = _database.CreateDbContext();
        var names = await db.ProductModifiers.Where(pm => pm.ProductId == result.Id).Select(pm => pm.Modifier!.Name).OrderBy(n => n).ToListAsync();
        Assert.Equal(["Mediano", "Queen / King"], names);
    }

    [Fact]
    public async Task CreateProduct_TheSameNameIsAllowedInAnotherService_NotInTheSameOne()
    {
        Assert.Equal(CatalogError.DuplicateName, (await _catalog.CreateProductAsync(_admin.Id, Form("camisa"))).Error);
        Assert.True((await _catalog.CreateProductAsync(_admin.Id, Form("CAMISA", line: _ironing, price: 49))).Succeeded);
        // An inactive product's name can be used again.
        Assert.True((await _catalog.CreateProductAsync(_admin.Id, Form("ABRIGO VIEJO"))).Succeeded);
    }

    [Theory]
    [InlineData("", 120, CatalogError.NameRequired)]
    [InlineData("MANTEL", 0, CatalogError.InvalidPrice)]
    [InlineData("MANTEL", 10.005, CatalogError.InvalidPrice)]
    [InlineData("MANTEL", 20, CatalogError.PriceTooLow)]
    public async Task CreateProduct_RefusesAnEmptyNameOrABadPrice(string name, decimal price, CatalogError error)
    {
        Assert.Equal(error, (await _catalog.CreateProductAsync(_admin.Id, Form(name, price: price))).Error);
        Assert.Empty(await AuditAsync());
    }

    [Fact]
    public async Task CreateProduct_RefusesAnUnknownServiceOrGroup()
    {
        Assert.Equal(CatalogError.ServiceNotFound,
            (await _catalog.CreateProductAsync(_admin.Id, new ProductForm("MANTEL", Guid.NewGuid(), _clothes.Id, 120))).Error);
        Assert.Equal(CatalogError.CategoryNotFound,
            (await _catalog.CreateProductAsync(_admin.Id, new ProductForm("MANTEL", _dryCleaning.Id, Guid.NewGuid(), 120))).Error);
    }

    [Fact]
    public async Task UpdateProduct_ChangesNameGroupAndPrice_KeepingThePriceHistory()
    {
        var result = await _catalog.UpdateProductAsync(_marketing.Id, _shirt.Id, Form("CAMISA DE VESTIR", category: _bedding, price: 95));

        Assert.True(result.Succeeded);
        var row = (await _catalog.GetProductsAsync(new ProductFilter(Search: "vestir"))).Rows.Single();
        Assert.Equal(("CAMISA DE VESTIR", CatalogImporter.BedCategory, 95m), (row.Name, row.Category, row.Price));
        Assert.Equal([95m, 89m], (await _prices.GetHistoryAsync(_listA.Id, _shirt.Id)).Select(h => h.Price));
        Assert.Equal(["PRICE_CHANGED", "PRODUCT_UPDATED"], await AuditAsync());
    }

    [Fact]
    public async Task UpdateProduct_WithTheSamePrice_AddsNoPriceRow()
    {
        await _catalog.UpdateProductAsync(_marketing.Id, _shirt.Id, Form("CAMISA", price: 89));

        Assert.Single(await _prices.GetHistoryAsync(_listA.Id, _shirt.Id));
        Assert.Equal(["PRODUCT_UPDATED"], await AuditAsync());
    }

    [Fact]
    public async Task UpdateProduct_ToAnotherService_TakesTheModifiersOfTheNewService()
    {
        await using (var db = _database.CreateDbContext())
        {
            db.ProductModifiers.Add(new ProductModifier { ProductId = _shirt.Id, ModifierId = _medium.Id });
            await db.SaveChangesAsync();
        }

        await _catalog.UpdateProductAsync(_marketing.Id, _shirt.Id, Form("CAMISA", line: _ironing, price: 89));

        // Mediano is shared, so it stays; Rígido is Planchado's.
        Assert.Equal(["Mediano", "Rígido"], await OfferedAsync(_shirt.Id));
    }

    // ---------- Productos: their modifiers (ADR 0018) ----------

    [Fact]
    public async Task ModifierChoices_AreTheOptionsOfTheService_ByStep_WithTheDefaultsForTheGroup()
    {
        var clothes = await _catalog.GetModifierChoicesAsync(_dryCleaning.Id, _clothes.Id);
        var bedding = await _catalog.GetModifierChoicesAsync(_dryCleaning.Id, _bedding.Id);
        var ironing = await _catalog.GetModifierChoicesAsync(_ironing.Id, _clothes.Id);

        Assert.Equal([("Tamaño", "Mediano", true), ("Tamaño", "Queen / King", false)],
            clothes.SelectMany(g => g.Options.Select(o => (g.Name, o.Name, o.Default))));
        Assert.True(bedding.Single().Options.All(o => o.Default));
        Assert.Equal(["Tamaño", "Almidón"], ironing.Select(g => g.Name));
    }

    [Fact]
    public async Task CreateProduct_WithChosenModifiers_OffersExactlyThose()
    {
        var result = await _catalog.CreateProductAsync(_admin.Id, Form("MANTEL", modifiers: [_kingSize]));

        Assert.Equal(["Queen / King"], await OfferedAsync(result.Id!.Value));
        Assert.Equal([_kingSize.Id], await _catalog.GetOfferedModifierIdsAsync(result.Id.Value));
    }

    [Fact]
    public async Task CreateProduct_WithAModifierOfAnotherService_IsRefused()
    {
        var result = await _catalog.CreateProductAsync(_admin.Id, Form("MANTEL", modifiers: [_heavyStarch]));

        Assert.Equal(CatalogError.ModifierNotAvailable, result.Error);
        Assert.Empty(await AuditAsync());
    }

    [Fact]
    public async Task UpdateProduct_WithChosenModifiers_OffersExactlyThose_AndCanTakeThemBack()
    {
        await _catalog.UpdateProductAsync(_marketing.Id, _quilt.Id, Form("EDREDON", category: _bedding, price: 235, modifiers: [_medium, _kingSize]));
        Assert.Equal(["Mediano", "Queen / King"], await OfferedAsync(_quilt.Id));

        await _catalog.UpdateProductAsync(_marketing.Id, _quilt.Id, Form("EDREDON", category: _bedding, price: 235, modifiers: [_kingSize]));
        Assert.Equal(["Queen / King"], await OfferedAsync(_quilt.Id));

        await _catalog.UpdateProductAsync(_marketing.Id, _quilt.Id, Form("EDREDON", category: _bedding, price: 235, modifiers: [_medium, _kingSize]));
        Assert.Equal(["Mediano", "Queen / King"], await OfferedAsync(_quilt.Id));
        var sold = (await _prices.GetBranchCatalogAsync(_branch.Id)).Single(e => e.Product.Id == _quilt.Id);
        Assert.Equal(2, sold.Product.Modifiers.Count);
    }

    [Fact]
    public async Task UpdateProduct_WithNoModifiers_OffersNone()
    {
        await _catalog.UpdateProductAsync(_marketing.Id, _shirt.Id, Form("CAMISA", price: 89) with { ModifierIds = [] });

        Assert.Empty(await OfferedAsync(_shirt.Id));
    }

    [Fact]
    public async Task UpdateProduct_ToTheNameOfAnotherProductInTheService_IsRefused()
    {
        Assert.Equal(CatalogError.DuplicateName, (await _catalog.UpdateProductAsync(_marketing.Id, _shirt.Id, Form("EDREDON"))).Error);
    }

    [Fact]
    public async Task DeactivateProduct_TakesItOutOfTheListAndOfWhatBranchesSell()
    {
        Assert.True((await _catalog.DeactivateProductAsync(_marketing.Id, _shirt.Id)).Succeeded);

        Assert.Equal(["EDREDON"], (await _catalog.GetProductsAsync(new ProductFilter())).Rows.Select(r => r.Name));
        Assert.DoesNotContain(await _prices.GetBranchCatalogAsync(_branch.Id), e => e.Product.Id == _shirt.Id);
        Assert.Equal(["PRODUCT_DEACTIVATED"], await AuditAsync());
    }

    [Fact]
    public async Task UnknownProduct_IsNotFound()
    {
        Assert.Equal(CatalogError.NotFound, (await _catalog.UpdateProductAsync(_marketing.Id, _oldCoat.Id, Form("ABRIGO"))).Error);
        Assert.Equal(CatalogError.NotFound, (await _catalog.DeactivateProductAsync(_marketing.Id, Guid.NewGuid())).Error);
    }
}

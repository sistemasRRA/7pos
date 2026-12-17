using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using SevenPos.Core.Catalog;
using SevenPos.Core.Organization;
using SevenPos.Core.Settings;

namespace SevenPos.Core.Tests;

/// <summary>One test per rule in docs/features/config-caja.md.</summary>
public class TicketSettingsServiceTests : IDisposable
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

    private readonly TestDatabase _database = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 17, 18, 0, 0, TimeSpan.Zero));
    private readonly TicketSettingsService _settings;
    private readonly Branch _centro = new() { Name = "Centro", Code = "CEN", Address = "Av. Juárez 10", Phone = "8112345678" };
    private readonly Branch _leones = new() { Name = "Leones", Code = "LEO" };
    private readonly ServiceLine _tintoreria = new() { Name = "Tintorería", SortOrder = 1 };
    private readonly ServiceLine _lavanderia = new() { Name = "Lavandería", SortOrder = 2 };
    private readonly ServiceLine _retired = new() { Name = "Retirado", SortOrder = 3, IsActive = false };
    private readonly User _admin, _manager, _cashier, _marketing, _formerAdmin;

    public TicketSettingsServiceTests()
    {
        _settings = new TicketSettingsService(_database, _clock);
        _admin = NewUser("Ana", UserRole.Admin);
        _manager = NewUser("Mario", UserRole.Manager);
        _cashier = NewUser("Carla", UserRole.Cashier);
        _marketing = NewUser("Mónica", UserRole.Marketing);
        _formerAdmin = NewUser("Fede", UserRole.Admin);
        _formerAdmin.IsActive = false;

        using var db = _database.CreateDbContext();
        db.Branches.AddRange(_centro, _leones);
        db.ServiceLines.AddRange(_lavanderia, _tintoreria, _retired);
        db.Users.AddRange(_admin, _manager, _cashier, _marketing, _formerAdmin);
        db.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    private User NewUser(string name, UserRole role) => new() { Name = name, PinHash = "x", Role = role, BranchId = _centro.Id };

    private async Task<CashRegisterSettings> GetAsync(Branch? branch = null) =>
        (await _settings.GetAsync(_admin.Id, (branch ?? _centro).Id))!;

    private static BusinessDetails Business(string name = "7Clean Centro", string? rfc = "SEC861203AB1", string? address = "Av. Juárez 10",
        string? phone = "81 1234 5678", string? footer = "Gracias por su preferencia") => new(name, rfc, address, phone, footer);

    private async Task<ContractView> CreateContractAsync(string title, Branch? branch = null, params ServiceLine[] services)
    {
        var result = await _settings.CreateContractAsync(_admin.Id, (branch ?? _centro).Id,
            new(title, $"{title.ToUpperInvariant()}\n\nEl cliente acepta las condiciones.", services.Select(s => s.Id).ToList()));
        Assert.Null(result.Error);
        return result.Contract!;
    }

    private async Task<List<AuditLog>> AuditAsync(string action)
    {
        await using var db = _database.CreateDbContext();
        return await db.AuditLogs.Where(a => a.Action == action).ToListAsync();
    }

    // ---------- Rule 1: only an active Admin, for any branch ----------

    [Fact]
    public async Task Get_ByAnyoneButAnActiveAdmin_ReturnsNothing()
    {
        foreach (var user in new[] { _manager, _cashier, _marketing, _formerAdmin })
            Assert.Null(await _settings.GetAsync(user.Id, _centro.Id));
    }

    [Fact]
    public async Task Get_AnUnknownBranch_ReturnsNothing() =>
        Assert.Null(await _settings.GetAsync(_admin.Id, Guid.NewGuid()));

    [Fact]
    public async Task EveryChange_ByAnyoneButAnActiveAdmin_IsRefused()
    {
        var contract = await CreateContractAsync("Contrato de Tintorería", null, _tintoreria);
        foreach (var user in new[] { _manager, _cashier, _marketing, _formerAdmin })
        {
            Assert.Equal(TicketSettingsError.NotAllowed, await _settings.SaveBusinessAsync(user.Id, _centro.Id, Business()));
            Assert.Equal(TicketSettingsError.NotAllowed, await _settings.SetLogoAsync(user.Id, _centro.Id, Png));
            Assert.Equal(TicketSettingsError.NotAllowed, await _settings.RemoveLogoAsync(user.Id, _centro.Id));
            Assert.Equal(TicketSettingsError.NotAllowed, await _settings.SavePrintersAsync(user.Id, _centro.Id,
                new(TicketPrinterProfile.EpsonTmT20, "Epson", LabelPrinterProfile.XprinterXpT453B, "Xprinter")));
            Assert.Equal(TicketSettingsError.NotAllowed, await _settings.SetPrintGarmentLabelsAsync(user.Id, _centro.Id, true));
            Assert.Equal(TicketSettingsError.NotAllowed, (await _settings.CreateContractAsync(user.Id, _centro.Id, new("Otro", "Texto", []))).Error);
            Assert.Equal(TicketSettingsError.NotAllowed, await _settings.UpdateContractAsync(user.Id, contract.Id, new("Otro", "Texto", [])));
            Assert.Equal(TicketSettingsError.NotAllowed, await _settings.DeleteContractAsync(user.Id, contract.Id));
        }
        Assert.Equal("7Clean", (await GetAsync()).Business.Name);
        Assert.Single((await GetAsync()).Contracts);
    }

    [Fact]
    public async Task Changes_ToAnUnknownBranch_AreRefused()
    {
        Assert.Equal(TicketSettingsError.BranchNotFound, await _settings.SaveBusinessAsync(_admin.Id, Guid.NewGuid(), Business()));
        Assert.Equal(TicketSettingsError.BranchNotFound, await _settings.SetPrintGarmentLabelsAsync(_admin.Id, Guid.NewGuid(), true));
        Assert.Equal(TicketSettingsError.BranchNotFound, (await _settings.CreateContractAsync(_admin.Id, Guid.NewGuid(), new("Otro", "Texto", []))).Error);
    }

    // ---------- Rule 2: a branch never configured starts with the defaults ----------

    [Fact]
    public async Task Get_ABranchNeverConfigured_HasTheDefaults_AndTheBranchContact()
    {
        var settings = await GetAsync();

        Assert.Equal("Centro", settings.BranchName);
        Assert.Equal(new BusinessDetails("7Clean", null, "Av. Juárez 10", "8112345678", "Gracias por su preferencia"), settings.Business);
        Assert.Null(settings.Logo);
        Assert.Equal(new PrinterSettings(TicketPrinterProfile.EpsonTmT20, null, LabelPrinterProfile.XprinterXpT453B, null), settings.Printers);
        Assert.False(settings.PrintGarmentLabels);
        Assert.Empty(settings.Contracts);
    }

    [Fact]
    public async Task Get_OffersTheActiveServices_InServiceOrder()
    {
        var settings = await GetAsync();
        Assert.Equal(["Tintorería", "Lavandería"], settings.Services.Select(s => s.Name));
    }

    // ---------- Rule 3: Datos del Negocio, per branch ----------

    [Fact]
    public async Task SaveBusiness_StoresTheDetails_ForThatBranchOnly()
    {
        Assert.Null(await _settings.SaveBusinessAsync(_admin.Id, _centro.Id, Business()));

        Assert.Equal(Business() with { Phone = "8112345678" }, (await GetAsync()).Business);
        Assert.Equal("7Clean", (await GetAsync(_leones)).Business.Name);
        Assert.Null((await GetAsync(_leones)).Business.Rfc);
    }

    [Fact]
    public async Task SaveBusiness_ChangesTheBranchAddressAndPhone()
    {
        Assert.Null(await _settings.SaveBusinessAsync(_admin.Id, _leones.Id, Business(address: "Av. Leones 500", phone: "81 8765 4321")));

        await using var db = _database.CreateDbContext();
        var leones = await db.Branches.SingleAsync(b => b.Id == _leones.Id);
        Assert.Equal("Av. Leones 500", leones.Address);
        Assert.Equal("8187654321", leones.Phone);
    }

    [Fact]
    public async Task SaveBusiness_TrimsEverything_TheRfcGoesUpperCaseWithoutSpaces_AndEmptyIsNull()
    {
        Assert.Null(await _settings.SaveBusinessAsync(_admin.Id, _centro.Id, new("  7Clean  ", " sec-861203 ab1 ", "  ", "", "   ")));

        Assert.Equal(new BusinessDetails("7Clean", "SEC861203AB1", null, null, null), (await GetAsync()).Business);
    }

    [Theory]
    [InlineData("7", null, null, null, null, TicketSettingsError.InvalidBusinessName)]
    [InlineData("7Clean", "XXXABC00123", null, null, null, TicketSettingsError.InvalidRfc)]
    [InlineData("7Clean", null, null, "123", null, TicketSettingsError.InvalidPhone)]
    public async Task SaveBusiness_WithABrokenRule_IsRefused_AndNothingChanges(string name, string? rfc, string? address, string? phone, string? footer, TicketSettingsError error)
    {
        Assert.Equal(error, await _settings.SaveBusinessAsync(_admin.Id, _centro.Id, new(name, rfc, address, phone, footer)));

        var settings = await GetAsync();
        Assert.Equal("7Clean", settings.Business.Name);
        Assert.Equal("8112345678", settings.Business.Phone);
    }

    [Fact]
    public async Task SaveBusiness_WithTextTooLong_IsRefused()
    {
        Assert.Equal(TicketSettingsError.InvalidBusinessName, await _settings.SaveBusinessAsync(_admin.Id, _centro.Id,
            Business(name: new string('a', TicketSettingsService.MaxBusinessNameLength + 1))));
        Assert.Equal(TicketSettingsError.InvalidAddress, await _settings.SaveBusinessAsync(_admin.Id, _centro.Id,
            Business(address: new string('a', BranchService.MaxAddressLength + 1))));
        Assert.Equal(TicketSettingsError.InvalidFooter, await _settings.SaveBusinessAsync(_admin.Id, _centro.Id,
            Business(footer: new string('a', TicketSettingsService.MaxFooterLength + 1))));
    }

    [Fact]
    public async Task SaveBusiness_IsAudited_OnlyWhenSomethingChanges()
    {
        await _settings.SaveBusinessAsync(_admin.Id, _centro.Id, Business());
        await _settings.SaveBusinessAsync(_admin.Id, _centro.Id, Business());

        var audit = Assert.Single(await AuditAsync("TICKET_BUSINESS_UPDATED"));
        Assert.Equal(_centro.Id, audit.BranchId);
        Assert.Equal(_admin.Id, audit.UserId);
        Assert.Contains("SEC861203AB1", audit.NewValue);
    }

    // ---------- Rule 4: the logo is a PNG or JPEG of at most 256 KB ----------

    [Fact]
    public async Task SetLogo_APngOrAJpeg_IsStoredWithItsType()
    {
        Assert.Null(await _settings.SetLogoAsync(_admin.Id, _centro.Id, Png));
        Assert.Equal(Png, (await GetAsync()).Logo);
        Assert.Equal("image/png", (await GetAsync()).LogoContentType);

        Assert.Null(await _settings.SetLogoAsync(_admin.Id, _centro.Id, Jpeg));
        Assert.Equal("image/jpeg", (await GetAsync()).LogoContentType);
        Assert.Null((await GetAsync(_leones)).Logo);
    }

    [Fact]
    public async Task SetLogo_AnythingElse_IsRefused()
    {
        var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\"/>"u8.ToArray();
        Assert.Equal(TicketSettingsError.InvalidLogo, await _settings.SetLogoAsync(_admin.Id, _centro.Id, svg));
        Assert.Equal(TicketSettingsError.InvalidLogo, await _settings.SetLogoAsync(_admin.Id, _centro.Id, []));
        Assert.Null((await GetAsync()).Logo);
    }

    [Fact]
    public async Task SetLogo_LargerThanTheLimit_IsRefused()
    {
        var big = new byte[TicketSettingsService.MaxLogoBytes + 1];
        Png.CopyTo(big, 0);
        Assert.Equal(TicketSettingsError.LogoTooLarge, await _settings.SetLogoAsync(_admin.Id, _centro.Id, big));

        var limit = new byte[TicketSettingsService.MaxLogoBytes];
        Png.CopyTo(limit, 0);
        Assert.Null(await _settings.SetLogoAsync(_admin.Id, _centro.Id, limit));
    }

    [Fact]
    public async Task RemoveLogo_ClearsIt_AndBothAreAudited()
    {
        await _settings.SetLogoAsync(_admin.Id, _centro.Id, Png);
        Assert.Null(await _settings.RemoveLogoAsync(_admin.Id, _centro.Id));

        var settings = await GetAsync();
        Assert.Null(settings.Logo);
        Assert.Null(settings.LogoContentType);
        Assert.Single(await AuditAsync("TICKET_LOGO_CHANGED"));
        Assert.Single(await AuditAsync("TICKET_LOGO_REMOVED"));
    }

    // ---------- Rule 5: printers, saved for part 2 ----------

    [Fact]
    public async Task SavePrinters_StoresTheProfilesAndTrimmedNames_EmptyIsNull()
    {
        Assert.Null(await _settings.SavePrintersAsync(_admin.Id, _centro.Id,
            new(TicketPrinterProfile.EpsonTmT20, "  Epson TM-T20III Receipt ", LabelPrinterProfile.XprinterXpT453B, " ")));

        Assert.Equal(new PrinterSettings(TicketPrinterProfile.EpsonTmT20, "Epson TM-T20III Receipt", LabelPrinterProfile.XprinterXpT453B, null),
            (await GetAsync()).Printers);
        Assert.Single(await AuditAsync("TICKET_PRINTERS_UPDATED"));
    }

    [Fact]
    public async Task SavePrinters_WithANameTooLong_IsRefused()
    {
        var tooLong = new string('a', TicketSettingsService.MaxPrinterNameLength + 1);
        Assert.Equal(TicketSettingsError.InvalidPrinterName, await _settings.SavePrintersAsync(_admin.Id, _centro.Id,
            new(TicketPrinterProfile.EpsonTmT20, null, LabelPrinterProfile.XprinterXpT453B, tooLong)));
    }

    // ---------- Rule 6: Imprimir marcadores por prenda ----------

    [Fact]
    public async Task SetPrintGarmentLabels_TurnsItOnAndOff_PerBranch()
    {
        Assert.Null(await _settings.SetPrintGarmentLabelsAsync(_admin.Id, _centro.Id, true));
        Assert.True((await GetAsync()).PrintGarmentLabels);
        Assert.False((await GetAsync(_leones)).PrintGarmentLabels);

        Assert.Null(await _settings.SetPrintGarmentLabelsAsync(_admin.Id, _centro.Id, false));
        Assert.False((await GetAsync()).PrintGarmentLabels);
        Assert.Equal(2, (await AuditAsync("TICKET_LABELS_UPDATED")).Count);
    }

    // ---------- Rule 7: contracts, per branch, each service in at most one ----------

    [Fact]
    public async Task CreateContract_StoresTheTitleTextAndServices_ForThatBranch()
    {
        var created = await CreateContractAsync("  Contrato de Tintorería ", null, _tintoreria);

        var contract = Assert.Single((await GetAsync()).Contracts);
        Assert.Equal(created.Id, contract.Id);
        Assert.Equal("Contrato de Tintorería", contract.Title);
        Assert.StartsWith("CONTRATO DE TINTORERÍA \n\nEl cliente", contract.Body);
        Assert.Equal([_tintoreria.Id], contract.ServiceLineIds);
        Assert.Empty((await GetAsync(_leones)).Contracts);
        Assert.Single(await AuditAsync("CONTRACT_CREATED"));
    }

    [Fact]
    public async Task Contracts_AreListedByTitle()
    {
        await CreateContractAsync("Contrato de Tintorería");
        await CreateContractAsync("Contrato de Lavandería");

        Assert.Equal(["Contrato de Lavandería", "Contrato de Tintorería"], (await GetAsync()).Contracts.Select(c => c.Title));
    }

    [Fact]
    public async Task CreateContract_WithoutServices_IsAllowed()
    {
        var contract = await CreateContractAsync("Contrato general");
        Assert.Empty(contract.ServiceLineIds);
    }

    [Theory]
    [InlineData("ab", "Texto", TicketSettingsError.InvalidContractTitle)]
    [InlineData("Contrato", "   ", TicketSettingsError.InvalidContractBody)]
    public async Task CreateContract_WithAnInvalidTitleOrText_IsRefused(string title, string body, TicketSettingsError error)
    {
        Assert.Equal(error, (await _settings.CreateContractAsync(_admin.Id, _centro.Id, new(title, body, []))).Error);
        Assert.Empty((await GetAsync()).Contracts);
    }

    [Fact]
    public async Task CreateContract_WithTextTooLong_IsRefused()
    {
        Assert.Equal(TicketSettingsError.InvalidContractTitle, (await _settings.CreateContractAsync(_admin.Id, _centro.Id,
            new(new string('a', TicketSettingsService.MaxContractTitleLength + 1), "Texto", []))).Error);
        Assert.Equal(TicketSettingsError.InvalidContractBody, (await _settings.CreateContractAsync(_admin.Id, _centro.Id,
            new("Contrato", new string('a', TicketSettingsService.MaxContractBodyLength + 1), []))).Error);
    }

    [Fact]
    public async Task CreateContract_WithATitleTakenInTheBranch_IsRefused_ButAnotherBranchMayUseIt()
    {
        await CreateContractAsync("Contrato de Tintorería");

        Assert.Equal(TicketSettingsError.DuplicateContractTitle,
            (await _settings.CreateContractAsync(_admin.Id, _centro.Id, new("CONTRATO DE TINTORERÍA", "Texto", []))).Error);
        await CreateContractAsync("Contrato de Tintorería", _leones);
    }

    [Fact]
    public async Task CreateContract_WithAServiceInAnotherContractOfTheBranch_IsRefused_ButAnotherBranchMayUseIt()
    {
        await CreateContractAsync("Contrato de Tintorería", null, _tintoreria);

        Assert.Equal(TicketSettingsError.ServiceInOtherContract, (await _settings.CreateContractAsync(_admin.Id, _centro.Id,
            new("Contrato de pieles", "Texto", [_lavanderia.Id, _tintoreria.Id]))).Error);
        Assert.Single((await GetAsync()).Contracts);
        await CreateContractAsync("Contrato de Tintorería", _leones, _tintoreria);
    }

    [Fact]
    public async Task CreateContract_WithAnUnknownOrInactiveService_IsRefused()
    {
        Assert.Equal(TicketSettingsError.ServiceNotFound, (await _settings.CreateContractAsync(_admin.Id, _centro.Id,
            new("Contrato", "Texto", [_retired.Id]))).Error);
        Assert.Equal(TicketSettingsError.ServiceNotFound, (await _settings.CreateContractAsync(_admin.Id, _centro.Id,
            new("Contrato", "Texto", [Guid.NewGuid()]))).Error);
    }

    [Fact]
    public async Task UpdateContract_ChangesTheTitleTextAndServices()
    {
        var contract = await CreateContractAsync("Contrato de Tintorería", null, _tintoreria);

        Assert.Null(await _settings.UpdateContractAsync(_admin.Id, contract.Id,
            new("Contrato de prestación de servicios", "Nuevo texto", [_lavanderia.Id, _tintoreria.Id, _lavanderia.Id])));

        var saved = Assert.Single((await GetAsync()).Contracts);
        Assert.Equal("Contrato de prestación de servicios", saved.Title);
        Assert.Equal("Nuevo texto", saved.Body);
        Assert.Equal([_tintoreria.Id, _lavanderia.Id], saved.ServiceLineIds);
        Assert.Single(await AuditAsync("CONTRACT_UPDATED"));
    }

    [Fact]
    public async Task UpdateContract_RemovingAService_FreesItForAnotherContract()
    {
        var tintoreria = await CreateContractAsync("Contrato de Tintorería", null, _tintoreria, _lavanderia);
        Assert.Null(await _settings.UpdateContractAsync(_admin.Id, tintoreria.Id, new(tintoreria.Title, tintoreria.Body, [_tintoreria.Id])));

        var lavanderia = await CreateContractAsync("Contrato de Lavandería", null, _lavanderia);
        Assert.Equal([_lavanderia.Id], lavanderia.ServiceLineIds);
    }

    [Fact]
    public async Task UpdateContract_WithAServiceOrTitleOfAnotherContract_IsRefused()
    {
        await CreateContractAsync("Contrato de Tintorería", null, _tintoreria);
        var lavanderia = await CreateContractAsync("Contrato de Lavandería", null, _lavanderia);

        Assert.Equal(TicketSettingsError.ServiceInOtherContract, await _settings.UpdateContractAsync(_admin.Id, lavanderia.Id,
            new(lavanderia.Title, lavanderia.Body, [_lavanderia.Id, _tintoreria.Id])));
        Assert.Equal(TicketSettingsError.DuplicateContractTitle, await _settings.UpdateContractAsync(_admin.Id, lavanderia.Id,
            new("Contrato de Tintorería", lavanderia.Body, [_lavanderia.Id])));
    }

    [Fact]
    public async Task UpdateOrDelete_AnUnknownContract_IsRefused()
    {
        Assert.Equal(TicketSettingsError.ContractNotFound, await _settings.UpdateContractAsync(_admin.Id, Guid.NewGuid(), new("Contrato", "Texto", [])));
        Assert.Equal(TicketSettingsError.ContractNotFound, await _settings.DeleteContractAsync(_admin.Id, Guid.NewGuid()));
    }

    [Fact]
    public async Task DeleteContract_HidesIt_AndFreesItsTitleAndServices()
    {
        var contract = await CreateContractAsync("Contrato de Tintorería", null, _tintoreria);

        Assert.Null(await _settings.DeleteContractAsync(_admin.Id, contract.Id));

        Assert.Empty((await GetAsync()).Contracts);
        Assert.Equal(TicketSettingsError.ContractNotFound, await _settings.UpdateContractAsync(_admin.Id, contract.Id, new("Contrato", "Texto", [])));
        await CreateContractAsync("Contrato de Tintorería", null, _tintoreria);
        Assert.Single(await AuditAsync("CONTRACT_DELETED"));
    }
}

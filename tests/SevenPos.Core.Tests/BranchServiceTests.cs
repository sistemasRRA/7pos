using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using SevenPos.Core.Cash;
using SevenPos.Core.Catalog;
using SevenPos.Core.Organization;

namespace SevenPos.Core.Tests;

/// <summary>One test per branch rule in docs/features/user-admin.md.</summary>
public class BranchServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 27, 18, 0, 0, TimeSpan.Zero));
    private readonly BranchService _branches;

    private readonly PriceList _listA = new() { Name = "Lista A" };
    private readonly ServiceLine _dryCleaning = new() { Name = "Tintorería", SortOrder = 1 };
    private readonly ServiceLine _ironing = new() { Name = "Planchado", SortOrder = 2 };
    private readonly Branch _centro;
    private readonly User _admin, _manager, _cashier, _marketing, _formerAdmin;

    public BranchServiceTests()
    {
        _branches = new BranchService(_database, _clock);
        _centro = new Branch { Name = "Centro", Code = "CEN", Services = TestBranches.Selling(_listA, _dryCleaning, _ironing) };
        _admin = NewUser("Ana", UserRole.Admin);
        _manager = NewUser("Mario", UserRole.Manager);
        _cashier = NewUser("Carla", UserRole.Cashier);
        _marketing = NewUser("Mónica", UserRole.Marketing);
        _formerAdmin = NewUser("Fede", UserRole.Admin);
        _formerAdmin.IsActive = false;

        using var db = _database.CreateDbContext();
        db.PriceLists.Add(_listA);
        db.ServiceLines.AddRange(_dryCleaning, _ironing);
        db.Branches.Add(_centro);
        db.Users.AddRange(_admin, _manager, _cashier, _marketing, _formerAdmin);
        db.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    private User NewUser(string name, UserRole role) => new() { Name = name, PinHash = "x", Role = role, BranchId = _centro.Id };

    private async Task<Branch> CreateAsync(string name = "Norte", string code = "NTE")
    {
        var result = await _branches.CreateAsync(_admin.Id, code, new(name));
        Assert.Null(result.Error);
        return result.Branch!;
    }

    private async Task<Branch> ReloadAsync(Guid id)
    {
        await using var db = _database.CreateDbContext();
        return await db.Branches.SingleAsync(b => b.Id == id);
    }

    private async Task<List<AuditLog>> AuditAsync(string action)
    {
        await using var db = _database.CreateDbContext();
        return await db.AuditLogs.Where(a => a.Action == action).ToListAsync();
    }

    // ---------- Listing ----------

    [Fact]
    public async Task GetAll_ShowsEveryBranch_WithItsServicesListsAndActiveUsers()
    {
        await CreateAsync("Norte", "NTE");

        var all = await _branches.GetAllAsync();

        Assert.Equal(["Centro", "Norte"], all.Select(b => b.Branch.Name));
        Assert.Equal(["Tintorería → Lista A", "Planchado → Lista A"], all[0].Services.Select(s => $"{s.Service} → {s.PriceList}"));
        Assert.Equal(4, all[0].ActiveUsers); // the inactive admin does not count
        Assert.Empty(all[1].Services);
        Assert.Equal(0, all[1].ActiveUsers);
    }

    // ---------- Creating ----------

    [Fact]
    public async Task Create_AddsAnActiveBranch_WithoutServices()
    {
        var branch = await CreateAsync("  Sucursal Norte  ", " nte-1 ");

        await using var db = _database.CreateDbContext();
        var saved = await db.Branches.Include(b => b.Services).SingleAsync(b => b.Id == branch.Id);
        Assert.Equal("Sucursal Norte", saved.Name);
        Assert.Equal("NTE-1", saved.Code);
        Assert.True(saved.IsActive);
        Assert.Empty(saved.Services); // it sells nothing until it gets services and lists (ADR 0020)
        Assert.Single(await AuditAsync("BRANCH_CREATED"));
    }

    [Fact]
    public async Task Create_SavesAddressPhoneAndEmails()
    {
        var result = await _branches.CreateAsync(_admin.Id, "LEO",
            new("Leones", "gerente@7clean.mx; dueno@7clean.mx", "  Calz. de los Leones 165, CDMX ", " 55 5664 5074 ", " Leones@7clean.mx "));

        Assert.Null(result.Error);
        var saved = await ReloadAsync(result.Branch!.Id);
        Assert.Equal(("Calz. de los Leones 165, CDMX", "5556645074", "leones@7clean.mx", "gerente@7clean.mx,dueno@7clean.mx"),
            (saved.Address, saved.Phone, saved.Email, saved.AlertEmails));
    }

    [Theory]
    [InlineData("manager")]
    [InlineData("cashier")]
    [InlineData("marketing")]
    [InlineData("former")]
    public async Task Create_BySomeoneOtherThanAnActiveAdmin_IsRefused(string who)
    {
        var user = who switch { "manager" => _manager, "cashier" => _cashier, "marketing" => _marketing, _ => _formerAdmin };

        Assert.Equal(BranchError.NotAllowed, (await _branches.CreateAsync(user.Id, "NTE", new("Norte"))).Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("A")]
    public async Task Create_WithoutAProperName_IsRefused(string name)
    {
        Assert.Equal(BranchError.InvalidName, (await _branches.CreateAsync(_admin.Id, "NTE", new(name))).Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("N")]
    [InlineData("NORTE12345X")] // 11 characters: labels must stay short
    [InlineData("NT E")]
    [InlineData("NTÉ")]
    [InlineData("NT/1")]
    public async Task Create_WithAnInvalidCode_IsRefused(string code)
    {
        Assert.Equal(BranchError.InvalidCode, (await _branches.CreateAsync(_admin.Id, code, new("Norte"))).Error);
    }

    [Fact]
    public async Task Create_WithACodeOrNameAlreadyUsed_IsRefused()
    {
        Assert.Equal(BranchError.DuplicateCode, (await _branches.CreateAsync(_admin.Id, "cen", new("Otra"))).Error);
        Assert.Equal(BranchError.DuplicateName, (await _branches.CreateAsync(_admin.Id, "CEN2", new("centro"))).Error);
    }

    // ---------- Editing ----------

    [Fact]
    public async Task Update_ChangesTheNameAndAlertEmails_ButNeverTheCode()
    {
        var error = await _branches.UpdateAsync(_admin.Id, _centro.Id, new("Centro Histórico", " gerente@7clean.mx ,  dueno@7clean.mx "));

        Assert.Null(error);
        var saved = await ReloadAsync(_centro.Id);
        Assert.Equal("Centro Histórico", saved.Name);
        Assert.Equal("gerente@7clean.mx,dueno@7clean.mx", saved.AlertEmails);
        Assert.Equal("CEN", saved.Code);
        Assert.Single(await AuditAsync("BRANCH_UPDATED"));
    }

    [Fact]
    public async Task Update_WithEmptyAlertEmails_ClearsThem()
    {
        await _branches.UpdateAsync(_admin.Id, _centro.Id, new("Centro", "a@7clean.mx"));

        Assert.Null(await _branches.UpdateAsync(_admin.Id, _centro.Id, new("Centro", "  ")));
        Assert.Null((await ReloadAsync(_centro.Id)).AlertEmails);
    }

    [Theory]
    [InlineData("no-es-correo")]
    [InlineData("a@b.mx,b@b.mx,c@b.mx,d@b.mx,e@b.mx,f@b.mx")] // more than 5
    public async Task Update_WithInvalidAlertEmails_IsRefused(string emails)
    {
        Assert.Equal(BranchError.InvalidAlertEmails, await _branches.UpdateAsync(_admin.Id, _centro.Id, new("Centro", emails)));
    }

    [Fact]
    public async Task Update_ChangesAddressPhoneAndEmail_AndEmptyClearsThem()
    {
        Assert.Null(await _branches.UpdateAsync(_admin.Id, _centro.Id, new("Centro", null, "Madero 1", "+52 (55) 1234-5678", "centro@7clean.mx")));
        var saved = await ReloadAsync(_centro.Id);
        Assert.Equal(("Madero 1", "5512345678", "centro@7clean.mx"), (saved.Address, saved.Phone, saved.Email));

        Assert.Null(await _branches.UpdateAsync(_admin.Id, _centro.Id, new("Centro", null, " ", "", null)));
        saved = await ReloadAsync(_centro.Id);
        Assert.Equal(((string?)null, (string?)null, (string?)null), (saved.Address, saved.Phone, saved.Email));
    }

    [Theory]
    [InlineData("12345", null, BranchError.InvalidPhone)]               // fewer than 10 digits
    [InlineData("55 5664 5074 ext 3", null, BranchError.InvalidPhone)]  // letters
    [InlineData("55 5664 50741", null, BranchError.InvalidPhone)]       // 11 digits: the phone is exactly 10
    [InlineData("+1 555 123 4567", null, BranchError.InvalidPhone)]     // not Mexican
    [InlineData(null, "no-es-correo", BranchError.InvalidEmail)]
    public async Task Update_WithAnInvalidPhoneOrEmail_IsRefused(string? phone, string? email, BranchError expected)
    {
        Assert.Equal(expected, await _branches.UpdateAsync(_admin.Id, _centro.Id, new("Centro", null, null, phone, email)));
    }

    [Fact]
    public async Task Update_WithAnAddressLongerThan200_IsRefused()
    {
        Assert.Equal(BranchError.InvalidAddress, await _branches.UpdateAsync(_admin.Id, _centro.Id, new("Centro", null, new string('a', 201))));
    }

    [Fact]
    public async Task Update_ToTheNameOfAnotherBranch_IsRefused()
    {
        await CreateAsync("Norte", "NTE");

        Assert.Equal(BranchError.DuplicateName, await _branches.UpdateAsync(_admin.Id, _centro.Id, new("NORTE", null)));
    }

    [Fact]
    public async Task Update_ByACashier_IsRefused()
    {
        Assert.Equal(BranchError.NotAllowed, await _branches.UpdateAsync(_cashier.Id, _centro.Id, new("Centro", null)));
    }

    // ---------- Deactivating ----------

    [Fact]
    public async Task Deactivate_ABranchWithoutUsersOrOpenShift_Works()
    {
        var norte = await CreateAsync("Norte", "NTE");

        Assert.Null(await _branches.SetActiveAsync(_admin.Id, norte.Id, false));
        Assert.False((await ReloadAsync(norte.Id)).IsActive);
        Assert.Single(await AuditAsync("BRANCH_DEACTIVATED"));

        Assert.Null(await _branches.SetActiveAsync(_admin.Id, norte.Id, true));
        Assert.True((await ReloadAsync(norte.Id)).IsActive);
        Assert.Single(await AuditAsync("BRANCH_REACTIVATED"));
    }

    [Fact]
    public async Task Deactivate_ABranchWithActiveUsers_IsRefused()
    {
        Assert.Equal(BranchError.HasActiveUsers, await _branches.SetActiveAsync(_admin.Id, _centro.Id, false));
    }

    [Fact]
    public async Task Deactivate_ABranchWithAnOpenShift_IsRefused()
    {
        var norte = await CreateAsync("Norte", "NTE");
        await using (var db = _database.CreateDbContext())
        {
            db.Shifts.Add(new Shift { BranchId = norte.Id, UserId = _admin.Id });
            await db.SaveChangesAsync();
        }

        Assert.Equal(BranchError.HasOpenShift, await _branches.SetActiveAsync(_admin.Id, norte.Id, false));
    }

    [Fact]
    public async Task AnUnknownBranch_IsReported()
    {
        Assert.Equal(BranchError.BranchNotFound, await _branches.UpdateAsync(_admin.Id, Guid.NewGuid(), new("X", null)));
        Assert.Equal(BranchError.BranchNotFound, await _branches.SetActiveAsync(_admin.Id, Guid.NewGuid(), false));
    }
}

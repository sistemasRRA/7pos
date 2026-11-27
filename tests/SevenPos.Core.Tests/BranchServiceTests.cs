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
    private readonly Branch _centro;
    private readonly User _admin, _manager, _cashier, _marketing, _formerAdmin;

    public BranchServiceTests()
    {
        _branches = new BranchService(_database, _clock);
        _centro = new Branch { Name = "Centro", Code = "CEN", PriceListId = _listA.Id };
        _admin = NewUser("Ana", UserRole.Admin);
        _manager = NewUser("Mario", UserRole.Manager);
        _cashier = NewUser("Carla", UserRole.Cashier);
        _marketing = NewUser("Mónica", UserRole.Marketing);
        _formerAdmin = NewUser("Fede", UserRole.Admin);
        _formerAdmin.IsActive = false;

        using var db = _database.CreateDbContext();
        db.PriceLists.Add(_listA);
        db.Branches.Add(_centro);
        db.Users.AddRange(_admin, _manager, _cashier, _marketing, _formerAdmin);
        db.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    private User NewUser(string name, UserRole role) => new() { Name = name, PinHash = "x", Role = role, BranchId = _centro.Id };

    private async Task<Branch> CreateAsync(string name = "Norte", string code = "NTE")
    {
        var result = await _branches.CreateAsync(_admin.Id, name, code);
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
    public async Task GetAll_ShowsEveryBranch_WithItsListAndActiveUsers()
    {
        await CreateAsync("Norte", "NTE");

        var all = await _branches.GetAllAsync();

        Assert.Equal(["Centro", "Norte"], all.Select(b => b.Branch.Name));
        Assert.Equal("Lista A", all[0].PriceListName);
        Assert.Equal(4, all[0].ActiveUsers); // the inactive admin does not count
        Assert.Null(all[1].PriceListName);
        Assert.Equal(0, all[1].ActiveUsers);
    }

    // ---------- Creating ----------

    [Fact]
    public async Task Create_AddsAnActiveBranch_WithoutAPriceList()
    {
        var branch = await CreateAsync("  Sucursal Norte  ", " nte-1 ");

        var saved = await ReloadAsync(branch.Id);
        Assert.Equal("Sucursal Norte", saved.Name);
        Assert.Equal("NTE-1", saved.Code);
        Assert.True(saved.IsActive);
        Assert.Null(saved.PriceListId); // only Marketing assigns lists (ADR 0011)
        Assert.Single(await AuditAsync("BRANCH_CREATED"));
    }

    [Theory]
    [InlineData("manager")]
    [InlineData("cashier")]
    [InlineData("marketing")]
    [InlineData("former")]
    public async Task Create_BySomeoneOtherThanAnActiveAdmin_IsRefused(string who)
    {
        var user = who switch { "manager" => _manager, "cashier" => _cashier, "marketing" => _marketing, _ => _formerAdmin };

        Assert.Equal(BranchError.NotAllowed, (await _branches.CreateAsync(user.Id, "Norte", "NTE")).Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("A")]
    public async Task Create_WithoutAProperName_IsRefused(string name)
    {
        Assert.Equal(BranchError.InvalidName, (await _branches.CreateAsync(_admin.Id, name, "NTE")).Error);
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
        Assert.Equal(BranchError.InvalidCode, (await _branches.CreateAsync(_admin.Id, "Norte", code)).Error);
    }

    [Fact]
    public async Task Create_WithACodeOrNameAlreadyUsed_IsRefused()
    {
        Assert.Equal(BranchError.DuplicateCode, (await _branches.CreateAsync(_admin.Id, "Otra", "cen")).Error);
        Assert.Equal(BranchError.DuplicateName, (await _branches.CreateAsync(_admin.Id, "centro", "CEN2")).Error);
    }

    // ---------- Editing ----------

    [Fact]
    public async Task Update_ChangesTheNameAndAlertEmails_ButNeverTheCode()
    {
        var error = await _branches.UpdateAsync(_admin.Id, _centro.Id, "Centro Histórico", " gerente@7clean.mx ,  dueno@7clean.mx ");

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
        await _branches.UpdateAsync(_admin.Id, _centro.Id, "Centro", "a@7clean.mx");

        Assert.Null(await _branches.UpdateAsync(_admin.Id, _centro.Id, "Centro", "  "));
        Assert.Null((await ReloadAsync(_centro.Id)).AlertEmails);
    }

    [Theory]
    [InlineData("no-es-correo")]
    [InlineData("a@b.mx,b@b.mx,c@b.mx,d@b.mx,e@b.mx,f@b.mx")] // more than 5
    public async Task Update_WithInvalidAlertEmails_IsRefused(string emails)
    {
        Assert.Equal(BranchError.InvalidAlertEmails, await _branches.UpdateAsync(_admin.Id, _centro.Id, "Centro", emails));
    }

    [Fact]
    public async Task Update_ToTheNameOfAnotherBranch_IsRefused()
    {
        await CreateAsync("Norte", "NTE");

        Assert.Equal(BranchError.DuplicateName, await _branches.UpdateAsync(_admin.Id, _centro.Id, "NORTE", null));
    }

    [Fact]
    public async Task Update_ByACashier_IsRefused()
    {
        Assert.Equal(BranchError.NotAllowed, await _branches.UpdateAsync(_cashier.Id, _centro.Id, "Centro", null));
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
        Assert.Equal(BranchError.BranchNotFound, await _branches.UpdateAsync(_admin.Id, Guid.NewGuid(), "X", null));
        Assert.Equal(BranchError.BranchNotFound, await _branches.SetActiveAsync(_admin.Id, Guid.NewGuid(), false));
    }
}

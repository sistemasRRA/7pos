using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using SevenPos.Core.Organization;

namespace SevenPos.Core.Tests;

/// <summary>One test per user rule in docs/features/user-admin.md.</summary>
public class UserServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 27, 18, 0, 0, TimeSpan.Zero));
    private readonly UserService _users;
    private readonly LoginService _login;

    private readonly Branch _centro = new() { Name = "Centro", Code = "CEN" };
    private readonly Branch _norte = new() { Name = "Norte", Code = "NTE" };
    private readonly Branch _closed = new() { Name = "Cerrada", Code = "CER", IsActive = false };
    private readonly User _admin, _manager, _cashier;

    public UserServiceTests()
    {
        _users = new UserService(_database, _clock);
        _login = new LoginService(_database, _clock);
        _admin = new User { Name = "Ana", PinHash = PinHasher.Hash("1111"), Role = UserRole.Admin, BranchId = _centro.Id };
        _manager = new User { Name = "Mario", PinHash = PinHasher.Hash("2222"), Role = UserRole.Manager, BranchId = _centro.Id };
        _cashier = new User { Name = "Carla", PinHash = PinHasher.Hash("3333"), Role = UserRole.Cashier, BranchId = _centro.Id };

        using var db = _database.CreateDbContext();
        db.Branches.AddRange(_centro, _norte, _closed);
        db.Users.AddRange(_admin, _manager, _cashier);
        db.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    private async Task<User> CreateAsync(string name = "Beto", UserRole role = UserRole.Cashier, Branch? branch = null, string pin = "4321")
    {
        var result = await _users.CreateAsync(_admin.Id, new UserInput(name, role, (branch ?? _centro).Id), pin);
        Assert.Null(result.Error);
        return result.User!;
    }

    private async Task<User> ReloadAsync(Guid id)
    {
        await using var db = _database.CreateDbContext();
        return await db.Users.SingleAsync(u => u.Id == id);
    }

    private async Task<List<AuditLog>> AuditAsync(string action)
    {
        await using var db = _database.CreateDbContext();
        return await db.AuditLogs.Where(a => a.Action == action).ToListAsync();
    }

    // ---------- Listing ----------

    [Fact]
    public async Task GetAll_ListsUsersByBranchThenName_IncludingInactive()
    {
        var beto = await CreateAsync("Beto", branch: _norte);
        await _users.SetActiveAsync(_admin.Id, beto.Id, false);

        var all = await _users.GetAllAsync();

        Assert.Equal(["Ana", "Carla", "Mario", "Beto"], all.Select(u => u.Name));
        Assert.Equal("Norte", all[3].Branch!.Name);
    }

    // ---------- Creating ----------

    [Fact]
    public async Task Create_StoresAHashedPin_AndTheUserCanLogIn()
    {
        var beto = await CreateAsync("  Beto  ", UserRole.Manager, _norte, "4321");

        var saved = await ReloadAsync(beto.Id);
        Assert.Equal("Beto", saved.Name);
        Assert.Equal(UserRole.Manager, saved.Role);
        Assert.Equal(_norte.Id, saved.BranchId);
        Assert.NotEqual("4321", saved.PinHash);
        Assert.True((await _login.LoginAsync(beto.Id, "4321")).Succeeded);
    }

    [Fact]
    public async Task Create_IsAudited_WithoutThePin()
    {
        await CreateAsync(pin: "4321");

        var audit = Assert.Single(await AuditAsync("USER_CREATED"));
        Assert.Equal(_admin.Id, audit.UserId);
        Assert.Contains("Beto", audit.NewValue);
        Assert.DoesNotContain("4321", audit.NewValue);
    }

    [Theory]
    [InlineData("")]
    [InlineData("123")]
    [InlineData("12345")]
    [InlineData("12a4")]
    [InlineData("１２３４")] // full-width digits are not ASCII digits
    public async Task Create_WithAPinThatIsNotFourDigits_IsRefused(string pin)
    {
        var result = await _users.CreateAsync(_admin.Id, new UserInput("Beto", UserRole.Cashier, _centro.Id), pin);

        Assert.Equal(UserError.InvalidPin, result.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("B")]
    public async Task Create_WithoutAProperName_IsRefused(string name)
    {
        var result = await _users.CreateAsync(_admin.Id, new UserInput(name, UserRole.Cashier, _centro.Id), "4321");

        Assert.Equal(UserError.InvalidName, result.Error);
    }

    [Fact]
    public async Task Create_InAnInactiveOrUnknownBranch_IsRefused()
    {
        Assert.Equal(UserError.BranchNotFound, (await _users.CreateAsync(_admin.Id, new UserInput("Beto", UserRole.Cashier, _closed.Id), "4321")).Error);
        Assert.Equal(UserError.BranchNotFound, (await _users.CreateAsync(_admin.Id, new UserInput("Beto", UserRole.Cashier, Guid.NewGuid()), "4321")).Error);
    }

    [Fact]
    public async Task Create_WithTheNameOfAnActiveUserOfTheSameBranch_IsRefused()
    {
        // The login screen lists names: two "Carla" in one branch would be confusing.
        var sameBranch = await _users.CreateAsync(_admin.Id, new UserInput("carla", UserRole.Cashier, _centro.Id), "4321");
        Assert.Equal(UserError.DuplicateName, sameBranch.Error);

        await CreateAsync("Carla", branch: _norte); // another branch is fine
    }

    [Fact]
    public async Task Create_WithTheNameOfAnInactiveUser_IsAllowed()
    {
        await _users.SetActiveAsync(_admin.Id, _cashier.Id, false);

        await CreateAsync("Carla");
    }

    [Theory]
    [InlineData(UserRole.Manager)]
    [InlineData(UserRole.Cashier)]
    [InlineData(UserRole.Marketing)]
    public async Task Create_BySomeoneWhoIsNotAnAdmin_IsRefused(UserRole role)
    {
        var actor = role switch { UserRole.Manager => _manager, UserRole.Cashier => _cashier, _ => await CreateAsync("Mónica", UserRole.Marketing) };

        var result = await _users.CreateAsync(actor.Id, new UserInput("Beto", UserRole.Cashier, _centro.Id), "4321");

        Assert.Equal(UserError.NotAllowed, result.Error);
    }

    [Fact]
    public async Task Create_SavesPhoneAndEmail_Trimmed_EmailLowerCase_EmptyAsNull()
    {
        var result = await _users.CreateAsync(_admin.Id, new UserInput("Beto", UserRole.Cashier, _centro.Id, " 55 1234 5678 ", " Beto@7Clean.mx "), "4321");
        var other = await _users.CreateAsync(_admin.Id, new UserInput("Lalo", UserRole.Cashier, _centro.Id, "  ", ""), "4321");

        var beto = await ReloadAsync(result.User!.Id);
        Assert.Equal(("5512345678", "beto@7clean.mx"), (beto.Phone, beto.Email));
        var lalo = await ReloadAsync(other.User!.Id);
        Assert.Equal(((string?)null, (string?)null), (lalo.Phone, lalo.Email));
    }

    [Theory]
    [InlineData("12345", null, UserError.InvalidPhone)]
    [InlineData("55 1234 5678 ext", null, UserError.InvalidPhone)]
    [InlineData("55 1234 56789", null, UserError.InvalidPhone)]   // 11 digits: the phone is exactly 10
    [InlineData(null, "beto@", UserError.InvalidEmail)]
    public async Task Create_WithAnInvalidPhoneOrEmail_IsRefused(string? phone, string? email, UserError expected)
    {
        Assert.Equal(expected, (await _users.CreateAsync(_admin.Id, new UserInput("Beto", UserRole.Cashier, _centro.Id, phone, email), "4321")).Error);
    }

    // ---------- Editing ----------

    [Fact]
    public async Task Update_ChangesNameRoleAndBranch_AndIsAudited()
    {
        var error = await _users.UpdateAsync(_admin.Id, _cashier.Id, new UserInput("Carla R.", UserRole.Manager, _norte.Id));

        Assert.Null(error);
        var saved = await ReloadAsync(_cashier.Id);
        Assert.Equal("Carla R.", saved.Name);
        Assert.Equal(UserRole.Manager, saved.Role);
        Assert.Equal(_norte.Id, saved.BranchId);
        var audit = Assert.Single(await AuditAsync("USER_UPDATED"));
        Assert.Contains("Cashier", audit.OldValue);
        Assert.Contains("Manager", audit.NewValue);
    }

    [Fact]
    public async Task Update_ToANameTakenInTheBranch_IsRefused()
    {
        Assert.Equal(UserError.DuplicateName, await _users.UpdateAsync(_admin.Id, _cashier.Id, new UserInput("MARIO", UserRole.Cashier, _centro.Id)));
    }

    [Fact]
    public async Task Update_TheirOwnRole_IsRefused()
    {
        // Keeps at least one Admin: the one making changes cannot demote themselves.
        Assert.Equal(UserError.CannotChangeOwnRole, await _users.UpdateAsync(_admin.Id, _admin.Id, new UserInput("Ana", UserRole.Cashier, _centro.Id)));
        Assert.Null(await _users.UpdateAsync(_admin.Id, _admin.Id, new UserInput("Ana María", UserRole.Admin, _norte.Id)));
    }

    [Fact]
    public async Task Update_AnUnknownUser_IsReported()
    {
        Assert.Equal(UserError.UserNotFound, await _users.UpdateAsync(_admin.Id, Guid.NewGuid(), new UserInput("X Y", UserRole.Cashier, _centro.Id)));
    }

    [Fact]
    public async Task Update_ChangesPhoneAndEmail()
    {
        var beto = await CreateAsync("Beto");

        Assert.Null(await _users.UpdateAsync(_admin.Id, beto.Id, new UserInput("Beto", UserRole.Cashier, _centro.Id, "+52 55 9876 5432", "beto@7clean.mx")));

        var saved = await ReloadAsync(beto.Id);
        Assert.Equal(("5598765432", "beto@7clean.mx"), (saved.Phone, saved.Email));
        Assert.Single(await AuditAsync("USER_UPDATED"));
    }

    // ---------- Searching (Usuarios › Buscar) ----------

    [Theory]
    [InlineData("magallan", true)]        // accents and case don't matter
    [InlineData("UBIK", true)]
    [InlineData("5598", true)]            // phone digits, whatever the spaces
    [InlineData("55 98 37", true)]
    [InlineData("ubik.m@", true)]         // part of the email
    [InlineData("7clean", true)]
    [InlineData("", true)]                // nothing typed: everyone
    [InlineData("   ", true)]
    [InlineData("perez", false)]
    [InlineData("1111", false)]
    public void Matches_ByNamePhoneOrEmail(string search, bool expected)
    {
        var user = new User { Name = "Ubik Magallán", PinHash = "x", Phone = "55 9837 8810", Email = "ubik.m@7clean.mx" };

        Assert.Equal(expected, UserService.Matches(user, search));
    }

    [Fact]
    public void Matches_AUserWithoutPhoneOrEmail_ByName()
    {
        var user = new User { Name = "Carla", PinHash = "x" };

        Assert.True(UserService.Matches(user, "car"));
        Assert.False(UserService.Matches(user, "55"));
    }

    // ---------- PIN and lock ----------

    [Fact]
    public async Task ResetPin_ReplacesThePin_AndUnlocksTheUser()
    {
        for (var i = 0; i < LoginService.MaxFailedAttempts; i++) await _login.LoginAsync(_cashier.Id, "0000");
        Assert.NotNull((await ReloadAsync(_cashier.Id)).LockedUntilUtc);

        Assert.Null(await _users.ResetPinAsync(_admin.Id, _cashier.Id, "9876"));

        var saved = await ReloadAsync(_cashier.Id);
        Assert.Null(saved.LockedUntilUtc);
        Assert.Equal(0, saved.FailedPinAttempts);
        Assert.False((await _login.LoginAsync(_cashier.Id, "3333")).Succeeded);
        Assert.True((await _login.LoginAsync(_cashier.Id, "9876")).Succeeded);
        var audit = Assert.Single(await AuditAsync("USER_PIN_RESET"));
        Assert.DoesNotContain("9876", audit.NewValue ?? "");
    }

    [Fact]
    public async Task ResetPin_WithAnInvalidPin_IsRefused()
    {
        Assert.Equal(UserError.InvalidPin, await _users.ResetPinAsync(_admin.Id, _cashier.Id, "12"));
    }

    [Fact]
    public async Task Unlock_LetsTheUserTryAgainRightAway()
    {
        for (var i = 0; i < LoginService.MaxFailedAttempts; i++) await _login.LoginAsync(_cashier.Id, "0000");

        Assert.Null(await _users.UnlockAsync(_admin.Id, _cashier.Id));

        Assert.True((await _login.LoginAsync(_cashier.Id, "3333")).Succeeded);
        Assert.Single(await AuditAsync("USER_UNLOCKED"));
    }

    // ---------- Deactivating ----------

    [Fact]
    public async Task Deactivate_TheUserCanNoLongerLogIn_UntilReactivated()
    {
        Assert.Null(await _users.SetActiveAsync(_admin.Id, _cashier.Id, false));
        Assert.Equal(LoginFailure.UserInactive, (await _login.LoginAsync(_cashier.Id, "3333")).Failure);
        Assert.Single(await AuditAsync("USER_DEACTIVATED"));

        Assert.Null(await _users.SetActiveAsync(_admin.Id, _cashier.Id, true));
        Assert.True((await _login.LoginAsync(_cashier.Id, "3333")).Succeeded);
        Assert.Single(await AuditAsync("USER_REACTIVATED"));
    }

    [Fact]
    public async Task Deactivate_Themselves_IsRefused()
    {
        Assert.Equal(UserError.CannotDeactivateSelf, await _users.SetActiveAsync(_admin.Id, _admin.Id, false));
    }

    [Fact]
    public async Task Reactivate_WhenSomeoneElseNowHasTheName_IsRefused()
    {
        await _users.SetActiveAsync(_admin.Id, _cashier.Id, false);
        await CreateAsync("Carla");

        Assert.Equal(UserError.DuplicateName, await _users.SetActiveAsync(_admin.Id, _cashier.Id, true));
    }

    [Fact]
    public async Task Reactivate_InAnInactiveBranch_IsRefused()
    {
        await using (var db = _database.CreateDbContext())
        {
            db.Users.Add(new User { Name = "Olga", PinHash = "x", BranchId = _closed.Id, IsActive = false });
            await db.SaveChangesAsync();
        }
        var olga = (await _users.GetAllAsync()).Single(u => u.Name == "Olga");

        Assert.Equal(UserError.BranchNotFound, await _users.SetActiveAsync(_admin.Id, olga.Id, true));
    }
}

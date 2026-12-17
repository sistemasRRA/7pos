using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using SevenPos.Core.Cash;
using SevenPos.Core.Organization;

namespace SevenPos.Core.Tests;

/// <summary>One test per rule in docs/features/currencies.md.</summary>
public class CurrencyServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 17, 18, 0, 0, TimeSpan.Zero));
    private readonly CurrencyService _currencies;
    private readonly Branch _centro = new() { Name = "Centro", Code = "CEN" };
    private readonly User _admin, _manager, _cashier, _marketing, _formerAdmin;

    public CurrencyServiceTests()
    {
        _currencies = new CurrencyService(_database, _clock);
        _admin = NewUser("Ana", UserRole.Admin);
        _manager = NewUser("Mario", UserRole.Manager);
        _cashier = NewUser("Carla", UserRole.Cashier);
        _marketing = NewUser("Mónica", UserRole.Marketing);
        _formerAdmin = NewUser("Fede", UserRole.Admin);
        _formerAdmin.IsActive = false;

        using var db = _database.CreateDbContext();
        db.Branches.Add(_centro);
        db.Users.AddRange(_admin, _manager, _cashier, _marketing, _formerAdmin);
        db.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    private User NewUser(string name, UserRole role) => new() { Name = name, PinHash = "x", Role = role, BranchId = _centro.Id };

    private async Task<Currency> CreateAsync(string code = "USD", string name = "Dólar estadounidense", string symbol = "US$", decimal rate = 17.92m)
    {
        var result = await _currencies.CreateAsync(_admin.Id, code, new(name, symbol, rate));
        Assert.Null(result.Error);
        return result.Currency!;
    }

    private async Task<Currency> ReloadAsync(Guid id)
    {
        await using var db = _database.CreateDbContext();
        return await db.Currencies.SingleAsync(c => c.Id == id);
    }

    private async Task<List<AuditLog>> AuditAsync(string action)
    {
        await using var db = _database.CreateDbContext();
        return await db.AuditLogs.Where(a => a.Action == action).ToListAsync();
    }

    // ---------- Rule 1: only an active Admin ----------

    [Fact]
    public async Task Create_ByAnAdmin_AddsAnActiveCurrency_WithTheRateDate()
    {
        var usd = await CreateAsync();

        var saved = await ReloadAsync(usd.Id);
        Assert.Equal("USD", saved.Code);
        Assert.Equal("Dólar estadounidense", saved.Name);
        Assert.Equal("US$", saved.Symbol);
        Assert.Equal(17.92m, saved.Rate);
        Assert.True(saved.IsActive);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, saved.RateUpdatedAtUtc);
    }

    [Fact]
    public async Task Create_ByAnyoneButAnActiveAdmin_IsRefused()
    {
        foreach (var user in new[] { _manager, _cashier, _marketing, _formerAdmin })
        {
            var result = await _currencies.CreateAsync(user.Id, "USD", new("Dólar", "US$", 17.92m));
            Assert.Equal(CurrencyError.NotAllowed, result.Error);
        }
        await using var db = _database.CreateDbContext();
        Assert.Empty(db.Currencies);
    }

    [Fact]
    public async Task UpdateAndSetActive_ByANonAdmin_AreRefused()
    {
        var usd = await CreateAsync();

        Assert.Equal(CurrencyError.NotAllowed, await _currencies.UpdateAsync(_cashier.Id, usd.Id, new("Dólar", "US$", 18m)));
        Assert.Equal(CurrencyError.NotAllowed, await _currencies.SetActiveAsync(_manager.Id, usd.Id, false));
        Assert.Equal(17.92m, (await ReloadAsync(usd.Id)).Rate);
    }

    // ---------- Rule 2: the code ----------

    [Fact]
    public async Task Create_TrimsAndUppercasesTheCode()
    {
        var eur = await CreateAsync(code: " eur ", name: "Euro", symbol: "€", rate: 19.5m);

        Assert.Equal("EUR", (await ReloadAsync(eur.Id)).Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("US")]
    [InlineData("USDT")]
    [InlineData("U$D")]
    [InlineData("12A")]
    public async Task Create_WithACodeThatIsNotThreeLetters_IsRefused(string code)
    {
        var result = await _currencies.CreateAsync(_admin.Id, code, new("Dólar", "US$", 17.92m));

        Assert.Equal(CurrencyError.InvalidCode, result.Error);
    }

    [Theory]
    [InlineData("MXN")]
    [InlineData("mxn")]
    public async Task Create_ThePeso_IsRefused_BecauseItIsTheBase(string code)
    {
        var result = await _currencies.CreateAsync(_admin.Id, code, new("Peso", "$", 1m));

        Assert.Equal(CurrencyError.BaseCurrency, result.Error);
    }

    [Fact]
    public async Task Create_ACodeThatExists_EvenInactive_IsRefused()
    {
        var usd = await CreateAsync();
        await _currencies.SetActiveAsync(_admin.Id, usd.Id, false);

        var result = await _currencies.CreateAsync(_admin.Id, "usd", new("Dólar", "US$", 18m));

        Assert.Equal(CurrencyError.DuplicateCode, result.Error);
    }

    // ---------- Rule 3: name, symbol and rate ----------

    [Theory]
    [InlineData("D", "US$", 17.92)]
    [InlineData("  ", "US$", 17.92)]
    public async Task Create_WithAnInvalidName_IsRefused(string name, string symbol, decimal rate)
    {
        var result = await _currencies.CreateAsync(_admin.Id, "USD", new(name, symbol, rate));

        Assert.Equal(CurrencyError.InvalidName, result.Error);
    }

    [Fact]
    public async Task Create_WithANameOver40Characters_IsRefused()
    {
        var result = await _currencies.CreateAsync(_admin.Id, "USD", new(new string('D', 41), "US$", 17.92m));

        Assert.Equal(CurrencyError.InvalidName, result.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("US$$$$")]
    public async Task Create_WithAnInvalidSymbol_IsRefused(string symbol)
    {
        var result = await _currencies.CreateAsync(_admin.Id, "USD", new("Dólar", symbol, 17.92m));

        Assert.Equal(CurrencyError.InvalidSymbol, result.Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(17.92345)]
    [InlineData(100000.01)]
    public async Task Create_WithAnInvalidRate_IsRefused(decimal rate)
    {
        var result = await _currencies.CreateAsync(_admin.Id, "USD", new("Dólar", "US$", rate));

        Assert.Equal(CurrencyError.InvalidRate, result.Error);
    }

    [Theory]
    [InlineData(0.0001)]
    [InlineData(17.9234)]
    [InlineData(100000)]
    public async Task Create_WithARateOfUpToFourDecimals_IsAccepted(decimal rate)
    {
        var currency = await CreateAsync(rate: rate);

        Assert.Equal(rate, (await ReloadAsync(currency.Id)).Rate);
    }

    // ---------- Rule 4: editing; the code never changes ----------

    [Fact]
    public async Task Update_ChangesNameSymbolAndRate_AndTheRateDate()
    {
        var usd = await CreateAsync();
        _clock.Advance(TimeSpan.FromDays(1));

        var error = await _currencies.UpdateAsync(_admin.Id, usd.Id, new(" Dólar ", " USD$ ", 18.05m));

        Assert.Null(error);
        var saved = await ReloadAsync(usd.Id);
        Assert.Equal(("USD", "Dólar", "USD$", 18.05m), (saved.Code, saved.Name, saved.Symbol, saved.Rate));
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, saved.RateUpdatedAtUtc);
    }

    [Fact]
    public async Task Update_WithoutChangingTheRate_KeepsTheRateDate()
    {
        var usd = await CreateAsync();
        var created = (await ReloadAsync(usd.Id)).RateUpdatedAtUtc;
        _clock.Advance(TimeSpan.FromDays(1));

        await _currencies.UpdateAsync(_admin.Id, usd.Id, new("Dólar", "US$", 17.92m));

        Assert.Equal(created, (await ReloadAsync(usd.Id)).RateUpdatedAtUtc);
    }

    [Fact]
    public async Task Update_AMissingCurrency_IsRefused()
    {
        Assert.Equal(CurrencyError.CurrencyNotFound, await _currencies.UpdateAsync(_admin.Id, Guid.NewGuid(), new("Dólar", "US$", 18m)));
    }

    [Fact]
    public async Task Update_WithAnInvalidRate_IsRefused_AndKeepsTheOldOne()
    {
        var usd = await CreateAsync();

        Assert.Equal(CurrencyError.InvalidRate, await _currencies.UpdateAsync(_admin.Id, usd.Id, new("Dólar", "US$", 0m)));
        Assert.Equal(17.92m, (await ReloadAsync(usd.Id)).Rate);
    }

    // ---------- Rule 5: deactivate and reactivate ----------

    [Fact]
    public async Task SetActive_TurnsACurrencyOffAndOn()
    {
        var usd = await CreateAsync();

        Assert.Null(await _currencies.SetActiveAsync(_admin.Id, usd.Id, false));
        Assert.False((await ReloadAsync(usd.Id)).IsActive);

        Assert.Null(await _currencies.SetActiveAsync(_admin.Id, usd.Id, true));
        Assert.True((await ReloadAsync(usd.Id)).IsActive);
    }

    [Fact]
    public async Task SetActive_AMissingCurrency_IsRefused()
    {
        Assert.Equal(CurrencyError.CurrencyNotFound, await _currencies.SetActiveAsync(_admin.Id, Guid.NewGuid(), false));
    }

    // ---------- Rule 6: listing ----------

    [Fact]
    public async Task GetAll_ListsActiveFirst_ThenByCode()
    {
        var usd = await CreateAsync("USD");
        await CreateAsync("EUR", "Euro", "€", 19.5m);
        await CreateAsync("CAD", "Dólar canadiense", "C$", 12.9m);
        await _currencies.SetActiveAsync(_admin.Id, usd.Id, false);

        var all = await _currencies.GetAllAsync();

        Assert.Equal(["CAD", "EUR", "USD"], all.Select(c => c.Code));
    }

    [Fact]
    public async Task GetActive_LeavesOutInactiveCurrencies()
    {
        var usd = await CreateAsync("USD");
        await CreateAsync("EUR", "Euro", "€", 19.5m);
        await _currencies.SetActiveAsync(_admin.Id, usd.Id, false);

        var active = await _currencies.GetActiveAsync();

        Assert.Equal(["EUR"], active.Select(c => c.Code));
    }

    // ---------- Rule 7: the converted total ----------

    [Theory]
    [InlineData(1234.56, 17.92, 68.89)]
    [InlineData(100, 3, 33.33)]
    [InlineData(0.45, 18, 0.03)] // 0.025 rounds up
    [InlineData(0, 17.92, 0)]
    [InlineData(500, 1, 500)]
    public void Convert_DividesByTheRate_AndRoundsToCents(decimal pesos, decimal rate, decimal expected)
    {
        Assert.Equal(expected, CurrencyService.Convert(pesos, rate));
    }

    // ---------- Rule 8: audit ----------

    [Fact]
    public async Task EveryChange_IsAudited_WithTheOldAndNewRate()
    {
        var usd = await CreateAsync();
        await _currencies.UpdateAsync(_admin.Id, usd.Id, new("Dólar estadounidense", "US$", 18.10m));
        await _currencies.SetActiveAsync(_admin.Id, usd.Id, false);
        await _currencies.SetActiveAsync(_admin.Id, usd.Id, true);

        Assert.Single(await AuditAsync("CURRENCY_CREATED"));
        Assert.Single(await AuditAsync("CURRENCY_DEACTIVATED"));
        Assert.Single(await AuditAsync("CURRENCY_REACTIVATED"));
        var update = Assert.Single(await AuditAsync("CURRENCY_UPDATED"));
        Assert.Equal(_admin.Id, update.UserId);
        Assert.Equal(_centro.Id, update.BranchId);
        Assert.Equal(17.92m, JsonDocument.Parse(update.OldValue!).RootElement.GetProperty("Rate").GetDecimal());
        Assert.Equal(18.10m, JsonDocument.Parse(update.NewValue!).RootElement.GetProperty("Rate").GetDecimal());
    }

    [Fact]
    public async Task Update_WithNothingChanged_IsNotAudited()
    {
        var usd = await CreateAsync();

        await _currencies.UpdateAsync(_admin.Id, usd.Id, new("Dólar estadounidense", "US$", 17.92m));
        await _currencies.SetActiveAsync(_admin.Id, usd.Id, true);

        Assert.Empty(await AuditAsync("CURRENCY_UPDATED"));
        Assert.Empty(await AuditAsync("CURRENCY_REACTIVATED"));
    }
}

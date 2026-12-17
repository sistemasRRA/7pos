using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;
using SevenPos.Core.Organization;

namespace SevenPos.Core.Cash;

public enum CurrencyError { NotAllowed, CurrencyNotFound, InvalidCode, BaseCurrency, DuplicateCode, InvalidName, InvalidSymbol, InvalidRate }

/// <summary>What the Monedas pop-up edits; the code is set once, on create.</summary>
public record CurrencyInput(string Name, string Symbol, decimal Rate);

public record CurrencyCreation(Currency? Currency, CurrencyError? Error);

/// <summary>Foreign currencies and their exchange rates, managed by an Admin. Rules: docs/features/currencies.md.</summary>
public partial class CurrencyService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    /// <summary>Prices and payments are in pesos; this code is the base and cannot be added.</summary>
    public const string BaseCode = "MXN";
    public const int MaxNameLength = 40;
    public const int MaxSymbolLength = 5;
    public const decimal MaxRate = 100_000m;

    [GeneratedRegex("^[A-Z]{3}$")]
    private static partial Regex CodePattern();

    /// <summary>Every currency, active first, then by code.</summary>
    public async Task<List<Currency>> GetAllAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Currencies.AsNoTracking().OrderByDescending(c => c.IsActive).ThenBy(c => c.Code).ToListAsync();
    }

    /// <summary>The currencies Cobrar offers, by code.</summary>
    public async Task<List<Currency>> GetActiveAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Currencies.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Code).ToListAsync();
    }

    /// <summary>A total in pesos expressed in the currency, rounded to cents (half away from zero).</summary>
    public static decimal Convert(decimal pesos, decimal rate) => Math.Round(pesos / rate, 2, MidpointRounding.AwayFromZero);

    public async Task<CurrencyCreation> CreateAsync(Guid actorUserId, string code, CurrencyInput input)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AdminGuard.ActiveAdminAsync(db, actorUserId);
        if (actor is null) return new(null, CurrencyError.NotAllowed);

        code = code.Trim().ToUpperInvariant();
        if (code == BaseCode) return new(null, CurrencyError.BaseCurrency);
        if (!CodePattern().IsMatch(code)) return new(null, CurrencyError.InvalidCode);
        if (Normalize(input, out var clean) is { } invalid) return new(null, invalid);
        if (await db.Currencies.AnyAsync(c => c.Code == code)) return new(null, CurrencyError.DuplicateCode);

        var now = clock.GetUtcNow().UtcDateTime;
        var currency = new Currency { Code = code, Name = clean.Name, Symbol = clean.Symbol, Rate = clean.Rate, RateUpdatedAtUtc = now };
        db.Currencies.Add(currency);
        db.AuditLogs.Add(AdminGuard.Audit(actor, actor.BranchId, "CURRENCY_CREATED", null, new { code, clean.Name, clean.Symbol, clean.Rate }, now));
        await db.SaveChangesAsync();
        return new(currency, null);
    }

    /// <summary>Changes the name, symbol and rate. A new rate also updates the rate date.</summary>
    public async Task<CurrencyError?> UpdateAsync(Guid actorUserId, Guid currencyId, CurrencyInput input)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AdminGuard.ActiveAdminAsync(db, actorUserId);
        if (actor is null) return CurrencyError.NotAllowed;
        var currency = await db.Currencies.SingleOrDefaultAsync(c => c.Id == currencyId);
        if (currency is null) return CurrencyError.CurrencyNotFound;
        if (Normalize(input, out var clean) is { } invalid) return invalid;

        var before = new CurrencyInput(currency.Name, currency.Symbol, currency.Rate);
        if (before == clean) return null;

        var now = clock.GetUtcNow().UtcDateTime;
        if (currency.Rate != clean.Rate) currency.RateUpdatedAtUtc = now;
        (currency.Name, currency.Symbol, currency.Rate) = (clean.Name, clean.Symbol, clean.Rate);
        db.AuditLogs.Add(AdminGuard.Audit(actor, actor.BranchId, "CURRENCY_UPDATED", before, clean, now));
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Turns a currency off (Cobrar stops offering it) or on again.</summary>
    public async Task<CurrencyError?> SetActiveAsync(Guid actorUserId, Guid currencyId, bool active)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AdminGuard.ActiveAdminAsync(db, actorUserId);
        if (actor is null) return CurrencyError.NotAllowed;
        var currency = await db.Currencies.SingleOrDefaultAsync(c => c.Id == currencyId);
        if (currency is null) return CurrencyError.CurrencyNotFound;
        if (currency.IsActive == active) return null;

        currency.IsActive = active;
        db.AuditLogs.Add(AdminGuard.Audit(actor, actor.BranchId, active ? "CURRENCY_REACTIVATED" : "CURRENCY_DEACTIVATED",
            null, new { currency.Code, currency.Rate }, clock.GetUtcNow().UtcDateTime));
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Trims the name and symbol; the first rule broken, if any.</summary>
    private static CurrencyError? Normalize(CurrencyInput input, out CurrencyInput clean)
    {
        clean = input with { Name = input.Name.Trim(), Symbol = input.Symbol.Trim() };
        if (clean.Name.Length is < 2 or > MaxNameLength) return CurrencyError.InvalidName;
        if (clean.Symbol.Length is < 1 or > MaxSymbolLength) return CurrencyError.InvalidSymbol;
        if (clean.Rate is <= 0 or > MaxRate || Math.Round(clean.Rate, 4) != clean.Rate) return CurrencyError.InvalidRate;
        return null;
    }
}

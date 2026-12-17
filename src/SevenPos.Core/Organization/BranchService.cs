using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;

namespace SevenPos.Core.Organization;

public enum BranchError
{
    NotAllowed, BranchNotFound, InvalidName, InvalidCode, DuplicateName, DuplicateCode, InvalidAlertEmails,
    HasActiveUsers, HasOpenShift, InvalidAddress, InvalidPhone, InvalidEmail,
}

public record BranchCreation(Branch? Branch, BranchError? Error);

/// <summary>
/// What the Sucursales pop-up edits (the code is set once, on create). AlertEmails: up to 5, separated by "," or ";".
/// Empty optional fields are stored as null.
/// </summary>
public record BranchDetails(string Name, string? AlertEmails = null, string? Address = null, string? Phone = null, string? Email = null);

/// <summary>A service a branch offers and the list it sells from, e.g. Tintorería → Lista AA (ADR 0020).</summary>
public record BranchServiceRow(Guid ServiceLineId, string Service, Guid PriceListId, string PriceList);

/// <summary>A branch for the admin list: its services with their lists, and how many active users it has.</summary>
public record BranchOverview(Branch Branch, IReadOnlyList<BranchServiceRow> Services, int ActiveUsers);

/// <summary>Branches, managed by an Admin. Rules: docs/features/user-admin.md.</summary>
public partial class BranchService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    public const int MaxAlertEmails = 5;
    public const int MaxAddressLength = 200;
    public const int MaxPhoneLength = 30;
    public const int MaxEmailLength = 120;

    /// <summary>Printed at the start of every garment label: 2–10 capital letters, digits or "-".</summary>
    [GeneratedRegex("^[A-Z0-9-]{2,10}$")]
    private static partial Regex CodePattern();

    [GeneratedRegex(@"^[^@\s,;]+@[^@\s,;]+\.[^@\s,;]+$")]
    private static partial Regex EmailPattern();

    /// <summary>Digits with optional spaces, dashes, parentheses and a leading "+"; 10 to 15 digits are checked apart.</summary>
    [GeneratedRegex(@"^\+?[0-9 ()-]+$")]
    private static partial Regex PhonePattern();

    /// <summary>Every branch, active first, then by name, with its active services in service order.</summary>
    public async Task<List<BranchOverview>> GetAllAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var branches = await db.Branches
            .OrderByDescending(b => b.IsActive).ThenBy(b => b.Name)
            .Select(b => new
            {
                Branch = b,
                Services = b.Services.Where(s => s.IsActive)
                    .OrderBy(s => s.ServiceLine!.SortOrder).ThenBy(s => s.ServiceLine!.Name)
                    .Select(s => new BranchServiceRow(s.ServiceLineId, s.ServiceLine!.Name, s.PriceListId, s.PriceList!.Name))
                    .ToList(),
                ActiveUsers = db.Users.Count(u => u.BranchId == b.Id && u.IsActive),
            })
            .AsNoTracking()
            .ToListAsync();
        return branches.Select(b => new BranchOverview(b.Branch, b.Services, b.ActiveUsers)).ToList();
    }

    /// <summary>
    /// Creates an active branch. It starts without services: Admin or Marketing gives it services and
    /// their price lists (ADR 0020), and until then it sells nothing. The code never changes afterwards
    /// because it is printed on the garment labels.
    /// </summary>
    public async Task<BranchCreation> CreateAsync(Guid actorUserId, string code, BranchDetails details)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AdminGuard.ActiveAdminAsync(db, actorUserId);
        if (actor is null) return new(null, BranchError.NotAllowed);

        code = code.Trim().ToUpperInvariant();
        if (Normalize(details, out var clean) is { } invalid) return new(null, invalid);
        if (!CodePattern().IsMatch(code)) return new(null, BranchError.InvalidCode);
        if (await db.Branches.AnyAsync(b => b.Code == code)) return new(null, BranchError.DuplicateCode);
        if (await NameTakenAsync(db, clean.Name, exceptId: null)) return new(null, BranchError.DuplicateName);

        var now = clock.GetUtcNow().UtcDateTime;
        var branch = new Branch { Name = clean.Name, Code = code };
        Apply(branch, clean);
        db.Branches.Add(branch);
        db.AuditLogs.Add(AdminGuard.Audit(actor, branch.Id, "BRANCH_CREATED", null, new { code, details = clean }, now));
        await db.SaveChangesAsync();
        return new(branch, null);
    }

    /// <summary>Changes the name, address, phone, email and alert emails (empty clears an optional field).</summary>
    public async Task<BranchError?> UpdateAsync(Guid actorUserId, Guid branchId, BranchDetails details)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AdminGuard.ActiveAdminAsync(db, actorUserId);
        if (actor is null) return BranchError.NotAllowed;
        var branch = await db.Branches.SingleOrDefaultAsync(b => b.Id == branchId);
        if (branch is null) return BranchError.BranchNotFound;

        if (Normalize(details, out var clean) is { } invalid) return invalid;
        if (await NameTakenAsync(db, clean.Name, exceptId: branch.Id)) return BranchError.DuplicateName;

        var before = new BranchDetails(branch.Name, branch.AlertEmails, branch.Address, branch.Phone, branch.Email);
        if (before == clean) return null;
        Apply(branch, clean);
        db.AuditLogs.Add(AdminGuard.Audit(actor, branch.Id, "BRANCH_UPDATED", before, clean, clock.GetUtcNow().UtcDateTime));
        await db.SaveChangesAsync();
        return null;
    }

    private static void Apply(Branch branch, BranchDetails details) =>
        (branch.Name, branch.AlertEmails, branch.Address, branch.Phone, branch.Email) =
        (details.Name, details.AlertEmails, details.Address, details.Phone, details.Email);

    /// <summary>Trims everything, empty optional fields become null, the email goes lower case; the first rule broken, if any.</summary>
    private static BranchError? Normalize(BranchDetails details, out BranchDetails clean)
    {
        static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        clean = details with
        {
            Name = details.Name.Trim(),
            Address = Optional(details.Address),
            Phone = Optional(details.Phone),
            Email = Optional(details.Email)?.ToLowerInvariant(),
        };
        if (!IsValidName(clean.Name)) return BranchError.InvalidName;
        if (clean.Address is { Length: > MaxAddressLength }) return BranchError.InvalidAddress;
        if (clean.Phone is { } phone && !(phone.Length <= MaxPhoneLength && PhonePattern().IsMatch(phone)
                                          && phone.Count(char.IsAsciiDigit) is >= 10 and <= 15))
            return BranchError.InvalidPhone;
        if (clean.Email is { } email && !(email.Length <= MaxEmailLength && EmailPattern().IsMatch(email))) return BranchError.InvalidEmail;
        if (!TryNormalizeEmails(details.AlertEmails, out var alertEmails)) return BranchError.InvalidAlertEmails;
        clean = clean with { AlertEmails = alertEmails };
        return null;
    }

    /// <summary>
    /// Deactivates or reactivates a branch. Deactivating needs no active users (move or
    /// deactivate them first) and no open shift (close the drawer first).
    /// </summary>
    public async Task<BranchError?> SetActiveAsync(Guid actorUserId, Guid branchId, bool active)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AdminGuard.ActiveAdminAsync(db, actorUserId);
        if (actor is null) return BranchError.NotAllowed;
        var branch = await db.Branches.SingleOrDefaultAsync(b => b.Id == branchId);
        if (branch is null) return BranchError.BranchNotFound;
        if (branch.IsActive == active) return null;

        if (!active)
        {
            if (await db.Users.AnyAsync(u => u.BranchId == branch.Id && u.IsActive)) return BranchError.HasActiveUsers;
            if (await db.Shifts.AnyAsync(s => s.BranchId == branch.Id && s.ClosedAtUtc == null)) return BranchError.HasOpenShift;
        }

        branch.IsActive = active;
        db.AuditLogs.Add(AdminGuard.Audit(actor, branch.Id, active ? "BRANCH_REACTIVATED" : "BRANCH_DEACTIVATED",
            null, new { name = branch.Name, code = branch.Code }, clock.GetUtcNow().UtcDateTime));
        await db.SaveChangesAsync();
        return null;
    }

    private static bool IsValidName(string name) => name.Length is >= 2 and <= 60;

    private static Task<bool> NameTakenAsync(PosDbContext db, string name, Guid? exceptId)
    {
        var lower = name.ToLower();
        return db.Branches.AnyAsync(b => b.Id != exceptId && b.Name.ToLower() == lower);
    }

    /// <summary>"a@x.mx ; b@x.mx" or "a@x.mx , b@x.mx" → "a@x.mx,b@x.mx"; empty → null. False if any is not an email or there are more than 5.</summary>
    private static bool TryNormalizeEmails(string? input, out string? normalized)
    {
        normalized = null;
        if (string.IsNullOrWhiteSpace(input)) return true;
        var emails = input.Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (emails.Length > MaxAlertEmails || !emails.All(e => EmailPattern().IsMatch(e))) return false;
        normalized = string.Join(",", emails);
        return true;
    }
}

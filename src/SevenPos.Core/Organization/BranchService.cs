using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;

namespace SevenPos.Core.Organization;

public enum BranchError
{
    NotAllowed, BranchNotFound, InvalidName, InvalidCode, DuplicateName, DuplicateCode, InvalidAlertEmails,
    HasActiveUsers, HasOpenShift,
}

public record BranchCreation(Branch? Branch, BranchError? Error);

/// <summary>A branch for the admin list: its price list (if Marketing assigned one) and how many active users it has.</summary>
public record BranchOverview(Branch Branch, string? PriceListName, int ActiveUsers);

/// <summary>Branches, managed by an Admin. Rules: docs/features/user-admin.md.</summary>
public partial class BranchService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    public const int MaxAlertEmails = 5;

    /// <summary>Printed at the start of every garment label: 2–10 capital letters, digits or "-".</summary>
    [GeneratedRegex("^[A-Z0-9-]{2,10}$")]
    private static partial Regex CodePattern();

    [GeneratedRegex(@"^[^@\s,]+@[^@\s,]+\.[^@\s,]+$")]
    private static partial Regex EmailPattern();

    /// <summary>Every branch, active first, then by name.</summary>
    public async Task<List<BranchOverview>> GetAllAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Branches
            .OrderByDescending(b => b.IsActive).ThenBy(b => b.Name)
            .Select(b => new BranchOverview(
                b,
                b.PriceList == null ? null : b.PriceList.Name,
                db.Users.Count(u => u.BranchId == b.Id && u.IsActive)))
            .AsNoTracking()
            .ToListAsync();
    }

    /// <summary>
    /// Creates an active branch. It starts without a price list: Admin or Marketing assigns
    /// one (ADR 0017), and until then it sells nothing. The code never changes afterwards
    /// because it is printed on the garment labels.
    /// </summary>
    public async Task<BranchCreation> CreateAsync(Guid actorUserId, string name, string code)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AdminGuard.ActiveAdminAsync(db, actorUserId);
        if (actor is null) return new(null, BranchError.NotAllowed);

        name = name.Trim();
        code = code.Trim().ToUpperInvariant();
        if (!IsValidName(name)) return new(null, BranchError.InvalidName);
        if (!CodePattern().IsMatch(code)) return new(null, BranchError.InvalidCode);
        if (await db.Branches.AnyAsync(b => b.Code == code)) return new(null, BranchError.DuplicateCode);
        if (await NameTakenAsync(db, name, exceptId: null)) return new(null, BranchError.DuplicateName);

        var now = clock.GetUtcNow().UtcDateTime;
        var branch = new Branch { Name = name, Code = code };
        db.Branches.Add(branch);
        db.AuditLogs.Add(AdminGuard.Audit(actor, branch.Id, "BRANCH_CREATED", null, new { name, code }, now));
        await db.SaveChangesAsync();
        return new(branch, null);
    }

    /// <summary>Changes the name and the alert emails (up to 5, comma-separated; empty clears them).</summary>
    public async Task<BranchError?> UpdateAsync(Guid actorUserId, Guid branchId, string name, string? alertEmails)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AdminGuard.ActiveAdminAsync(db, actorUserId);
        if (actor is null) return BranchError.NotAllowed;
        var branch = await db.Branches.SingleOrDefaultAsync(b => b.Id == branchId);
        if (branch is null) return BranchError.BranchNotFound;

        name = name.Trim();
        if (!IsValidName(name)) return BranchError.InvalidName;
        if (await NameTakenAsync(db, name, exceptId: branch.Id)) return BranchError.DuplicateName;
        if (!TryNormalizeEmails(alertEmails, out var emails)) return BranchError.InvalidAlertEmails;

        var before = new { name = branch.Name, alertEmails = branch.AlertEmails };
        branch.Name = name;
        branch.AlertEmails = emails;
        db.AuditLogs.Add(AdminGuard.Audit(actor, branch.Id, "BRANCH_UPDATED", before,
            new { name, alertEmails = emails }, clock.GetUtcNow().UtcDateTime));
        await db.SaveChangesAsync();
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

    /// <summary>"a@x.mx , b@x.mx" → "a@x.mx,b@x.mx"; empty → null. False if any is not an email or there are more than 5.</summary>
    private static bool TryNormalizeEmails(string? input, out string? normalized)
    {
        normalized = null;
        if (string.IsNullOrWhiteSpace(input)) return true;
        var emails = input.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (emails.Length > MaxAlertEmails || !emails.All(e => EmailPattern().IsMatch(e))) return false;
        normalized = string.Join(",", emails);
        return true;
    }
}

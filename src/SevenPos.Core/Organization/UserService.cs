using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;

namespace SevenPos.Core.Organization;

public enum UserError
{
    NotAllowed, UserNotFound, BranchNotFound, InvalidName, InvalidPin, DuplicateName,
    CannotChangeOwnRole, CannotDeactivateSelf, InvalidPhone, InvalidEmail,
}

/// <summary>What an Admin edits on a user. The PIN is set separately and never shown back. Phone and Email are optional.</summary>
public record UserInput(string Name, UserRole Role, Guid BranchId, string? Phone = null, string? Email = null);

public record UserCreation(User? User, UserError? Error);

/// <summary>Staff accounts, managed by an Admin. Rules: docs/features/user-admin.md.</summary>
public class UserService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    public const int PinLength = 4;

    public static bool IsValidPin(string pin) => pin.Length == PinLength && pin.All(char.IsAsciiDigit);

    /// <summary>
    /// Usuarios › Buscar: part of the name or email (ignoring case and accents), or the digits of the phone whatever
    /// the spaces ("5598" finds "55 9837 8810"). Nothing typed matches everyone.
    /// </summary>
    public static bool Matches(User user, string? search)
    {
        if (string.IsNullOrWhiteSpace(search)) return true;
        var text = search.Trim();
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        const CompareOptions loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        if (compare.IndexOf(user.Name, text, loose) >= 0) return true;
        if (user.Email is { } email && compare.IndexOf(email, text, loose) >= 0) return true;
        var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
        return digits.Length > 0 && digits.Length == text.Count(c => !char.IsWhiteSpace(c) && c is not ('-' or '(' or ')' or '+'))
               && user.Phone is { } phone && new string(phone.Where(char.IsAsciiDigit).ToArray()).Contains(digits);
    }

    /// <summary>Trims the phone and email (email lower case, empty as null); the rule broken, if any.</summary>
    private static UserError? NormalizeContact(UserInput input, out string? phone, out string? email)
    {
        phone = ContactRules.Optional(input.Phone);
        email = ContactRules.Optional(input.Email)?.ToLowerInvariant();
        if (phone is not null && !ContactRules.IsValidPhone(phone)) return UserError.InvalidPhone;
        if (email is not null && !ContactRules.IsValidEmail(email)) return UserError.InvalidEmail;
        return null;
    }

    /// <summary>Every user with their branch, by branch name, then user name. Inactive users too.</summary>
    public async Task<List<User>> GetAllAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Users
            .Include(u => u.Branch)
            .OrderBy(u => u.Branch!.Name).ThenBy(u => u.Name)
            .AsNoTracking()
            .ToListAsync();
    }

    public async Task<UserCreation> CreateAsync(Guid actorUserId, UserInput input, string pin)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AdminGuard.ActiveAdminAsync(db, actorUserId);
        if (actor is null) return new(null, UserError.NotAllowed);

        var name = input.Name.Trim();
        if (await ValidateAsync(db, name, input.BranchId, exceptUserId: null) is { } error) return new(null, error);
        if (NormalizeContact(input, out var phone, out var email) is { } contactError) return new(null, contactError);
        if (!IsValidPin(pin)) return new(null, UserError.InvalidPin);

        var user = new User { Name = name, Role = input.Role, BranchId = input.BranchId, Phone = phone, Email = email, PinHash = PinHasher.Hash(pin) };
        db.Users.Add(user);
        db.AuditLogs.Add(AdminGuard.Audit(actor, input.BranchId, "USER_CREATED", null,
            new { userId = user.Id, name, role = input.Role.ToString(), phone, email }, Now));
        await db.SaveChangesAsync();
        return new(user, null);
    }

    /// <summary>Changes name, role and branch. An Admin cannot change their own role, so there is always at least one Admin.</summary>
    public async Task<UserError?> UpdateAsync(Guid actorUserId, Guid userId, UserInput input)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AdminGuard.ActiveAdminAsync(db, actorUserId);
        if (actor is null) return UserError.NotAllowed;
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId);
        if (user is null) return UserError.UserNotFound;
        if (user.Id == actor.Id && input.Role != user.Role) return UserError.CannotChangeOwnRole;

        var name = input.Name.Trim();
        if (await ValidateAsync(db, name, input.BranchId, exceptUserId: user.Id, checkName: user.IsActive) is { } error) return error;
        if (NormalizeContact(input, out var phone, out var email) is { } contactError) return contactError;

        var before = new { name = user.Name, role = user.Role.ToString(), branchId = user.BranchId, phone = user.Phone, email = user.Email };
        user.Name = name;
        user.Role = input.Role;
        user.BranchId = input.BranchId;
        (user.Phone, user.Email) = (phone, email);
        db.AuditLogs.Add(AdminGuard.Audit(actor, user.BranchId, "USER_UPDATED", before,
            new { name, role = input.Role.ToString(), branchId = input.BranchId, phone, email }, Now));
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Sets a new PIN (the user forgot it) and unlocks the user. The PIN is never written to the audit log.</summary>
    public async Task<UserError?> ResetPinAsync(Guid actorUserId, Guid userId, string pin)
    {
        if (!IsValidPin(pin)) return UserError.InvalidPin;
        return await ChangeAsync(actorUserId, userId, "USER_PIN_RESET", user =>
        {
            user.PinHash = PinHasher.Hash(pin);
            Unlock(user);
        });
    }

    /// <summary>Lifts a lock after too many wrong PINs, before the 5 minutes are up.</summary>
    public Task<UserError?> UnlockAsync(Guid actorUserId, Guid userId) =>
        ChangeAsync(actorUserId, userId, "USER_UNLOCKED", Unlock);

    /// <summary>Inactive users cannot log in and disappear from the login screen. Nobody can deactivate themselves.</summary>
    public async Task<UserError?> SetActiveAsync(Guid actorUserId, Guid userId, bool active)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AdminGuard.ActiveAdminAsync(db, actorUserId);
        if (actor is null) return UserError.NotAllowed;
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId);
        if (user is null) return UserError.UserNotFound;
        if (user.IsActive == active) return null;
        if (!active && user.Id == actor.Id) return UserError.CannotDeactivateSelf;
        if (active && await ValidateAsync(db, user.Name, user.BranchId, exceptUserId: user.Id) is { } error) return error;

        user.IsActive = active;
        if (active) Unlock(user);
        db.AuditLogs.Add(AdminGuard.Audit(actor, user.BranchId, active ? "USER_REACTIVATED" : "USER_DEACTIVATED",
            null, new { userId = user.Id, name = user.Name }, Now));
        await db.SaveChangesAsync();
        return null;
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private async Task<UserError?> ChangeAsync(Guid actorUserId, Guid userId, string action, Action<User> change)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AdminGuard.ActiveAdminAsync(db, actorUserId);
        if (actor is null) return UserError.NotAllowed;
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId);
        if (user is null) return UserError.UserNotFound;
        change(user);

        db.AuditLogs.Add(AdminGuard.Audit(actor, user.BranchId, action, null, new { userId = user.Id, name = user.Name }, Now));
        await db.SaveChangesAsync();
        return null;
    }

    private static void Unlock(User user)
    {
        user.FailedPinAttempts = 0;
        user.LockedUntilUtc = null;
    }

    /// <summary>
    /// A name of 2–60 characters, an active branch, and (for active users) no other active
    /// user with the same name in that branch: the login screen lists names.
    /// </summary>
    private static async Task<UserError?> ValidateAsync(PosDbContext db, string name, Guid branchId, Guid? exceptUserId, bool checkName = true)
    {
        if (name.Length is < 2 or > 60) return UserError.InvalidName;
        if (!await db.Branches.AnyAsync(b => b.Id == branchId && b.IsActive)) return UserError.BranchNotFound;
        if (!checkName) return null;
        var lower = name.ToLower();
        var taken = await db.Users.AnyAsync(u => u.Id != exceptUserId && u.IsActive && u.BranchId == branchId && u.Name.ToLower() == lower);
        return taken ? UserError.DuplicateName : null;
    }
}

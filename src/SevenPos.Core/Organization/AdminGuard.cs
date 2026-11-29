using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;

namespace SevenPos.Core.Organization;

/// <summary>Branches and users are managed by an active Admin only. The role is read from the database, never trusted from the screen.</summary>
internal static class AdminGuard
{
    public static async Task<User?> ActiveAdminAsync(PosDbContext db, Guid userId)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId);
        return user is { IsActive: true, Role: UserRole.Admin } ? user : null;
    }

    public static AuditLog Audit(User actor, Guid branchId, string action, object? oldValue, object? newValue, DateTime now) => new()
    {
        UserId = actor.Id,
        BranchId = branchId,
        Action = action,
        OldValue = oldValue is null ? null : System.Text.Json.JsonSerializer.Serialize(oldValue),
        NewValue = newValue is null ? null : System.Text.Json.JsonSerializer.Serialize(newValue),
        CreatedAtUtc = now,
    };
}

using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;
using SevenPos.Core.Organization;

namespace SevenPos.Core.Catalog;

/// <summary>
/// Who edits the catalog and prices: active Admin and Marketing users (ADR 0017). The role is read from the
/// database, never trusted from the screen.
/// </summary>
internal static class CatalogEditors
{
    public static bool CanEdit([NotNullWhen(true)] User? user) => user is { IsActive: true, Role: UserRole.Admin or UserRole.Marketing };

    public static async Task<User?> ActiveEditorAsync(PosDbContext db, Guid userId)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId);
        return CanEdit(user) ? user : null;
    }
}

using Microsoft.EntityFrameworkCore;

namespace SevenPos.Core.Tests;

/// <summary>Migrations that move existing data: a database stopped at the migration before, filled the old way, then migrated.</summary>
public class MigrationTests
{
    [Fact]
    public async Task BranchServices_EveryBranchKeepsSellingEachActiveServiceFromTheListItHad()   // ADR 0020
    {
        using var database = new TestDatabase("20261215210646_PromotionsAndCoupons");
        var (listA, listB, dryCleaning, ironing, oldLine) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (north, south, newBranch) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await using (var db = database.CreateDbContext())
        {
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO price_lists (id, name, tier, last_modified_utc, sync_status, is_active) VALUES
                    ({listA}, 'Lista A', 'A', now(), 'Pending', true), ({listB}, 'Lista B', 'B', now(), 'Pending', true);
                INSERT INTO service_lines (id, name, sort_order, last_modified_utc, sync_status, is_active) VALUES
                    ({dryCleaning}, 'Tintorería', 1, now(), 'Pending', true), ({ironing}, 'Planchado', 2, now(), 'Pending', true),
                    ({oldLine}, 'General', 0, now(), 'Pending', false);
                INSERT INTO branches (id, name, code, price_list_id, last_modified_utc, sync_status, is_active) VALUES
                    ({north}, 'Norte', 'N1', {listA}, now(), 'Pending', true), ({south}, 'Sur', 'S1', {listB}, now(), 'Pending', true),
                    ({newBranch}, 'Nueva', 'NVA', NULL, now(), 'Pending', true);
                """);
        }

        database.MigrateToLatest();

        await using var after = database.CreateDbContext();
        var services = (await after.BranchServiceLines
                .Select(s => s.Branch!.Name + ": " + s.ServiceLine!.Name + " → " + s.PriceList!.Name + (s.IsActive ? "" : " (inactiva)"))
                .ToListAsync())
            .Order().ToList();
        // The inactive line is not added; a branch without a list gets no services, so it still sells nothing.
        Assert.Equal(["Norte: Planchado → Lista A", "Norte: Tintorería → Lista A", "Sur: Planchado → Lista B", "Sur: Tintorería → Lista B"], services);
    }

    [Fact]
    public async Task PromiseAndKilos_GivesThe72HourStandardToEveryService_And20DaysTo7Plus()
    {
        using var database = new TestDatabase("20261217131535_ConfigCajaTicket");
        await using (var db = database.CreateDbContext())
        {
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO service_lines (id, name, sort_order, last_modified_utc, sync_status, is_active) VALUES
                    ({Guid.NewGuid()}, 'Tintorería', 1, now(), 'Pending', true), ({Guid.NewGuid()}, '7Plus', 2, now(), 'Pending', true);
                """);
        }

        database.MigrateToLatest();

        await using var after = database.CreateDbContext();
        Assert.Equal([3, 20], await after.ServiceLines.OrderBy(l => l.SortOrder).Select(l => l.MaxPromiseDays).ToListAsync());
    }
}

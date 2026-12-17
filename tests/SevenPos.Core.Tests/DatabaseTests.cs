using Microsoft.EntityFrameworkCore;
using Npgsql;
using SevenPos.Core.Data;
using SevenPos.Core.Cash;
using SevenPos.Core.Catalog;
using SevenPos.Core.Common;
using SevenPos.Core.Guests;
using SevenPos.Core.Organization;
using SevenPos.Core.Tickets;

namespace SevenPos.Core.Tests;

/// <summary>Integration tests: the database itself must protect the data.</summary>
public class DatabaseTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly PosDbContext _db;

    public DatabaseTests() => _db = _database.CreateDbContext();

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }

    private Task SeedAsync() => SeedData.LoadAsync(_database, TimeProvider.System);

    [Fact]
    public async Task SeedData_LoadsBranchUsersAndThe2026Catalog_OnlyOnce()
    {
        await SeedAsync();
        await SeedAsync();

        Assert.Equal(1, await _db.Branches.CountAsync());
        Assert.Equal(137, await _db.Products.CountAsync());
        Assert.Equal(137, await _db.PriceListItems.CountAsync());
        var admin = await _db.Users.SingleAsync(u => u.Role == UserRole.Admin);
        Assert.True(PinHasher.Verify("1234", admin.PinHash));
        Assert.False(PinHasher.Verify("0000", admin.PinHash));
        var marketing = await _db.Users.SingleAsync(u => u.Role == UserRole.Marketing);
        Assert.True(PinHasher.Verify("5678", marketing.PinHash));
    }

    [Fact]
    public async Task SeedData_SellsLaundryAt69PerKiloWithAMinimumOf6_And7PlusIsPromisedIn20Days()
    {
        await SeedAsync();

        var laundry = await _db.Products.Include(p => p.ServiceLine).SingleAsync(p => p.MinKilos != null);
        Assert.Equal(("KILO LAVANDERÍA", "Lavandería", 6), (laundry.Name, laundry.ServiceLine!.Name, laundry.MinKilos));
        Assert.Equal(69, (await _db.PriceListItems.SingleAsync(i => i.ProductId == laundry.Id)).Price);
        Assert.Equal([("7PLUS", 20)], (await _db.ServiceLines.Where(l => l.MaxPromiseDays != 3).ToListAsync()).Select(l => (l.Name, l.MaxPromiseDays)));
    }

    [Fact]
    public async Task SeedData_AddsASampleDollar_OnlyOnce()
    {
        await SeedAsync();
        await SeedAsync();

        var usd = await _db.Currencies.SingleAsync();
        Assert.Equal(("USD", true), (usd.Code, usd.IsActive));
        Assert.True(usd.Rate > 0);
    }

    [Fact]
    public async Task SeedData_TheBranchSellsEveryServiceFromListA()
    {
        await SeedAsync();

        Assert.Equal(await ActiveServicesFromListAAsync(), await DemoBranchServicesAsync(_db));
    }

    [Fact]
    public async Task SeedData_RetiresTheFirstSampleCatalog_FromAnOlderDatabase()
    {
        // An older version had the first sample catalog (moved to the "General" line by the migration).
        var branch = new Branch { Name = "Sucursal Demo", Code = "DEMO" };
        var category = new Category { Name = "Camisas" };
        var line = new ServiceLine { Name = "General" };
        var oldList = new PriceList { Name = "Lista General" };
        _db.AddRange(branch, category, line, oldList);
        _db.Products.Add(new Product { ServiceLineId = line.Id, Name = "Camisa de vestir", BasePrice = 50, CategoryId = category.Id });
        branch.Services = [new BranchServiceLine { ServiceLineId = line.Id, PriceListId = oldList.Id }];
        await _db.SaveChangesAsync();

        await SeedAsync();

        await using var db = _database.CreateDbContext();
        Assert.False((await db.Products.SingleAsync(p => p.Name == "Camisa de vestir")).IsActive);
        Assert.False((await db.ServiceLines.SingleAsync(l => l.Name == "General")).IsActive);
        Assert.False((await db.PriceLists.SingleAsync(l => l.Name == "Lista General")).IsActive);
        // Its old service and list are gone; it sells every active service from list A.
        Assert.Equal(await ActiveServicesFromListAAsync(), await DemoBranchServicesAsync(db));
        Assert.Equal(137, await db.Products.CountAsync(p => p.IsActive));
    }

    [Fact]
    public async Task Saving_MarksRecordAsPendingSync()
    {
        var guest = new Guest { Phone = "5512345678", FullName = "Prueba", SyncStatus = SyncStatus.Synced };
        _db.Guests.Add(guest);
        await _db.SaveChangesAsync();
        Assert.Equal(SyncStatus.Pending, guest.SyncStatus);
    }

    [Fact]
    public async Task GuestPhone_IsUnique()
    {
        _db.Guests.Add(new Guest { Phone = "5500000000", FullName = "A" });
        _db.Guests.Add(new Guest { Phone = "5500000000", FullName = "B" });
        await Assert.ThrowsAsync<DbUpdateException>(() => _db.SaveChangesAsync());
    }

    [Fact]
    public async Task Ticket_WithBranchThatDoesNotExist_IsRejected()
    {
        await SeedAsync();
        var guest = new Guest { Phone = "5511111111", FullName = "Cliente" };
        _db.Guests.Add(guest);
        _db.Tickets.Add(new Ticket
        {
            Folio = 1, PublicOrderId = "X1", GuestId = guest.Id,
            BranchId = Guid.NewGuid(),                     // no such branch
            CashierId = (await _db.Users.FirstAsync()).Id,
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => _db.SaveChangesAsync());
    }

    [Fact]
    public async Task Branch_WithUsers_CannotBeDeleted()
    {
        await SeedAsync();

        // Forget everything EF has in memory (the seeded users), so EF sends the
        // DELETE and it is PostgreSQL itself that has to refuse it.
        _db.ChangeTracker.Clear();
        _db.Branches.Remove(await _db.Branches.FirstAsync());

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => _db.SaveChangesAsync());
        var postgresError = Assert.IsType<PostgresException>(error.InnerException);
        // PostgreSQL 18 reports ON DELETE RESTRICT as 23001; older versions as 23503.
        Assert.Contains(postgresError.SqlState, new[] { PostgresErrorCodes.RestrictViolation, PostgresErrorCodes.ForeignKeyViolation });
    }

    [Fact]
    public async Task Branch_CannotHaveTwoOpenShifts_ButCanHaveManyClosedOnes()
    {
        await SeedAsync();
        var user = await _db.Users.FirstAsync(u => u.Role == UserRole.Admin);
        Shift NewShift(DateTime? closedAtUtc) => new() { BranchId = user.BranchId, UserId = user.Id, ClosedAtUtc = closedAtUtc };

        _db.Shifts.AddRange(NewShift(DateTime.UtcNow), NewShift(DateTime.UtcNow), NewShift(null));
        await _db.SaveChangesAsync();

        _db.Shifts.Add(NewShift(null));
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => _db.SaveChangesAsync());
        var postgresError = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgresError.SqlState); // 23505
        Assert.Equal("ix_shifts_open_per_branch", postgresError.ConstraintName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-50)]
    public async Task Payment_MustBePositive(decimal amount)
    {
        await SeedAsync();
        var user = await _db.Users.FirstAsync(u => u.Role == UserRole.Admin);
        var guest = new Guest { Phone = "5522222222", FullName = "Cliente" };
        var shift = new Shift { BranchId = user.BranchId, UserId = user.Id };
        var ticket = new Ticket { Folio = 1, PublicOrderId = "P1", GuestId = guest.Id, BranchId = user.BranchId, CashierId = user.Id };
        _db.AddRange(guest, shift, ticket);
        _db.Payments.Add(new Payment { TicketId = ticket.Id, ShiftId = shift.Id, UserId = user.Id, Amount = amount });

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => _db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.CheckViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState); // 23514
    }

    [Fact]
    public async Task Money_KeepsExactCents()
    {
        await SeedAsync();
        var product = await _db.Products.FirstAsync();
        product.BasePrice = 0.1m + 0.2m;
        await _db.SaveChangesAsync();

        _db.ChangeTracker.Clear();
        Assert.Equal(0.30m, (await _db.Products.FindAsync(product.Id))!.BasePrice);
    }

    /// <summary>"Tintorería → Lista A" for each active service line, by name.</summary>
    private async Task<List<string>> ActiveServicesFromListAAsync()
    {
        await using var db = _database.CreateDbContext();
        return (await db.ServiceLines.Where(l => l.IsActive).Select(l => l.Name).ToListAsync()).Order().Select(n => $"{n} → Lista A").ToList();
    }

    private static async Task<List<string>> DemoBranchServicesAsync(PosDbContext db) =>
        (await db.BranchServiceLines.Where(s => s.IsActive).Select(s => s.ServiceLine!.Name + " → " + s.PriceList!.Name).ToListAsync()).Order().ToList();
}

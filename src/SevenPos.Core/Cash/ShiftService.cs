using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SevenPos.Core.Data;

namespace SevenPos.Core.Cash;

public enum ShiftError { NotAllowed, InvalidAmount, ShiftAlreadyOpen, NoOpenShift, ReasonRequired, NotEnoughCash, InvalidCount, CountRequired }

public record ShiftResult(Shift? Shift, ShiftError? Error)
{
    public bool Succeeded => Shift is not null;
}

public record WithdrawalResult(CashWithdrawal? Withdrawal, ShiftError? Error)
{
    public bool Succeeded => Withdrawal is not null;
}

public record DepositResult(Deposit? Deposit, ShiftError? Error)
{
    public bool Succeeded => Deposit is not null;
}

/// <summary>A deposit to make: bills for cash, card lines for a card batch. Observations are optional.</summary>
public record NewDeposit(
    DepositKind Kind, IReadOnlyList<BillCount>? Bills = null, IReadOnlyList<CardCount>? Cards = null, string? Observations = null);

public record DepositLine(
    DepositKind Kind, decimal Amount, string? Observations, string MadeBy, DateTime CreatedAtUtc,
    IReadOnlyList<BillCount> Bills, IReadOnlyList<CardCount> Cards);

/// <summary>A payment taken in the shift, with its ticket and guest. CashReceived and Change only for cash.</summary>
public record ShiftPaymentLine(
    DateTime PaidAtUtc, Guid TicketId, int Folio, string PublicOrderId, string GuestName, decimal Amount,
    PaymentMethod Method, PaymentType Type, CardType? CardType, CardBrand? CardBrand,
    decimal? CashReceived, decimal Change, IReadOnlyList<BillCount> ReceivedBills);

public record WithdrawalLine(decimal Amount, string Reason, string TakenBy, DateTime CreatedAtUtc);

/// <summary>Card payments of a shift by type and brand. Both are null for card payments recorded before they were asked.</summary>
public record CardLine(CardType? Type, CardBrand? Brand, decimal Total);

/// <summary>
/// The numbers of a shift, always computed from its rows (ADR 0007).
/// ExpectedCash = opening cash + cash payments − withdrawals − cash deposits.
/// ExpectedCard = card payments − card deposits.
/// Receivables are computed as of the close (or now while the shift is open).
/// </summary>
public record ShiftSummary(
    Shift Shift,
    string BranchName,
    string OpenedBy,
    string? ClosedBy,
    IReadOnlyList<WithdrawalLine> Withdrawals,
    IReadOnlyDictionary<PaymentMethod, decimal> PaymentsByMethod,
    IReadOnlyDictionary<PaymentType, decimal> PaymentsByType,
    IReadOnlyList<CardLine> Cards,
    decimal CashPayments,
    decimal WithdrawalsTotal,
    decimal ExpectedCash,
    ShiftReceivables Receivables,
    IReadOnlyList<DepositLine> Deposits,
    decimal CashDeposits,
    decimal CardPayments,
    decimal CardDeposits,
    decimal ExpectedCard,
    IReadOnlyList<ShiftPaymentLine> PaymentLines);

public record ShiftCloseResult(ShiftSummary? Summary, ShiftError? Error)
{
    public bool Succeeded => Summary is not null;
}

/// <summary>Opening, cash withdrawals and closing (Corte Z) of a branch's cash drawer. Rules: docs/features/shifts.md.</summary>
public class ShiftService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    /// <summary>The branch's open shift with its withdrawals (oldest first), or null.</summary>
    public async Task<Shift?> GetOpenShiftAsync(Guid branchId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Shifts
            .Include(s => s.Withdrawals.OrderBy(w => w.CreatedAtUtc))
            .AsNoTracking()
            .SingleOrDefaultAsync(s => s.BranchId == branchId && s.ClosedAtUtc == null);
    }

    /// <summary>
    /// Opens a shift on the user's branch. A branch has one cash drawer, so it can have
    /// only one open shift; the database enforces it (ix_shifts_open_per_branch).
    /// </summary>
    public async Task<ShiftResult> OpenAsync(Guid actorUserId, decimal openingCash)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AllowedUserAsync(db, actorUserId);
        if (actor is null) return new(null, ShiftError.NotAllowed);
        if (openingCash < 0) return new(null, ShiftError.InvalidAmount);
        if (await db.Shifts.AnyAsync(s => s.BranchId == actor.BranchId && s.ClosedAtUtc == null))
            return new(null, ShiftError.ShiftAlreadyOpen);

        var now = clock.GetUtcNow().UtcDateTime;
        var shift = new Shift { BranchId = actor.BranchId, UserId = actor.Id, OpeningCash = openingCash, OpenedAtUtc = now };
        db.Shifts.Add(shift);
        db.AuditLogs.Add(Audit(actor, "SHIFT_OPENED", new { openingCash }, now));
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another terminal opened the drawer between our check and our insert.
            return new(null, ShiftError.ShiftAlreadyOpen);
        }
        return new(shift, null);
    }

    /// <summary>
    /// Takes cash out of the drawer of the user's branch (supplier, expenses, pickups).
    /// It can never be more than the cash the drawer should have.
    /// </summary>
    public async Task<WithdrawalResult> WithdrawAsync(Guid actorUserId, decimal amount, string reason)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AllowedUserAsync(db, actorUserId);
        if (actor is null) return new(null, ShiftError.NotAllowed);
        if (amount <= 0) return new(null, ShiftError.InvalidAmount);
        reason = reason.Trim();
        if (reason.Length == 0) return new(null, ShiftError.ReasonRequired);

        await using var transaction = await db.Database.BeginTransactionAsync();
        var shift = await LockOpenShiftAsync(db, actor.BranchId);
        if (shift is null) return new(null, ShiftError.NoOpenShift);
        if (amount > await ExpectedCashAsync(db, shift)) return new(null, ShiftError.NotEnoughCash);

        var now = clock.GetUtcNow().UtcDateTime;
        var withdrawal = new CashWithdrawal { ShiftId = shift.Id, UserId = actor.Id, Amount = amount, Reason = reason, CreatedAtUtc = now };
        db.CashWithdrawals.Add(withdrawal);
        db.AuditLogs.Add(Audit(actor, "CASH_WITHDRAWN", new { shiftId = shift.Id, amount, reason }, now));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return new(withdrawal, null);
    }

    /// <summary>
    /// Saves the cash count by bill and coin on the open shift (Conteo físico). It replaces the previous one;
    /// the close uses the last one saved.
    /// </summary>
    public async Task<ShiftError?> SaveCashCountAsync(Guid actorUserId, IReadOnlyList<BillCount> bills)
    {
        if (!Denominations.IsValid(bills)) return await AllowedOrAsync(actorUserId, ShiftError.InvalidCount);
        return await SaveCountAsync(actorUserId, "CASH_COUNT_SAVED", shift =>
        {
            shift.CashCount = Denominations.Clean(bills);
            shift.CashCountedAtUtc = clock.GetUtcNow().UtcDateTime;
            return new { shiftId = shift.Id, total = Denominations.Total(shift.CashCount) };
        });
    }

    /// <summary>Saves the terminal count by card type and brand on the open shift (Conteo de terminal).</summary>
    public async Task<ShiftError?> SaveCardCountAsync(Guid actorUserId, IReadOnlyList<CardCount> cards)
    {
        if (!CardCount.IsValid(cards)) return await AllowedOrAsync(actorUserId, ShiftError.InvalidCount);
        return await SaveCountAsync(actorUserId, "CARD_COUNT_SAVED", shift =>
        {
            shift.CardCount = CardCount.Clean(cards);
            shift.CardCountedAtUtc = clock.GetUtcNow().UtcDateTime;
            return new { shiftId = shift.Id, total = shift.CardCount.Sum(c => c.Amount) };
        });
    }

    private async Task<ShiftError?> SaveCountAsync(Guid actorUserId, string action, Func<Shift, object> apply)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AllowedUserAsync(db, actorUserId);
        if (actor is null) return ShiftError.NotAllowed;

        await using var transaction = await db.Database.BeginTransactionAsync();
        var shift = await LockOpenShiftAsync(db, actor.BranchId);
        if (shift is null) return ShiftError.NoOpenShift;
        var audited = apply(shift);
        db.AuditLogs.Add(Audit(actor, action, audited, clock.GetUtcNow().UtcDateTime));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return null;
    }

    /// <summary>
    /// Records a deposit on the open shift. Cash: the bills taken to the bank, never more than the drawer should
    /// have. Card: the terminal's batch by type and brand. Either way the total must be more than $0.
    /// </summary>
    public async Task<DepositResult> DepositAsync(Guid actorUserId, NewDeposit input)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AllowedUserAsync(db, actorUserId);
        if (actor is null) return new(null, ShiftError.NotAllowed);

        var bills = input.Kind == DepositKind.Cash ? input.Bills ?? [] : [];
        var cards = input.Kind == DepositKind.Card ? input.Cards ?? [] : [];
        if (!Denominations.IsValid(bills) || !CardCount.IsValid(cards)) return new(null, ShiftError.InvalidCount);
        var amount = input.Kind == DepositKind.Cash ? Denominations.Total(bills) : cards.Sum(c => c.Amount);
        if (amount <= 0) return new(null, ShiftError.InvalidAmount);

        await using var transaction = await db.Database.BeginTransactionAsync();
        var shift = await LockOpenShiftAsync(db, actor.BranchId);
        if (shift is null) return new(null, ShiftError.NoOpenShift);
        if (input.Kind == DepositKind.Cash && amount > await ExpectedCashAsync(db, shift)) return new(null, ShiftError.NotEnoughCash);

        var now = clock.GetUtcNow().UtcDateTime;
        var observations = input.Observations?.Trim();
        var deposit = new Deposit
        {
            ShiftId = shift.Id, UserId = actor.Id, Kind = input.Kind, Amount = amount,
            Observations = string.IsNullOrEmpty(observations) ? null : observations, CreatedAtUtc = now,
            Bills = Denominations.Clean(bills), Cards = CardCount.Clean(cards),
        };
        db.Deposits.Add(deposit);
        db.AuditLogs.Add(Audit(actor, "DEPOSIT_MADE", new { shiftId = shift.Id, kind = input.Kind.ToString(), amount }, now));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return new(deposit, null);
    }

    /// <summary>
    /// Closes the branch's open shift (Corte Z) with the last saved counts: the cash count is required,
    /// a missing card count is $0. Stores the counted amounts and the differences.
    /// </summary>
    public async Task<ShiftCloseResult> CloseAsync(Guid actorUserId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AllowedUserAsync(db, actorUserId);
        if (actor is null) return new(null, ShiftError.NotAllowed);

        await using var transaction = await db.Database.BeginTransactionAsync();
        var shift = await LockOpenShiftAsync(db, actor.BranchId);
        if (shift is null) return new(null, ShiftError.NoOpenShift);
        if (shift.CashCountedAtUtc is null) return new(null, ShiftError.CountRequired);

        var expected = await ExpectedCashAsync(db, shift);
        var expectedCard = await ExpectedCardAsync(db, shift);
        var counted = Denominations.Total(shift.CashCount);
        var countedCard = shift.CardCount.Sum(c => c.Amount);
        var now = clock.GetUtcNow().UtcDateTime;
        shift.ClosedAtUtc = now;
        shift.ClosedByUserId = actor.Id;
        shift.CountedCash = counted;
        shift.CashDifference = counted - expected;
        shift.CountedCard = countedCard;
        shift.CardDifference = countedCard - expectedCard;
        db.AuditLogs.Add(Audit(actor, "SHIFT_CLOSED", new
        {
            shiftId = shift.Id, expected, counted, difference = shift.CashDifference,
            expectedCard, countedCard, cardDifference = shift.CardDifference,
        }, now));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new(await GetSummaryAsync(shift.Id), null);
    }

    public async Task<ShiftSummary?> GetSummaryAsync(Guid shiftId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var shift = await db.Shifts.AsNoTracking().SingleOrDefaultAsync(s => s.Id == shiftId);
        if (shift is null) return null;

        var withdrawals = await db.CashWithdrawals
            .Where(w => w.ShiftId == shiftId)
            .OrderBy(w => w.CreatedAtUtc)
            .AsNoTracking()
            .ToListAsync();
        var userIds = withdrawals.Select(w => w.UserId).Append(shift.UserId).Append(shift.ClosedByUserId ?? shift.UserId).Distinct().ToList();
        var names = await db.Users.Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name);
        var byMethod = await db.Payments
            .Where(p => p.ShiftId == shiftId && p.IsActive)
            .GroupBy(p => p.Method)
            .Select(g => new { Method = g.Key, Total = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.Method, x => x.Total);
        var byType = await db.Payments
            .Where(p => p.ShiftId == shiftId && p.IsActive)
            .GroupBy(p => p.Type)
            .Select(g => new { Type = g.Key, Total = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.Type, x => x.Total);
        var cards = await db.Payments
            .Where(p => p.ShiftId == shiftId && p.IsActive && p.Method == PaymentMethod.Card)
            .GroupBy(p => new { p.CardType, p.CardBrand })
            .Select(g => new CardLine(g.Key.CardType, g.Key.CardBrand, g.Sum(p => p.Amount)))
            .ToListAsync();

        var deposits = await db.Deposits
            .Where(d => d.ShiftId == shiftId && d.IsActive)
            .OrderByDescending(d => d.CreatedAtUtc)
            .AsNoTracking()
            .ToListAsync();
        var depositors = deposits.Select(d => d.UserId).Where(id => !names.ContainsKey(id)).Distinct().ToList();
        foreach (var user in await db.Users.Where(u => depositors.Contains(u.Id)).ToListAsync()) names[user.Id] = user.Name;
        var paymentLines = await db.Payments
            .Where(p => p.ShiftId == shiftId && p.IsActive)
            .Join(db.Tickets, p => p.TicketId, t => t.Id, (p, t) => new { Payment = p, t.Folio, t.PublicOrderId, Guest = t.Guest!.FullName })
            .OrderByDescending(x => x.Payment.PaidAtUtc)
            .AsNoTracking()
            .ToListAsync();

        var cash = byMethod.GetValueOrDefault(PaymentMethod.Cash);
        var card = byMethod.GetValueOrDefault(PaymentMethod.Card);
        var withdrawn = withdrawals.Sum(w => w.Amount);
        var cashDeposits = deposits.Where(d => d.Kind == DepositKind.Cash).Sum(d => d.Amount);
        var cardDeposits = deposits.Where(d => d.Kind == DepositKind.Card).Sum(d => d.Amount);
        var receivables = await ReceivablesService.ForShiftAsync(db, shift, shift.ClosedAtUtc ?? clock.GetUtcNow().UtcDateTime);
        var branchName = await db.Branches.Where(b => b.Id == shift.BranchId).Select(b => b.Name).SingleAsync();
        return new ShiftSummary(
            shift,
            branchName,
            names[shift.UserId],
            shift.ClosedByUserId is { } closedBy ? names[closedBy] : null,
            withdrawals.Select(w => new WithdrawalLine(w.Amount, w.Reason, names[w.UserId], w.CreatedAtUtc)).ToList(),
            byMethod,
            byType,
            cards.OrderBy(c => c.Type).ThenBy(c => c.Brand).ToList(),
            cash,
            withdrawn,
            shift.OpeningCash + cash - withdrawn - cashDeposits,
            receivables,
            deposits.Select(d => new DepositLine(d.Kind, d.Amount, d.Observations, names[d.UserId], d.CreatedAtUtc, d.Bills, d.Cards)).ToList(),
            cashDeposits,
            card,
            cardDeposits,
            card - cardDeposits,
            paymentLines.Select(x => new ShiftPaymentLine(
                x.Payment.PaidAtUtc, x.Payment.TicketId, x.Folio, x.PublicOrderId, x.Guest, x.Payment.Amount,
                x.Payment.Method, x.Payment.Type, x.Payment.CardType, x.Payment.CardBrand,
                x.Payment.CashReceived, x.Payment.Change, x.Payment.ReceivedBills)).ToList());
    }

    /// <summary>Branch staff only: Marketing does not run the cash drawer. The role is read from the database.</summary>
    private static async Task<User?> AllowedUserAsync(PosDbContext db, Guid userId)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId);
        return user is { IsActive: true } && user.Role != UserRole.Marketing ? user : null;
    }

    /// <summary>
    /// Reads the branch's open shift and locks its row until the transaction ends
    /// (SELECT … FOR UPDATE). Two withdrawals, or a withdrawal and the close, on the same
    /// drawer then run one after the other, so the cash check always sees the latest rows.
    /// </summary>
    private static Task<Shift?> LockOpenShiftAsync(PosDbContext db, Guid branchId) =>
        db.Shifts
            .FromSql($"SELECT * FROM shifts WHERE branch_id = {branchId} AND closed_at_utc IS NULL FOR UPDATE")
            .SingleOrDefaultAsync();

    private static async Task<decimal> ExpectedCashAsync(PosDbContext db, Shift shift)
    {
        var cash = await db.Payments
            .Where(p => p.ShiftId == shift.Id && p.IsActive && p.Method == PaymentMethod.Cash)
            .SumAsync(p => p.Amount);
        var withdrawn = await db.CashWithdrawals.Where(w => w.ShiftId == shift.Id).SumAsync(w => w.Amount);
        var deposited = await db.Deposits
            .Where(d => d.ShiftId == shift.Id && d.IsActive && d.Kind == DepositKind.Cash)
            .SumAsync(d => d.Amount);
        return shift.OpeningCash + cash - withdrawn - deposited;
    }

    private static async Task<decimal> ExpectedCardAsync(PosDbContext db, Shift shift)
    {
        var card = await db.Payments
            .Where(p => p.ShiftId == shift.Id && p.IsActive && p.Method == PaymentMethod.Card)
            .SumAsync(p => p.Amount);
        var deposited = await db.Deposits
            .Where(d => d.ShiftId == shift.Id && d.IsActive && d.Kind == DepositKind.Card)
            .SumAsync(d => d.Amount);
        return card - deposited;
    }

    /// <summary>NotAllowed when the user can't run the drawer; otherwise the given error.</summary>
    private async Task<ShiftError> AllowedOrAsync(Guid actorUserId, ShiftError error)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await AllowedUserAsync(db, actorUserId) is null ? ShiftError.NotAllowed : error;
    }

    private static AuditLog Audit(User actor, string action, object newValue, DateTime now) => new()
    {
        UserId = actor.Id,
        BranchId = actor.BranchId,
        Action = action,
        NewValue = JsonSerializer.Serialize(newValue),
        CreatedAtUtc = now,
    };
}

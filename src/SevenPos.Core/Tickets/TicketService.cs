using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SevenPos.Core.Data;

namespace SevenPos.Core.Tickets;

/// <summary>One physical garment the cashier received, with the extras the customer chose; one load with its weight if it is sold by the kilo.</summary>
public record NewGarment(Guid ProductId, IReadOnlyCollection<Guid> ModifierIds, decimal? WeightKg = null);

/// <summary>A ticket to create. Without an advance the customer pays everything later; without a promised time it gets the suggested one.</summary>
public record NewTicket(Guid CashierId, Guid GuestId, IReadOnlyList<NewGarment> Garments, NewPayment? Advance = null, string? CouponCode = null,
    IReadOnlyList<Guid>? PromotionIds = null, DateTime? PromisedAtUtc = null);

public enum TicketError
{
    NotAllowed, GuestNotFound, NoGarments, ProductNotAvailable, ModifierNotAllowed, MoreThanOneOptionPerGroup,
    InvalidPayment, PaymentMethodNotAccepted, CardDetailsRequired, InvalidCashReceived, PaymentExceedsTotal, NoOpenShift,
    CouponNotValid, PromotionNotValid, InvalidWeight, InvalidPromise,
}

/// <summary>One row of the Tickets list.</summary>
public record TicketRow(
    Guid Id, int Folio, string PublicOrderId, DateTime CreatedAtUtc, string GuestName,
    int Garments, decimal Total, decimal BalanceDue, TicketStatus Status, int GarmentsReady = 0, DateTime? PromisedAtUtc = null);

public enum BalanceFilter { All, Owing, Paid }

/// <summary>
/// What the Tickets page searches by. Every field is optional. ToUtc is exclusive (the start of the next day).
/// Number matches the folio or part of the order number; Guest matches part of the name or of the phone.
/// Owing and Paid leave out cancelled tickets.
/// </summary>
public record TicketFilter(
    DateTime? FromUtc = null, DateTime? ToUtc = null, string? Number = null, string? Guest = null,
    TicketStatus? Status = null, BalanceFilter Balance = BalanceFilter.All);

/// <summary>
/// One page of the branch's tickets, newest first (<see cref="Paging"/>; Total counts every row, cancelled included),
/// and the totals of all of them, leaving out cancelled tickets.
/// </summary>
public record TicketList(IReadOnlyList<TicketRow> Rows, int Total, int Page, int Tickets, decimal Sales, decimal Pending, int Garments);

/// <summary>
/// One page of the branch's tickets ready to hand over, newest first (Total counts them all), and the cards of all of them:
/// how many, how many still owe money, how many are ready, and their garments.
/// </summary>
public record DeliveryList(IReadOnlyList<TicketRow> Rows, int Total, int Page, int ToDeliver, int WithBalance, int Paid, int Garments);

/// <summary>The new ticket, or why not; for a refused coupon or selected promotion, the issue (and which promotion).</summary>
public record TicketCreation(Ticket? Ticket, TicketError? Error, DiscountIssue? Issue = null, Guid? PromotionId = null)
{
    public bool Succeeded => Ticket is not null;
}

/// <summary>Ticket capture at the counter. Rules: docs/features/ticket-wizard.md.</summary>
public class TicketService(IDbContextFactory<PosDbContext> dbFactory, PriceListService prices, TimeProvider clock)
{
    /// <summary>No 0/O, 1/I/L: the customer reads this code aloud or types it.</summary>
    private const string PublicOrderAlphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
    private const int PublicOrderLength = 8;

    /// <summary>
    /// How many times to retry when another terminal took the same folio (or, very rarely,
    /// the same public order ID) between our read and our insert.
    /// </summary>
    private const int MaxAttempts = 10;

    /// <summary>
    /// Creates a ticket with one row per garment. Prices always come from the branch's
    /// price list at this moment, never from the screen (ADR 0011), and are frozen on
    /// the garment rows.
    /// </summary>
    public async Task<TicketCreation> CreateAsync(NewTicket request)
    {
        TicketCreation? result = null;

        for (var attempt = 1; result is null; attempt++)
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            try
            {
                result = await TryCreateAsync(db, request);
            }
            catch (DbUpdateException e) when (
                e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } && attempt < MaxAttempts)
            {
                // Someone else got this folio first. Start over with a fresh context and the next folio.
            }
        }

        return result;
    }

    private async Task<TicketCreation> TryCreateAsync(PosDbContext db, NewTicket request)
    {
        var cashier = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == request.CashierId);
        if (cashier is not { IsActive: true } || cashier.Role == UserRole.Marketing) return new(null, TicketError.NotAllowed);
        if (request.Garments.Count == 0) return new(null, TicketError.NoGarments);

        var guest = await db.Guests.SingleOrDefaultAsync(g => g.Id == request.GuestId && g.IsActive);
        if (guest is null) return new(null, TicketError.GuestNotFound);

        var catalog = (await prices.GetBranchCatalogAsync(cashier.BranchId)).ToDictionary(e => e.Product.Id);
        var priced = new List<(CatalogEntry Entry, decimal? WeightKg, PriceResult Price)>();
        var promised = new List<PromisedGarment>();
        foreach (var requested in request.Garments)
        {
            if (!catalog.TryGetValue(requested.ProductId, out var entry)) return new(null, TicketError.ProductNotAvailable);
            if (!KiloPricing.IsValidWeight(entry.Product, requested.WeightKg)) return new(null, TicketError.InvalidWeight);

            var offered = entry.Product.Modifiers.ToDictionary(pm => pm.ModifierId, pm => pm.Modifier!);
            var chosen = new List<Modifier>();
            foreach (var modifierId in requested.ModifierIds.Distinct())
            {
                if (!offered.TryGetValue(modifierId, out var modifier)) return new(null, TicketError.ModifierNotAllowed);
                chosen.Add(modifier);
            }
            // Each group is one question (Tamaño, Almidón…): at most one answer.
            if (chosen.GroupBy(m => m.ModifierGroupId).Any(g => g.Count() > 1)) return new(null, TicketError.MoreThanOneOptionPerGroup);
            var basePrice = KiloPricing.BasePrice(entry.Product, entry.Price, requested.WeightKg);
            priced.Add((entry, requested.WeightKg, PriceCalculator.Calculate(basePrice, chosen)));
            promised.Add(PromisedGarment.Of(entry.Product, chosen));
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var promise = DeliveryPromise.For(now, promised);
        var promisedAt = request.PromisedAtUtc ?? promise.SuggestedUtc;
        if (!promise.SlotsUtc.Contains(promisedAt)) return new(null, TicketError.InvalidPromise);

        if (request.Advance is { } advance)
        {
            switch (PaymentService.Check(advance))
            {
                case PaymentError.InvalidAmount: return new(null, TicketError.InvalidPayment);
                case PaymentError.MethodNotAccepted: return new(null, TicketError.PaymentMethodNotAccepted);
                case PaymentError.CardDetailsRequired: return new(null, TicketError.CardDetailsRequired);
                case PaymentError.InvalidCashReceived: return new(null, TicketError.InvalidCashReceived);
            }
        }

        // One transaction: the ticket, its advance, the shift lock (see PaymentService.LockOpenShiftAsync)
        // and the customer and coupon locks (see PromotionService.EvaluateAsync).
        await using var transaction = await db.Database.BeginTransactionAsync();

        // Discounts are evaluated again here, from the promotions the cashier selected and the coupon,
        // never taken from the screen (ADR 0019).
        var subtotal = priced.Sum(g => g.Price.Total);
        var evaluation = await PromotionService.EvaluateAsync(db, cashier.BranchId, guest.Id,
            priced.Select((g, index) => new PricedGarment(index, g.Entry.Product.Id, g.Entry.Product.ServiceLineId, g.Price.Total)).ToList(),
            request.PromotionIds ?? [], request.CouponCode, now, lockRows: true);
        if (evaluation.PromotionIssue is { } promotionIssue)
            return new(null, TicketError.PromotionNotValid, promotionIssue, evaluation.PromotionId);
        if (evaluation.CouponIssue is { } couponIssue) return new(null, TicketError.CouponNotValid, couponIssue);
        var (discounts, coupon) = (evaluation.Discounts, evaluation.Coupon);
        var discount = discounts.Sum(d => d.Amount);

        if (request.Advance is { Amount: var amount } && amount > subtotal - discount) return new(null, TicketError.PaymentExceedsTotal);

        var shift = await PaymentService.LockOpenShiftAsync(db, cashier.BranchId);
        if (request.Advance is not null && shift is null) return new(null, TicketError.NoOpenShift);

        var branchCode = await db.Branches.Where(b => b.Id == cashier.BranchId).Select(b => b.Code).SingleAsync();
        var folio = (await db.Tickets.Where(t => t.BranchId == cashier.BranchId).MaxAsync(t => (int?)t.Folio) ?? 0) + 1;

        var ticket = new Ticket
        {
            Folio = folio,
            PublicOrderId = RandomNumberGenerator.GetString(PublicOrderAlphabet, PublicOrderLength),
            BranchId = cashier.BranchId,
            GuestId = guest.Id,
            CashierId = cashier.Id,
            // The shift whose drawer is open when the ticket is created; none if the drawer is closed and nothing is paid.
            ShiftId = shift?.Id,
            CreatedAtUtc = now,
            PromisedAtUtc = promisedAt,
            Garments = priced.Select((g, index) => new Garment
            {
                Code = GarmentCode(branchCode, BusinessTime.LocalDate(now), folio, index + 1),
                ProductId = g.Entry.Product.Id,
                ListPrice = g.Entry.Price,
                PriceCharged = g.Price.Total,
                WeightKg = g.WeightKg,
                ChargedKilos = KiloPricing.ChargedKilos(g.Entry.Product, g.WeightKg),
                Modifiers = g.Price.Charges
                    .Select(c => new GarmentModifier { ModifierId = c.Modifier.Id, ChargeApplied = c.Amount })
                    .ToList(),
            }).ToList(),
        };
        ticket.DiscountLines = discounts.Select(d => new TicketDiscount
        {
            TicketId = ticket.Id,
            PromotionId = d.Promotion.Id,
            CouponId = d.Promotion.Id == coupon?.PromotionId ? coupon.Id : null,
            Description = d.Promotion.Name,
            Amount = d.Amount,
        }).ToList();
        ticket.Subtotal = subtotal;
        ticket.Discounts = discount;
        ticket.Total = ticket.Subtotal - ticket.Discounts;
        ticket.BalanceDue = ticket.Total;

        db.Tickets.Add(ticket);
        if (request.Advance is { } paid)
            PaymentService.Record(db, ticket, shift!.Id, cashier, paid, PaymentType.Advance, now);
        guest.LastVisitUtc = now;
        db.AuditLogs.Add(new AuditLog
        {
            UserId = cashier.Id,
            BranchId = cashier.BranchId,
            Action = "TICKET_CREATED",
            NewValue = JsonSerializer.Serialize(new
            {
                ticketId = ticket.Id, folio, subtotal = ticket.Subtotal, discounts = ticket.Discounts, total = ticket.Total,
                garments = ticket.Garments.Count, promisedAtUtc = promisedAt,
                promotions = ticket.DiscountLines.Select(d => new { promotionId = d.PromotionId, couponId = d.CouponId, amount = d.Amount }),
            }),
            CreatedAtUtc = now,
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return new(ticket, null);
    }

    /// <summary>The ticket with its guest, its payments (oldest first), its discounts, and its garments in label order with their products and extras.</summary>
    public async Task<Ticket?> GetAsync(Guid ticketId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var ticket = await db.Tickets
            .Include(t => t.Guest)
            .Include(t => t.Payments.OrderBy(p => p.PaidAtUtc))
            .Include(t => t.DiscountLines).ThenInclude(d => d.Coupon)
            .Include(t => t.DiscountLines).ThenInclude(d => d.Promotion)
            .Include(t => t.Garments).ThenInclude(g => g.Product).ThenInclude(p => p!.ServiceLine)
            .Include(t => t.Garments).ThenInclude(g => g.Modifiers).ThenInclude(m => m.Modifier).ThenInclude(m => m!.Group)
            .AsNoTracking()
            .AsSplitQuery()
            .SingleOrDefaultAsync(t => t.Id == ticketId);
        if (ticket is null) return null;

        ticket.Garments = ticket.Garments.OrderBy(g => g.Code).ToList();
        // In the order they were applied, so each line reads as taken from what the previous ones left.
        ticket.DiscountLines = ticket.DiscountLines.OrderBy(d => PromotionCalculator.Tier(d.Promotion!)).ThenBy(d => d.Description).ToList();
        foreach (var garment in ticket.Garments)
            garment.Modifiers = garment.Modifiers.OrderBy(m => m.Modifier!.Group!.SortOrder).ThenBy(m => m.Modifier!.SortOrder).ToList();
        return ticket;
    }

    /// <summary>
    /// One page of the tickets of the user's branch that match <paramref name="filter"/>, newest first,
    /// with the totals of them all. Null when the user is not active branch staff.
    /// </summary>
    public async Task<TicketList?> ListAsync(Guid actorUserId, TicketFilter filter, int page = 1)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == actorUserId);
        if (actor is not { IsActive: true } || actor.Role == UserRole.Marketing) return null;

        var tickets = Filter(db.Tickets.Where(t => t.BranchId == actor.BranchId && t.IsActive), filter);
        var total = await tickets.CountAsync();
        page = Paging.Clamp(page, total);
        var rows = await RowsAsync(tickets, page);

        var counted = tickets.Where(t => t.Status != TicketStatus.Cancelled);
        var totals = await counted
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Tickets = g.Count(),
                Sales = g.Sum(t => t.Total),
                Pending = g.Sum(t => t.BalanceDue),
                Garments = g.Sum(t => t.Garments.Count),
            })
            .SingleOrDefaultAsync();

        return new TicketList(rows, total, page,
            totals?.Tickets ?? 0, totals?.Sales ?? 0, totals?.Pending ?? 0, totals?.Garments ?? 0);
    }

    /// <summary>
    /// The tickets of the user's branch ready to hand over (every garment in Armado, so the ticket is Ready) that match
    /// <paramref name="filter"/>, newest first, with the cards. A ticket still in Recepción or Lavado stays in
    /// Control prendas until it is ready. Null when the user is not active branch staff.
    /// </summary>
    public async Task<DeliveryList?> ListForDeliveryAsync(Guid actorUserId, TicketFilter filter, int page = 1)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == actorUserId);
        if (actor is not { IsActive: true } || actor.Role == UserRole.Marketing) return null;

        var tickets = Filter(db.Tickets.Where(t => t.BranchId == actor.BranchId && t.IsActive
            && t.Status == TicketStatus.Ready), filter);
        var totals = await tickets
            .GroupBy(_ => 1)
            .Select(g => new
            {
                ToDeliver = g.Count(),
                WithBalance = g.Count(t => t.BalanceDue > 0),
                Paid = g.Count(t => t.BalanceDue <= 0),
                Garments = g.Sum(t => t.Garments.Count),
            })
            .SingleOrDefaultAsync();
        var total = totals?.ToDeliver ?? 0;
        page = Paging.Clamp(page, total);
        var rows = await RowsAsync(tickets, page);

        return new DeliveryList(rows, total, page,
            totals?.ToDeliver ?? 0, totals?.WithBalance ?? 0, totals?.Paid ?? 0, totals?.Garments ?? 0);
    }

    /// <summary>One page, newest first.</summary>
    private static Task<List<TicketRow>> RowsAsync(IQueryable<Ticket> tickets, int page) => tickets
        .OrderByDescending(t => t.CreatedAtUtc).ThenByDescending(t => t.Folio)
        .TakePage(page)
        .Select(t => new TicketRow(t.Id, t.Folio, t.PublicOrderId, t.CreatedAtUtc, t.Guest!.FullName,
            t.Garments.Count, t.Total, t.BalanceDue, t.Status, t.Garments.Count(g => g.Status == GarmentStatus.Assembled), t.PromisedAtUtc))
        .ToListAsync();

    /// <summary>Applies the search fields. Empty fields don't filter.</summary>
    private static IQueryable<Ticket> Filter(IQueryable<Ticket> tickets, TicketFilter filter)
    {
        if (filter.FromUtc is { } from) tickets = tickets.Where(t => t.CreatedAtUtc >= from);
        if (filter.ToUtc is { } to) tickets = tickets.Where(t => t.CreatedAtUtc < to);

        var number = filter.Number?.Trim().ToUpperInvariant() ?? "";
        if (number.Length > 0)
        {
            tickets = int.TryParse(number, out var folio)
                ? tickets.Where(t => t.Folio == folio || t.PublicOrderId.Contains(number))
                : tickets.Where(t => t.PublicOrderId.Contains(number));
        }

        var guest = filter.Guest?.Trim() ?? "";
        if (guest.Length > 0)
        {
            var digits = new string(guest.Where(char.IsDigit).ToArray());
            var looksLikePhone = digits.Length > 0 && guest.All(c => char.IsDigit(c) || c is ' ' or '-' or '(' or ')' or '+');
            if (looksLikePhone)
            {
                tickets = tickets.Where(t => t.Guest!.Phone.Contains(digits));
            }
            else
            {
                var name = guest.ToLower();
                tickets = tickets.Where(t => t.Guest!.FullName.ToLower().Contains(name));
            }
        }

        if (filter.Status is { } status) tickets = tickets.Where(t => t.Status == status);
        tickets = filter.Balance switch
        {
            BalanceFilter.Owing => tickets.Where(t => t.BalanceDue > 0 && t.Status != TicketStatus.Cancelled),
            BalanceFilter.Paid => tickets.Where(t => t.BalanceDue == 0 && t.Status != TicketStatus.Cancelled),
            _ => tickets,
        };
        return tickets;
    }

    /// <summary>
    /// The branch's tickets matching what the cashier typed: the order number (any case),
    /// the folio (with or without leading zeros) or the guest's phone. Newest first, at most 20.
    /// </summary>
    public async Task<List<Ticket>> FindAsync(Guid branchId, string query)
    {
        query = query.Trim();
        if (query.Length == 0) return [];

        await using var db = await dbFactory.CreateDbContextAsync();
        var tickets = db.Tickets.Where(t => t.BranchId == branchId);
        var code = query.ToUpperInvariant();
        if (PhoneNumber.TryNormalize(query, out var phone))
            tickets = tickets.Where(t => t.Guest!.Phone == phone);
        else if (int.TryParse(query, out var folio))
            // An order number can be all digits too ("23456789"), so check both.
            tickets = tickets.Where(t => t.Folio == folio || t.PublicOrderId == code);
        else
            tickets = tickets.Where(t => t.PublicOrderId == code);

        return await tickets
            .Include(t => t.Guest)
            .OrderByDescending(t => t.CreatedAtUtc)
            .Take(20)
            .AsNoTracking()
            .ToListAsync();
    }

    /// <summary>
    /// The label printed on each garment: [BRANCH]-[YYYYMMDD]-[FOLIO]-[SEQ], with the local
    /// date the ticket was created. E.g. DEMO-20261126-000042-03.
    /// </summary>
    public static string GarmentCode(string branchCode, DateOnly localDate, int folio, int sequence) =>
        $"{branchCode}-{localDate:yyyyMMdd}-{folio:D6}-{sequence:D2}";
}

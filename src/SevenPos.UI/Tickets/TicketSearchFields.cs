using SevenPos.Core.Tickets;

namespace SevenPos.UI.Tickets;

/// <summary>
/// What the cashier typed in a <see cref="TicketSearchForm"/>. Dates are local calendar days
/// (Mexico City); <see cref="ToFilter"/> turns them into the UTC range the services expect.
/// </summary>
public class TicketSearchFields
{
    public string Number { get; set; } = "";
    public string Guest { get; set; } = "";
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public TicketStatus? Status { get; set; }
    public BalanceFilter Balance { get; set; } = BalanceFilter.All;

    /// <summary>The default search: from the 1st of the month to today.</summary>
    public static TicketSearchFields MonthToDate(DateOnly today) => new() { From = new DateOnly(today.Year, today.Month, 1), To = today };

    public TicketFilter ToFilter() => new(
        FromUtc: From is { } from ? Display.StartOfLocalDayUtc(from) : null,
        // "Hasta" includes that whole day, so the range ends where the next day starts.
        ToUtc: To is { } to ? Display.StartOfLocalDayUtc(to.AddDays(1)) : null,
        Number: Number, Guest: Guest, Status: Status, Balance: Balance);

    public TicketSearchFields Copy() => (TicketSearchFields)MemberwiseClone();

    /// <summary>The range in words: "Del 01/12/2026 al 04/12/2026", "Desde 01/12/2026", "Todas las fechas".</summary>
    public string RangeText() => (From, To) switch
    {
        ({ } from, { } to) => $"Del {Display.Date(from)} al {Display.Date(to)}",
        ({ } from, null) => $"Desde {Display.Date(from)}",
        (null, { } to) => $"Hasta {Display.Date(to)}",
        _ => "Todas las fechas",
    };
}

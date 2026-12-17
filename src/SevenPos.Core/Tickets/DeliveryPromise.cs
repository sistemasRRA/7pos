namespace SevenPos.Core.Tickets;

/// <summary>What the promise needs to know of a garment: its service's maximum days, and whether it has an Urgente extra.</summary>
public record PromisedGarment(int MaxDays, bool Urgent)
{
    public static PromisedGarment Of(Product product, IEnumerable<Modifier> modifiers) => new(
        product.ServiceLine?.MaxPromiseDays ?? DeliveryPromise.StandardMaxDays,
        modifiers.Any(m => string.Equals(m.Group?.Name, DeliveryPromise.UrgentGroup, StringComparison.OrdinalIgnoreCase)));
}

/// <summary>The delivery times a ticket can be promised for, soonest first, and the one proposed.</summary>
public record PromiseOptions(IReadOnlyList<DateTime> SlotsUtc, DateTime SuggestedUtc);

/// <summary>
/// When a ticket can be promised (docs/features/delivery-promise.md). Urgent: within 24 hours. The standard: 48 to 72
/// hours. A service with a longer maximum (7PLUS, 20 days): up to it. A ticket has one date, so it waits for its
/// slowest garment.
/// </summary>
public static class DeliveryPromise
{
    /// <summary>The modifier category whose options make a garment urgent.</summary>
    public const string UrgentGroup = "Urgente";
    public const int UrgentHours = 24;
    public const int StandardHours = 48;
    public const int StandardMaxDays = 3;
    public const int LongestMaxDays = 90;

    /// <summary>The hours of the day a ticket can be promised for (client, 2026-12-17).</summary>
    public static readonly IReadOnlyList<int> SlotHours = [9, 12, 15, 18];

    public static PromiseOptions For(DateTime nowUtc, IReadOnlyCollection<PromisedGarment> garments)
    {
        var normal = garments.Where(g => !g.Urgent).ToList();
        if (garments.Count > 0 && normal.Count == 0)
        {
            var urgent = Slots(nowUtc, nowUtc, nowUtc.AddHours(UrgentHours));
            return new(urgent, urgent[^1]);
        }

        // Never under the standard: from 48 to 72 hours there is always a slot.
        var maxDays = normal.Select(g => g.MaxDays).Append(StandardMaxDays).Max();
        var slots = Slots(nowUtc, nowUtc.AddHours(StandardHours), nowUtc.AddDays(maxDays));
        return new(slots, maxDays > StandardMaxDays ? slots[^1] : slots[0]);
    }

    /// <summary>The slots from one moment to another, both included, that are still ahead.</summary>
    private static List<DateTime> Slots(DateTime nowUtc, DateTime fromUtc, DateTime toUtc)
    {
        var slots = new List<DateTime>();
        for (var day = BusinessTime.LocalDate(fromUtc); day <= BusinessTime.LocalDate(toUtc); day = day.AddDays(1))
        {
            foreach (var hour in SlotHours)
            {
                var slot = BusinessTime.ToUtc(day, new TimeOnly(hour, 0));
                if (slot > nowUtc && slot >= fromUtc && slot <= toUtc) slots.Add(slot);
            }
        }
        return slots;
    }
}

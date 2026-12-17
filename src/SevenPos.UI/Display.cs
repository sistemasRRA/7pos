using System.Globalization;
using SevenPos.Core.Cash;
using SevenPos.Core.Catalog;
using SevenPos.Core.Common;
using SevenPos.Core.Organization;
using SevenPos.Core.Tickets;

namespace SevenPos.UI;

/// <summary>How values are shown to the user: Mexican Spanish formats and local time.</summary>
public static class Display
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-MX");

    /// <summary>A UTC timestamp from the database, as a local date: 26/11/2026.</summary>
    public static string Date(DateTime utc) => BusinessTime.ToLocal(utc).ToString("dd/MM/yyyy", Culture);

    public static string Date(DateOnly date) => date.ToString("dd/MM/yyyy", Culture);

    /// <summary>A UTC timestamp as local date and time: 26/11/2026 09:00.</summary>
    public static string DateTime(DateTime utc) =>
        BusinessTime.ToLocal(utc).ToString("dd/MM/yyyy HH:mm", Culture);

    /// <summary>A UTC timestamp as the local time: 15:00.</summary>
    public static string Time(DateTime utc) => BusinessTime.ToLocal(utc).ToString("HH:mm", Culture);

    /// <summary>A day with its name: "sábado 19/12/2026".</summary>
    public static string LongDay(DateOnly day) => day.ToString("dddd dd/MM/yyyy", Culture);

    /// <summary>A weight as typed, without trailing zeros: "6.5 kg".</summary>
    public static string Kilos(decimal kilos) => kilos.ToString("#,0.#######", Culture) + " kg";

    /// <summary>What a load sold by the kilo pays: "Peso 4 kg · se cobran 6 kg".</summary>
    public static string Kilos(decimal weight, int charged) => $"Peso {Kilos(weight)} · se cobran {Kilos(charged)}";

    /// <summary>A discount line of a ticket: the promotion, and the coupon typed if any ("Apertura · APERTURASAT").</summary>
    public static string Discount(TicketDiscount discount) =>
        discount.Coupon is { } coupon ? $"{discount.Description} · {coupon.Code}" : discount.Description;

    /// <summary>Money in Mexican pesos: $1,234.50.</summary>
    public static string Money(decimal amount) => amount.ToString("C2", Culture);

    /// <summary>A share from 0 to 1 as a whole percentage: 0.6667 → "67%".</summary>
    public static string Percent(decimal share) => $"{Math.Round(share * 100, MidpointRounding.AwayFromZero):0}%";

    /// <summary>A count or a ratio with up to two decimals: 2.5 → "2.5", 1234 → "1,234".</summary>
    public static string Number(decimal value) => value.ToString("#,0.##", Culture);


    /// <summary>A modifier option with its group: "Tamaño: Mediano". Just "Urgente" when both names match.</summary>
    public static string Option(Modifier option) =>
        option.Group is null || option.Group.Name == option.Name ? option.Name : $"{option.Group.Name}: {option.Name}";

    /// <summary>What an option adds: "+15%" or "+$159.00".</summary>
    public static string Charge(Modifier option) => Charge(option.ChargeType, option.ChargeValue);

    /// <inheritdoc cref="Charge(Modifier)"/>
    public static string Charge(ChargeType type, decimal value) => type == ChargeType.Fixed
        ? "+" + Money(value)
        : "+" + value.ToString("0.##", Culture) + "%";

    public static string ChargeTypeName(ChargeType type) => type == ChargeType.Fixed ? "Cantidad fija" : "Porcentaje";

    /// <summary>Today in Mexico City.</summary>
    public static DateOnly LocalToday(TimeProvider clock) => BusinessTime.Today(clock);

    /// <summary>The UTC moment a local calendar day starts (00:00 in Mexico City).</summary>
    public static DateTime StartOfLocalDayUtc(DateOnly day) => BusinessTime.StartOfDayUtc(day);

    public static string Method(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "Efectivo",
        PaymentMethod.Card => "Tarjeta",
        PaymentMethod.Wallet => "Wallet",
        PaymentMethod.PaymentLink => "Link",
        _ => method.ToString(),
    };

    /// <summary>The icon (Shared/Icons.cs) of a payment method.</summary>
    public static string MethodIcon(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "banknote",
        PaymentMethod.Card => "card",
        PaymentMethod.Wallet => "wallet",
        _ => "link",
    };

    public static string CardType(CardType type) => type switch
    {
        Core.Cash.CardType.Credit => "Crédito",
        Core.Cash.CardType.Debit => "Débito",
        _ => type.ToString(),
    };

    public static string CardBrand(CardBrand brand) => brand switch
    {
        Core.Cash.CardBrand.Visa => "Visa",
        Core.Cash.CardBrand.Mastercard => "Mastercard",
        Core.Cash.CardBrand.AmericanExpress => "American Express",
        _ => brand.ToString(),
    };

    /// <summary>A card line: "Crédito · Visa".</summary>
    public static string Card(CardType type, CardBrand brand) => $"{CardType(type)} · {CardBrand(brand)}";

    /// <summary>Bills and coins: "3 × $200.00, 1 × $0.50". A dash when there are none.</summary>
    public static string Bills(IEnumerable<BillCount> bills)
    {
        var text = string.Join(", ", bills.Where(b => b.Count > 0).OrderByDescending(b => b.Value).Select(b => $"{b.Count} × {Money(b.Value)}"));
        return text.Length == 0 ? "—" : text;
    }

    /// <summary>A count against what was expected: "Faltante", "Sobrante" or "Diferencia" when they match.</summary>
    public static string DifferenceLabel(decimal difference) =>
        difference > 0 ? "Sobrante" : difference < 0 ? "Faltante" : "Diferencia";

    /// <summary>A payment's method with its card details: "Tarjeta · Crédito · Visa".</summary>
    public static string MethodDetail(Payment payment) =>
        payment.CardType is { } type && payment.CardBrand is { } brand
            ? $"{Method(payment.Method)} · {CardType(type)} · {CardBrand(brand)}"
            : Method(payment.Method);

    public static string PaymentType(PaymentType type) => type switch
    {
        Core.Cash.PaymentType.Advance => "Anticipo",
        Core.Cash.PaymentType.Settlement => "Liquidación",
        _ => type.ToString(),
    };

    public static string Status(TicketStatus status) => status switch
    {
        TicketStatus.Received => "Recibido",
        TicketStatus.InProcess => "En proceso",
        TicketStatus.Ready => "Listo para entregar",
        TicketStatus.OutForDelivery => "En reparto",
        TicketStatus.Delivered => "Entregado",
        TicketStatus.Cancelled => "Cancelado",
        _ => status.ToString(),
    };

    public static string GarmentStatus(GarmentStatus status) => status switch
    {
        Core.Tickets.GarmentStatus.Dirty => "Recepción",
        Core.Tickets.GarmentStatus.InTransit => "En tránsito",
        Core.Tickets.GarmentStatus.Washed => "Lavado",
        Core.Tickets.GarmentStatus.Ironed => "Planchado",
        Core.Tickets.GarmentStatus.Assembled => "Armado",
        Core.Tickets.GarmentStatus.Delivered => "Entregado",
        _ => status.ToString(),
    };

    public static string Stage(GarmentStage stage) => stage switch
    {
        GarmentStage.Received => "Recepcionadas sin iniciar",
        GarmentStage.InProcess => "En proceso",
        GarmentStage.ReadyForPickup => "Por entregar",
        _ => stage.ToString(),
    };

    /// <summary>
    /// A closed shift's folio for people: "Z-" + local close date + the start of its id, e.g. Z-20261204-3F2A1.
    /// Only for showing and naming files; the shift is always found by its id.
    /// </summary>
    public static string ClosureFolio(Guid shiftId, DateTime closedAtUtc) =>
        $"Z-{BusinessTime.LocalDate(closedAtUtc):yyyyMMdd}-{shiftId.ToString("N")[..5].ToUpperInvariant()}";

    public static string Role(UserRole role) => role switch
    {
        UserRole.Cashier => "Cajero",
        UserRole.Manager => "Gerente",
        UserRole.Admin => "Administrador",
        UserRole.Marketing => "Mercadotecnia",
        _ => role.ToString(),
    };
}

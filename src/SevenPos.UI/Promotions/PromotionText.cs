using System.Globalization;
using SevenPos.Core.Catalog;
using SevenPos.Core.Promotions;

namespace SevenPos.UI.Promotions;

/// <summary>How the promotion screens and Nueva venta name types, days, statuses and refusals (in Spanish).</summary>
public static class PromotionText
{
    /// <summary>The types in the order of the Tipo list.</summary>
    public static readonly PromotionType[] Types =
        [PromotionType.BuyTwoPayOne, PromotionType.PercentOff, PromotionType.VolumePercentOff, PromotionType.VolumeFixedPrice, PromotionType.Coupon];

    public static string Type(PromotionType type) => type switch
    {
        PromotionType.BuyTwoPayOne => "2×1 — Lleva 2 paga 1",
        PromotionType.PercentOff => "% Descuento general",
        PromotionType.VolumePercentOff => "Volumen → % Descuento",
        PromotionType.VolumeFixedPrice => "Volumen → Precio fijo por prenda",
        _ => "Cupón / Código de redención",
    };

    /// <summary>The short name of the Tipo column.</summary>
    public static string ShortType(PromotionType type) => type switch
    {
        PromotionType.BuyTwoPayOne => "2×1",
        PromotionType.PercentOff => "% Descuento",
        PromotionType.VolumePercentOff => "Volumen %",
        PromotionType.VolumeFixedPrice => "Volumen $",
        _ => "Cupón",
    };

    public static string Scope(PromotionScope scope) => scope switch
    {
        PromotionScope.Services => "Servicios",
        PromotionScope.Products => "Productos",
        _ => "Todo el ticket",
    };

    /// <summary>What the customer gets, e.g. "15% desde 5 prendas en Tintorería".</summary>
    public static string Description(PromotionRow row)
    {
        var what = row.Type switch
        {
            PromotionType.BuyTwoPayOne => "Lleva 2, paga 1 (la más barata gratis)",
            PromotionType.PercentOff => $"{Percent(row.Percent)} de descuento",
            PromotionType.VolumePercentOff => $"{Percent(row.Percent)} desde {row.MinGarments} prendas",
            PromotionType.VolumeFixedPrice => $"{Display.Money(row.FixedPrice ?? 0)} por prenda desde {row.MinGarments} prendas",
            _ => $"{Percent(row.Percent)} con código",
        };
        var where = row.Scope == PromotionScope.Ticket ? "en todo el ticket" : "en " + string.Join(", ", row.Targets.Select(t => t.Name));
        return $"{what} {where}";
    }

    public static string Percent(decimal? percent) => (percent ?? 0).ToString("0.##", CultureInfo.InvariantCulture) + "%";

    /// <summary>The days of the week in Mexican order (Monday first), with their short names.</summary>
    public static readonly (ValidDays Day, string Short)[] Week =
    [
        (ValidDays.Monday, "Lun"), (ValidDays.Tuesday, "Mar"), (ValidDays.Wednesday, "Mié"), (ValidDays.Thursday, "Jue"),
        (ValidDays.Friday, "Vie"), (ValidDays.Saturday, "Sáb"), (ValidDays.Sunday, "Dom"),
    ];

    public static string Days(ValidDays days) =>
        days == ValidDays.All ? "Todos" : string.Join(", ", Week.Where(d => days.HasFlag(d.Day)).Select(d => d.Short));

    public static (string Label, string Badge) Status(PromotionStatus status) => status switch
    {
        PromotionStatus.Current => ("Vigente", "badge-success"),
        PromotionStatus.Scheduled => ("Programada", "badge-warning"),
        PromotionStatus.Ended => ("Vencida", "badge-neutral"),
        _ => ("Inactiva", "badge-danger"),
    };

    public static (string Label, string Badge) Status(CouponStatus status) => status switch
    {
        CouponStatus.Active => ("Activo", "badge-success"),
        CouponStatus.Expired => ("Vencido", "badge-neutral"),
        CouponStatus.UsedUp => ("Agotado", "badge-warning"),
        _ => ("Inactivo", "badge-danger"),
    };

    public static string Error(PromotionError error) => error switch
    {
        PromotionError.NotAllowed => "Solo el Administrador y Mercadotecnia administran las promociones.",
        PromotionError.NotFound => "Esa promoción ya no existe o fue desactivada. Cierra y vuelve a cargar.",
        PromotionError.NameRequired => "Escribe el nombre.",
        PromotionError.NameTooLong => $"El nombre puede tener hasta {CatalogAdminService.MaxNameLength} caracteres.",
        PromotionError.DuplicateName => "Ya hay una promoción con ese nombre.",
        PromotionError.InvalidPercent => "Escribe un descuento mayor a 0% y hasta 100%, con hasta 2 decimales.",
        PromotionError.InvalidMinGarments => "Escribe un mínimo de 2 prendas o más.",
        PromotionError.InvalidFixedPrice => "Escribe un precio por prenda mayor a $0, con hasta 2 decimales.",
        PromotionError.TargetsRequired => "Elige al menos un servicio o producto en Aplica a.",
        PromotionError.TargetNotFound => "Un servicio o producto elegido ya no existe. Cierra y vuelve a abrir la promoción.",
        PromotionError.InvalidDates => "La fecha de fin no puede ser antes de la de inicio.",
        PromotionError.DaysRequired => "Elige al menos un día válido.",
        PromotionError.BranchNotFound => "Esa sucursal ya no existe. Elige otra.",
        PromotionError.HasCoupons => "Esta promoción tiene cupones activos. Desactívalos primero o déjala como Cupón.",
        PromotionError.CodeRequired => "Escribe el código.",
        PromotionError.InvalidCode => $"El código lleva solo letras, números y guiones, hasta {PromotionAdminService.MaxCodeLength} caracteres.",
        PromotionError.DuplicateCode => "Ya hay un cupón con ese código.",
        PromotionError.PromotionNotFound => "Elige una promoción de tipo Cupón.",
        PromotionError.InvalidMaxUses => "Escribe 0 (ilimitado) o más usos.",
        _ => "No se pudo guardar. Inténtalo de nuevo.",
    };

    /// <summary>Why the coupon typed in Nueva venta gives nothing.</summary>
    public static string CouponIssue(DiscountIssue issue) => issue switch
    {
        DiscountIssue.NotFound => "No existe un cupón con ese código.",
        DiscountIssue.Expired => "Este cupón ya venció.",
        DiscountIssue.Inactive => "Este cupón está desactivado.",
        DiscountIssue.UsedUp => "Este cupón ya no tiene usos disponibles.",
        DiscountIssue.NotValidNow => "Este cupón no es válido hoy o en esta sucursal.",
        DiscountIssue.AlreadyUsed => "Este cliente ya usó la promoción de este cupón.",
        _ => "Este cupón no aplica a estas prendas o no se combina con la promoción elegida.",
    };

    /// <summary>Why a promotion can't be selected in Nueva venta (short, next to its name).</summary>
    public static string PromotionIssue(DiscountIssue issue) => issue switch
    {
        DiscountIssue.AlreadyUsed => "Ya la usó este cliente",
        DiscountIssue.NotApplied => "No aplica a estas prendas",
        _ => "Ya no está vigente",
    };
}

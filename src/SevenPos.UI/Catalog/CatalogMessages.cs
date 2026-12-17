using SevenPos.Core.Catalog;
using SevenPos.Core.Tickets;

namespace SevenPos.UI.Catalog;

/// <summary>What the catalog admin screens say when a change is refused.</summary>
public static class CatalogMessages
{
    /// <param name="what">"servicio", "producto", "modificador" or "categoría".</param>
    public static string Error(CatalogError error, string what) => error switch
    {
        CatalogError.NotAllowed => "Solo el Administrador y Mercadotecnia administran el catálogo.",
        CatalogError.NotFound => what == "categoría"
            ? "Esa categoría ya no existe. Cierra y vuelve a cargar."
            : $"Ese {what} ya no existe o fue desactivado. Cierra y vuelve a cargar.",
        CatalogError.NameRequired => "Escribe el nombre.",
        CatalogError.NameTooLong => $"El nombre puede tener hasta {CatalogAdminService.MaxNameLength} caracteres.",
        CatalogError.DuplicateName => what switch
        {
            "producto" => "Ya hay un producto con ese nombre en este servicio.",
            "modificador" => "Ya hay un modificador con ese nombre en esta categoría.",
            "categoría" => "Ya hay una categoría con ese nombre.",
            _ => "Ya hay un servicio con ese nombre.",
        },
        CatalogError.ServiceNotFound => "Elige un servicio.",
        CatalogError.CategoryNotFound => what == "modificador" ? "Elige una categoría." : "Elige un grupo.",
        CatalogError.InvalidPrice => "Escribe un precio mayor a $0, con hasta 2 decimales.",
        CatalogError.PriceTooLow => $"El precio de la Lista A debe ser mayor a {Display.Money(PriceTiers.MinimumListAPrice)}: la Lista C le resta esa cantidad.",
        CatalogError.HasProducts => "Este servicio tiene productos activos. Desactívalos o pásalos a otro servicio primero.",
        CatalogError.InvalidValue =>
            $"Escribe un valor mayor a 0, con hasta 2 decimales: hasta 100% o hasta {Display.Money(ModifierAdminService.MaxFixedCharge)}.",
        CatalogError.ServiceRequired => "Elige al menos un servicio en Aplica a.",
        CatalogError.ModifierNotAvailable => "Un modificador marcado ya no aplica a este servicio. Cierra y vuelve a abrir el producto.",
        CatalogError.InvalidPromiseDays => $"La entrega máxima va de {DeliveryPromise.StandardMaxDays} a {DeliveryPromise.LongestMaxDays} días.",
        CatalogError.InvalidMinKilos => $"El mínimo va de 1 a {KiloPricing.LargestMinimum} kilos.",
        _ => "No se pudo guardar. Inténtalo de nuevo.",
    };
}

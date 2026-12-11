using SevenPos.Core.Catalog;

namespace SevenPos.UI.Catalog;

/// <summary>What the catalog admin screens say when a change is refused.</summary>
public static class CatalogMessages
{
    /// <param name="what">"servicio" or "producto".</param>
    public static string Error(CatalogError error, string what) => error switch
    {
        CatalogError.NotAllowed => "Solo el Administrador y Mercadotecnia administran el catálogo.",
        CatalogError.NotFound => $"Ese {what} ya no existe o fue desactivado. Cierra y vuelve a cargar.",
        CatalogError.NameRequired => "Escribe el nombre.",
        CatalogError.NameTooLong => $"El nombre puede tener hasta {CatalogAdminService.MaxNameLength} caracteres.",
        CatalogError.DuplicateName => what == "producto"
            ? "Ya hay un producto con ese nombre en este servicio."
            : "Ya hay un servicio con ese nombre.",
        CatalogError.ServiceNotFound => "Elige un servicio.",
        CatalogError.CategoryNotFound => "Elige un grupo.",
        CatalogError.InvalidPrice => "Escribe un precio mayor a $0, con hasta 2 decimales.",
        CatalogError.PriceTooLow => $"El precio de la Lista A debe ser mayor a {Display.Money(PriceTiers.MinimumListAPrice)}: la Lista C le resta esa cantidad.",
        CatalogError.HasProducts => "Este servicio tiene productos activos. Desactívalos o pásalos a otro servicio primero.",
        _ => "No se pudo guardar. Inténtalo de nuevo.",
    };
}

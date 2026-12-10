namespace SevenPos.UI.Tickets;

/// <summary>
/// The icon shown for each catalog category on the Nueva venta cards (no photos yet). Matched by name, so a
/// new category gets the tag icon until it is added here.
/// </summary>
public static class CategoryIcons
{
    public static string For(string? category) => category switch
    {
        "Ropa de vestir / Casual" => "shirt",
        "Ropa de cama y blancos" => "bed",
        "Hogar y decoración" => "sofa",
        "Accesorios" => "glasses",
        "Toallas y baño" => "bath",
        "Especiales y misceláneo" => "sparkles",
        _ => "tag",
    };
}

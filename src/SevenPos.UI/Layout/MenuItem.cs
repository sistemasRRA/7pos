namespace SevenPos.UI.Layout;

/// <summary>
/// An item of the side menu. It is highlighted on the exact addresses in Exact and on every
/// address under Prefixes (Caja stays highlighted on cash/cards and cash/closures).
/// </summary>
public record MenuItem(string Label, string Href, string Icon, string[]? Exact = null, string[]? Prefixes = null)
{
    public bool IsActive(string path) =>
        (Exact ?? []).Any(e => string.Equals(path, e, StringComparison.OrdinalIgnoreCase))
        || (Prefixes ?? []).Any(p => string.Equals(path, p, StringComparison.OrdinalIgnoreCase)
                                     || path.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase));
}

/// <summary>A titled part of a menu group, e.g. Catálogo or Comercial inside Admin.</summary>
public record MenuSection(string Label, IReadOnlyList<MenuItem> Items);

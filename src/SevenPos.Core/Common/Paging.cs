namespace SevenPos.Core.Common;

/// <summary>
/// Every table shows 10 rows per page, long or short (developer's decision, 2026-12-17). Pages are 1-based.
/// A page past the end shows the last page, so a filter that leaves fewer rows never shows an empty table.
/// </summary>
public static class Paging
{
    public const int PageSize = 10;

    /// <summary>At least 1, even for an empty list.</summary>
    public static int PageCount(int total) => Math.Max(1, (total + PageSize - 1) / PageSize);

    public static int Clamp(int page, int total) => Math.Clamp(page, 1, PageCount(total));

    /// <summary>In the database: the rows of <paramref name="page"/>. Clamp the page first, with the query's count.</summary>
    public static IQueryable<T> TakePage<T>(this IQueryable<T> rows, int page) =>
        rows.Skip((Math.Max(page, 1) - 1) * PageSize).Take(PageSize);

    /// <summary>In memory: the rows of <paramref name="page"/>, clamped to the pages there are.</summary>
    public static List<T> TakePage<T>(this IReadOnlyCollection<T> rows, int page) =>
        rows.Skip((Clamp(page, rows.Count) - 1) * PageSize).Take(PageSize).ToList();
}

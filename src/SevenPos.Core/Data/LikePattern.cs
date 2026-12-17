namespace SevenPos.Core.Data;

/// <summary>Patterns for EF.Functions.ILike with "\" as the escape character.</summary>
internal static class LikePattern
{
    /// <summary>Matches text anywhere; % and _ typed by the user match literally instead of acting as wildcards.</summary>
    public static string Contains(string text) => $"%{Escape(text)}%";

    public static string Escape(string text) =>
        text.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}

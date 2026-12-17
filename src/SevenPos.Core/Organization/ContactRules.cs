using System.Text.RegularExpressions;

namespace SevenPos.Core.Organization;

/// <summary>Phone and email of a branch or a user: optional, trimmed, the email lower case. Rules: docs/features/user-admin.md.</summary>
public static partial class ContactRules
{
    public const int MaxPhoneLength = 30;
    public const int MaxEmailLength = 120;

    [GeneratedRegex(@"^[^@\s,;]+@[^@\s,;]+\.[^@\s,;]+$")]
    internal static partial Regex EmailPattern();

    /// <summary>Digits with optional spaces, dashes, parentheses and a leading "+".</summary>
    [GeneratedRegex(@"^\+?[0-9 ()-]+$")]
    private static partial Regex PhonePattern();

    /// <summary>Null for empty or blank, else trimmed.</summary>
    public static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>10 to 15 digits; may have spaces, dashes, parentheses and a leading "+".</summary>
    public static bool IsValidPhone(string phone) =>
        phone.Length <= MaxPhoneLength && PhonePattern().IsMatch(phone) && phone.Count(char.IsAsciiDigit) is >= 10 and <= 15;

    public static bool IsValidEmail(string email) => email.Length <= MaxEmailLength && EmailPattern().IsMatch(email);
}

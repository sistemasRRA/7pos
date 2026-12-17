using System.Text.RegularExpressions;

namespace SevenPos.Core.Organization;

/// <summary>Phone and email of a branch or a user: optional, trimmed, the email lower case. Rules: docs/features/user-admin.md.</summary>
public static partial class ContactRules
{
    public const int MaxPhoneLength = 30;
    public const int MaxEmailLength = 120;

    [GeneratedRegex(@"^[^@\s,;]+@[^@\s,;]+\.[^@\s,;]+$")]
    internal static partial Regex EmailPattern();

    /// <summary>Null for empty or blank, else trimmed.</summary>
    public static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>A Mexican number of 10 digits, written as the guests' (<see cref="PhoneNumber"/>): spaces, dashes, dots, parentheses, +52.</summary>
    public static bool IsValidPhone(string phone) => PhoneNumber.TryNormalize(phone, out _);

    /// <summary>Null for empty or blank; a valid phone as its 10 digits; anything else trimmed, for <see cref="IsValidPhone"/> to refuse.</summary>
    public static string? Phone(string? value) =>
        Optional(value) is { } phone ? (PhoneNumber.TryNormalize(phone, out var digits) ? digits : phone) : null;

    public static bool IsValidEmail(string email) => email.Length <= MaxEmailLength && EmailPattern().IsMatch(email);
}

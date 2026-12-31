using System.Text.RegularExpressions;

namespace SalesSystem.Application.Common;

/// <summary>
/// Validates Egyptian mobile numbers (010/011/012/015 + 8 digits) and landlines
/// (02 + 8 digits, 03 + 7 digits, or governorate codes + 7-8 digits) with optional +20 prefix.
/// </summary>
public static partial class EgyptianPhoneValidator
{
    // Optional +20 prefix, then either:
    // - Mobile:   0?1[0125]\d{8}
    // - Landline: 0?(2\d{8}|3\d{7}|[145689]\d{7,8})
    [GeneratedRegex(@"^(?:\+?20)?(?:0?1[0125]\d{8}|0?(?:2\d{8}|3\d{7}|[145689]\d{7,8}))$")]
    private static partial Regex EgyptianPhoneRegex();

    [GeneratedRegex(@"[\s\-()]+")]
    private static partial Regex SeparatorRegex();

    public static bool IsValidOrEmpty(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return true;

        var cleaned = SeparatorRegex().Replace(phone.Trim(), string.Empty);
        return EgyptianPhoneRegex().IsMatch(cleaned);
    }

    public static bool IsValidRequired(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return false;

        return IsValidOrEmpty(phone);
    }

    public const string InvalidPhoneMessage =
        "Invalid Egyptian phone number. Use a valid mobile (010/011/012/015 + 8 digits) or landline, with optional +20 prefix. | رقم الهاتف غير صحيح. أدخل رقم موبايل مصري (010/011/012/015 + 8 أرقام) أو خط أرضي مع إمكانية إضافة +20.";
}

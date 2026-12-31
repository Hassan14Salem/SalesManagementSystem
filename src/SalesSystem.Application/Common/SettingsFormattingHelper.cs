using System.Globalization;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Application.Common;

/// <summary>
/// Pure deterministic formatting and validation helpers driven by centralized system settings.
/// </summary>
public static class SettingsFormattingHelper
{
    public const int MaxLogoBytes = 512 * 1024;

    public static readonly IReadOnlySet<string> SupportedLanguages =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ar", "en" };

    public static readonly IReadOnlySet<string> SupportedDateFormats =
        new HashSet<string>(StringComparer.Ordinal) { "dd/MM/yyyy", "yyyy-MM-dd", "MM/dd/yyyy" };

    public static string FormatCurrency(
        decimal amount,
        string currencySymbol,
        int decimalPlaces,
        CurrencySymbolPosition symbolPosition,
        NumberFormatMode numberMode = NumberFormatMode.Latin)
    {
        var decimals = Math.Clamp(decimalPlaces, 0, 4);
        var formatted = amount.ToString($"N{decimals}", CultureInfo.InvariantCulture);

        if (numberMode == NumberFormatMode.ArabicIndic)
            formatted = ToArabicIndicDigits(formatted);

        return symbolPosition == CurrencySymbolPosition.BeforeAmount
            ? $"{currencySymbol} {formatted}"
            : $"{formatted} {currencySymbol}";
    }

    public static string FormatDate(DateOnly date, string dateFormat, NumberFormatMode numberMode = NumberFormatMode.Latin)
    {
        var fmt = SupportedDateFormats.Contains(dateFormat) ? dateFormat : "dd/MM/yyyy";
        var formatted = date.ToString(fmt, CultureInfo.InvariantCulture);
        return numberMode == NumberFormatMode.ArabicIndic ? ToArabicIndicDigits(formatted) : formatted;
    }

    public static string FormatDocumentNumber(string prefix, int? year, bool includeYear, long sequenceNumber, int digits)
    {
        var paddedSeq = sequenceNumber.ToString(CultureInfo.InvariantCulture).PadLeft(Math.Clamp(digits, 4, 10), '0');
        var cleanPrefix = prefix.Trim();
        return includeYear && year.HasValue
            ? $"{cleanPrefix}{year.Value}-{paddedSeq}"
            : $"{cleanPrefix}{paddedSeq}";
    }

    public static string ToArabicIndicDigits(string input)
    {
        if (string.IsNullOrEmpty(input))
            return input;

        Span<char> buffer = stackalloc char[input.Length];
        for (var i = 0; i < input.Length; i++)
        {
            var c = input[i];
            buffer[i] = c is >= '0' and <= '9' ? (char)('\u0660' + (c - '0')) : c;
        }
        return new string(buffer);
    }

    /// <summary>
    /// Decodes a Base64 logo payload and validates magic bytes for PNG, JPEG, or WEBP up to 512 KB.
    /// </summary>
    public static (bool IsValid, byte[]? Bytes, string? NormalizedContentType, string? ErrorMessage) ValidateAndDecodeLogo(
        string? base64Input,
        string? declaredContentType)
    {
        if (string.IsNullOrWhiteSpace(base64Input))
            return (false, null, null, "Logo payload cannot be empty.");

        var trimmed = base64Input.Trim();
        // Strip optional data URI prefix if present (e.g. data:image/png;base64,...)
        var commaIndex = trimmed.IndexOf(',');
        if (trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && commaIndex >= 0)
            trimmed = trimmed[(commaIndex + 1)..];

        if (trimmed.Length > (MaxLogoBytes * 4 / 3) + 16)
            return (false, null, null, "Logo file size must not exceed 512 KB.");

        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(trimmed);
        }
        catch (FormatException)
        {
            return (false, null, null, "Logo data is not valid Base64.");
        }

        if (decoded.Length == 0 || decoded.Length > MaxLogoBytes)
            return (false, null, null, "Logo file size must be between 1 byte and 512 KB.");

        var detectedType = DetectImageContentType(decoded);
        if (detectedType is null)
            return (false, null, null, "Logo must be a valid PNG, JPEG, or WEBP image.");

        if (!string.IsNullOrWhiteSpace(declaredContentType) &&
            !declaredContentType.Equals(detectedType, StringComparison.OrdinalIgnoreCase))
        {
            return (false, null, null, $"Logo content type mismatch. Detected {detectedType}.");
        }

        return (true, decoded, detectedType, null);
    }

    private static string? DetectImageContentType(ReadOnlySpan<byte> bytes)
    {
        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (bytes.Length >= 8 &&
            bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 &&
            bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
        {
            return "image/png";
        }

        // JPEG: FF D8 FF
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return "image/jpeg";
        }

        // WEBP: RIFF....WEBP
        if (bytes.Length >= 12 &&
            bytes[0] == 'R' && bytes[1] == 'I' && bytes[2] == 'F' && bytes[3] == 'F' &&
            bytes[8] == 'W' && bytes[9] == 'E' && bytes[10] == 'B' && bytes[11] == 'P')
        {
            return "image/webp";
        }

        return null;
    }
}

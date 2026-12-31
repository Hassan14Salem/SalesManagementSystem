namespace SalesSystem.Application.Common;

/// <summary>
/// Resolves configured IANA / Windows business timezone IDs consistently across platforms
/// without ever silently falling back to UTC on invalid configuration.
/// </summary>
public static class BusinessTimeZoneResolver
{
    public static TimeZoneInfo ResolveOrThrow(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            throw new InvalidOperationException(
                "Business timezone ID is empty. A valid timezone ID must be configured; silent UTC fallback is prohibited.");
        }

        var trimmed = timeZoneId.Trim();

        if (TimeZoneInfo.TryFindSystemTimeZoneById(trimmed, out var direct))
            return direct;

        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(trimmed, out var winId) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(winId, out var fromWin))
        {
            return fromWin;
        }

        if (TimeZoneInfo.TryConvertWindowsIdToIanaId(trimmed, out var ianaId) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(ianaId, out var fromIana))
        {
            return fromIana;
        }

        throw new InvalidOperationException(
            $"Configured business timezone '{trimmed}' could not be resolved on this host. Silent UTC fallback is prohibited.");
    }

    public static bool IsValidTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
            return false;

        try
        {
            ResolveOrThrow(timeZoneId);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public static DateOnly ToBusinessDate(DateTimeOffset utcTimestamp, string timeZoneId)
    {
        var tz = ResolveOrThrow(timeZoneId);
        var businessTime = TimeZoneInfo.ConvertTime(utcTimestamp, tz);
        return DateOnly.FromDateTime(businessTime.DateTime);
    }
}

using System.Globalization;

namespace SalesSystem.Contracts.Common;

/// <summary>
/// Formats inventory quantities cleanly without unnecessary trailing decimal zeros
/// while preserving up to 4 fractional digits so historical fractional balances are never hidden.
/// </summary>
public static class QuantityFormatting
{
    public static string Format(decimal value)
    {
        var normalized = value == 0m ? 0m : value;
        return normalized.ToString("#,##0.####", CultureInfo.InvariantCulture);
    }
}

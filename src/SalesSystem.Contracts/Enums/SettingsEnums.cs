namespace SalesSystem.Contracts.Enums;

/// <summary>
/// Financial year configuration mode: Standard (Jan 1 - Dec 31) or user-defined Custom period.
/// </summary>
public enum FinancialYearMode
{
    Standard = 1,
    Custom = 2
}

/// <summary>
/// Controls whether the currency symbol renders before or after the numeric amount.
/// </summary>
public enum CurrencySymbolPosition
{
    BeforeAmount = 1,
    AfterAmount = 2
}

/// <summary>
/// Controls the digit script used for numeric formatting.
/// </summary>
public enum NumberFormatMode
{
    Latin = 1,
    ArabicIndic = 2
}

/// <summary>
/// Language selection for printed/exported documents.
/// </summary>
public enum DocumentOutputLanguage
{
    FollowUi = 1,
    Arabic = 2,
    English = 3
}

/// <summary>
/// Paper layout size for invoice printouts.
/// </summary>
public enum InvoicePaperSize
{
    A4 = 1,
    A5 = 2,
    Thermal80mm = 3
}

/// <summary>
/// Policy applied when selling or dispatching batches past their expiration date.
/// </summary>
public enum ProductExpiryPolicy
{
    WarnAndAllow = 1,
    BlockExpiredSales = 2,
    Ignore = 3
}

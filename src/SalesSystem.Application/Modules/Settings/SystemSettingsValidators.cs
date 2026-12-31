using FluentValidation;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Settings;

namespace SalesSystem.Application.Modules.Settings;

public sealed class UpdateSystemSettingsValidator : AbstractValidator<UpdateSystemSettingsRequest>
{
    public UpdateSystemSettingsValidator()
    {
        // 1. Company Information
        RuleFor(x => x.CompanyNameAr).NotEmpty().MaximumLength(200);
        RuleFor(x => x.CompanyNameEn).NotEmpty().MaximumLength(200);
        RuleFor(x => x.CompanyAddressAr).MaximumLength(500);
        RuleFor(x => x.CompanyAddressEn).MaximumLength(500);
        RuleFor(x => x.PrimaryPhone).MaximumLength(50);
        RuleFor(x => x.SecondaryPhone).MaximumLength(50);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email)).MaximumLength(150);
        RuleFor(x => x.Website)
            .MaximumLength(200)
            .Must(BeValidHttpUrl)
            .When(x => !string.IsNullOrWhiteSpace(x.Website))
            .WithMessage("Website must be a valid http:// or https:// URL.");
        RuleFor(x => x.TaxRegistrationNumber).MaximumLength(100);

        When(x => !x.ClearLogo && !string.IsNullOrWhiteSpace(x.LogoBase64), () =>
        {
            RuleFor(x => x)
                .Must(req => SettingsFormattingHelper.ValidateAndDecodeLogo(req.LogoBase64, req.LogoContentType).IsValid)
                .WithMessage(req => SettingsFormattingHelper.ValidateAndDecodeLogo(req.LogoBase64, req.LogoContentType).ErrorMessage ?? "Invalid logo file.");
        });

        // 2 & 3. Financial & Financial Year
        RuleFor(x => x.CurrencyCode).NotEmpty().MaximumLength(10);
        RuleFor(x => x.CurrencyNameAr).NotEmpty().MaximumLength(50);
        RuleFor(x => x.CurrencyNameEn).NotEmpty().MaximumLength(50);
        RuleFor(x => x.CurrencySymbol).NotEmpty().MaximumLength(15);
        RuleFor(x => x.CurrencyDecimalPlaces).InclusiveBetween(0, 4);
        RuleFor(x => x.CurrencySymbolPosition).IsInEnum();
        RuleFor(x => x.FinancialYearMode).IsInEnum();
        RuleFor(x => x.FinancialYearStartDate)
            .Must(d => d.Year >= 2000 && d.Year <= 2100)
            .WithMessage("Financial year start date must fall between years 2000 and 2100.");

        When(x => x.FinancialYearMode == FinancialYearMode.Custom, () =>
        {
            RuleFor(x => x.FinancialYearEndDate)
                .GreaterThan(x => x.FinancialYearStartDate)
                .WithMessage("Financial year end date must be after start date.")
                .Must((req, end) => end.DayNumber - req.FinancialYearStartDate.DayNumber <= 731)
                .WithMessage("Custom financial year cannot exceed 24 months.");
        });

        // 4. Tax Settings
        RuleFor(x => x.DefaultTaxRate).InclusiveBetween(0m, 100m);

        // 5 & 9. Localization & Preferences
        RuleFor(x => x.DefaultLanguage)
            .Must(lang => SettingsFormattingHelper.SupportedLanguages.Contains(lang))
            .WithMessage("Default language must be 'ar' or 'en'.");
        RuleFor(x => x.DateFormat)
            .Must(fmt => SettingsFormattingHelper.SupportedDateFormats.Contains(fmt))
            .WithMessage("Date format must be dd/MM/yyyy, yyyy-MM-dd, or MM/dd/yyyy.");
        RuleFor(x => x.BusinessTimeZoneId)
            .MaximumLength(64)
            .Must(tz => tz is null || BusinessTimeZoneResolver.IsValidTimeZone(tz))
            .WithMessage("Invalid business timezone ID. Silent UTC fallback is not permitted.");
        RuleFor(x => x.NumberFormatMode).IsInEnum();
        RuleFor(x => x.DocumentOutputLanguage).IsInEnum();
        RuleFor(x => x.DefaultPageSize).InclusiveBetween(10, 100);

        // 6. Invoice Settings
        RuleFor(x => x.SalesInvoicePrefix).NotEmpty().MaximumLength(20);
        RuleFor(x => x.PurchaseInvoicePrefix).NotEmpty().MaximumLength(20);
        RuleFor(x => x.SalesReturnPrefix).NotEmpty().MaximumLength(20);
        RuleFor(x => x.PurchaseReturnPrefix).NotEmpty().MaximumLength(20);
        RuleFor(x => x.InventoryTransferPrefix).NotEmpty().MaximumLength(20);
        RuleFor(x => x.ReceiptPrefix).NotEmpty().MaximumLength(20);
        RuleFor(x => x.PaymentPrefix).NotEmpty().MaximumLength(20);
        RuleFor(x => x.DocumentSequenceDigits).InclusiveBetween(4, 10);
        RuleFor(x => x.InvoicePaperSize).IsInEnum();
        RuleFor(x => x.InvoiceHeaderTextAr).MaximumLength(500);
        RuleFor(x => x.InvoiceHeaderTextEn).MaximumLength(500);
        RuleFor(x => x.InvoiceFooterTextAr).MaximumLength(500);
        RuleFor(x => x.InvoiceFooterTextEn).MaximumLength(500);

        // 7. Inventory Settings
        RuleFor(x => x.DefaultMinimumStockThreshold)
            .GreaterThanOrEqualTo(0m)
            .Must(t => t == decimal.Truncate(t)).WithMessage("Minimum stock threshold must be a whole number (integer).");
        RuleFor(x => x.ExpiryWarningDays).InclusiveBetween(1, 365);
        RuleFor(x => x.ExpiryPolicy).IsInEnum();

        // 8. Notification Settings
        RuleFor(x => x.NearExpiryReminderDays).InclusiveBetween(1, 365);
        RuleFor(x => x.OverdueBalanceReminderDays).InclusiveBetween(1, 365);
        RuleFor(x => x.NotificationRefreshMinutes).InclusiveBetween(1, 1440);

        RuleFor(x => x.RowVersion).NotEmpty();
    }

    private static bool BeValidHttpUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return true;
        return Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}

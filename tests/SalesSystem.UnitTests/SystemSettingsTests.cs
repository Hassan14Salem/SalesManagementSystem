using SalesSystem.Application.Common;
using SalesSystem.Application.Modules.Settings;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Settings;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Settings;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class SystemSettingsTests
{
    [Fact]
    public void CreateDefault_SetsZeroTaxAndStandardYearAndDefaultPagination()
    {
        var settings = SystemSetting.CreateDefault(2026);

        Assert.Equal(FinancialYearMode.Standard, settings.FinancialYearMode);
        Assert.Equal(new DateOnly(2026, 1, 1), settings.FinancialYearStartDate);
        Assert.Equal(new DateOnly(2026, 12, 31), settings.FinancialYearEndDate);
        Assert.False(settings.IsTaxEnabled);
        Assert.Equal(0.00m, settings.DefaultTaxRate);
        Assert.Equal(0.00m, settings.ResolveEffectiveTaxRate());
        Assert.Equal(20, settings.DefaultPageSize);
        Assert.False(settings.AllowNegativeStock);
        Assert.Equal(SystemSetting.DefaultBusinessTimeZoneId, settings.BusinessTimeZoneId);
    }

    [Fact]
    public void BusinessTimeZoneResolver_ResolvesEgyptAndNegativeOffsets_AndThrowsWithoutUtcFallbackOnInvalid()
    {
        var cairoFromIana = BusinessTimeZoneResolver.ResolveOrThrow("Africa/Cairo");
        var cairoFromWindows = BusinessTimeZoneResolver.ResolveOrThrow("Egypt Standard Time");
        Assert.NotNull(cairoFromIana);
        Assert.NotNull(cairoFromWindows);

        // 2026-12-16 22:30 UTC is 2026-12-17 00:30 in Africa/Cairo (UTC+2 in winter)
        var utcLateEvening = new DateTimeOffset(2026, 12, 16, 22, 30, 0, TimeSpan.Zero);
        Assert.Equal(new DateOnly(2026, 12, 17), BusinessTimeZoneResolver.ToBusinessDate(utcLateEvening, "Africa/Cairo"));
        Assert.Equal(new DateOnly(2026, 12, 17), BusinessTimeZoneResolver.ToBusinessDate(utcLateEvening, "Egypt Standard Time"));

        // Negative-offset timezone check: 2026-12-17 03:00 UTC is 2026-12-16 22:00 in America/New_York (EST UTC-5)
        var utcEarlyMorning = new DateTimeOffset(2026, 12, 17, 3, 0, 0, TimeSpan.Zero);
        Assert.Equal(new DateOnly(2026, 12, 16), BusinessTimeZoneResolver.ToBusinessDate(utcEarlyMorning, "America/New_York"));

        Assert.False(BusinessTimeZoneResolver.IsValidTimeZone(""));
        Assert.False(BusinessTimeZoneResolver.IsValidTimeZone("   "));
        Assert.False(BusinessTimeZoneResolver.IsValidTimeZone("Invalid/Zone_Does_Not_Exist"));

        Assert.Throws<InvalidOperationException>(() => BusinessTimeZoneResolver.ResolveOrThrow(""));
        Assert.Throws<InvalidOperationException>(() => BusinessTimeZoneResolver.ResolveOrThrow("Invalid/Zone_Does_Not_Exist"));
    }

    [Fact]
    public void UpdateValidator_RejectsInvalidBusinessTimeZoneId()
    {
        var validator = new UpdateSystemSettingsValidator();
        var invalid = CreateValidRequest() with { BusinessTimeZoneId = "Invalid/NoSuchZone" };
        var res = validator.Validate(invalid);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(UpdateSystemSettingsRequest.BusinessTimeZoneId));

        var valid = CreateValidRequest() with { BusinessTimeZoneId = "Africa/Cairo" };
        Assert.True(validator.Validate(valid).IsValid);
    }

    [Fact]
    public void ConfigureFinancialYear_StandardSnapsToJan1ThroughDec31_AndCustomValidatesRange()
    {
        var settings = SystemSetting.CreateDefault(2026);
        settings.ConfigureFinancialYear(FinancialYearMode.Standard, new DateOnly(2027, 5, 14), new DateOnly(2027, 8, 1));

        Assert.Equal(FinancialYearMode.Standard, settings.FinancialYearMode);
        Assert.Equal(new DateOnly(2027, 1, 1), settings.FinancialYearStartDate);
        Assert.Equal(new DateOnly(2027, 12, 31), settings.FinancialYearEndDate);

        Assert.Throws<DomainException>(() =>
            settings.ConfigureFinancialYear(FinancialYearMode.Custom, new DateOnly(2027, 6, 1), new DateOnly(2027, 6, 1)));

        Assert.Throws<DomainException>(() =>
            settings.ConfigureFinancialYear(FinancialYearMode.Custom, new DateOnly(2026, 1, 1), new DateOnly(2028, 6, 1)));
    }

    [Fact]
    public void FormattingHelpers_FormatCurrencyDatesDocumentNumbersAndValidatePngMagicBytes()
    {
        Assert.Equal("EGP 1,250.50", SettingsFormattingHelper.FormatCurrency(
            1250.5m, "EGP", 2, CurrencySymbolPosition.BeforeAmount, NumberFormatMode.Latin));

        Assert.Equal("١,٢٥٠.٥٠ ج.م", SettingsFormattingHelper.FormatCurrency(
            1250.5m, "ج.م", 2, CurrencySymbolPosition.AfterAmount, NumberFormatMode.ArabicIndic));

        Assert.Equal("INV-2026-000042", SettingsFormattingHelper.FormatDocumentNumber("INV-", 2026, true, 42, 6));
        Assert.Equal("INV-000042", SettingsFormattingHelper.FormatDocumentNumber("INV-", 2026, false, 42, 6));

        var fakePngBase64 = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("not a png image"));
        var invalidLogo = SettingsFormattingHelper.ValidateAndDecodeLogo(fakePngBase64, "image/png");
        Assert.False(invalidLogo.IsValid);

        byte[] minimalPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00];
        var validLogo = SettingsFormattingHelper.ValidateAndDecodeLogo(Convert.ToBase64String(minimalPng), "image/png");
        Assert.True(validLogo.IsValid);
        Assert.Equal("image/png", validLogo.NormalizedContentType);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100.5)]
    public void UpdateValidator_RejectsOutOfRangeTaxRate(decimal taxRate)
    {
        var validator = new UpdateSystemSettingsValidator();
        var request = CreateValidRequest() with { DefaultTaxRate = taxRate };
        var result = validator.Validate(request);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(UpdateSystemSettingsRequest.DefaultTaxRate));
    }

    [Fact]
    public void UpdateValidator_RejectsInvalidCustomFinancialYearAndPageSizeAndLanguage()
    {
        var validator = new UpdateSystemSettingsValidator();
        var request = CreateValidRequest() with
        {
            FinancialYearMode = FinancialYearMode.Custom,
            FinancialYearStartDate = new DateOnly(2026, 7, 1),
            FinancialYearEndDate = new DateOnly(2026, 6, 30),
            DefaultPageSize = 5,
            DefaultLanguage = "fr"
        };

        var result = validator.Validate(request);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(UpdateSystemSettingsRequest.FinancialYearEndDate));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(UpdateSystemSettingsRequest.DefaultPageSize));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(UpdateSystemSettingsRequest.DefaultLanguage));
    }

    private static UpdateSystemSettingsRequest CreateValidRequest() => new(
        "الشركة", "Company", null, null, false,
        "العنوان", "Address", "0100000000", null, "info@example.com", "https://example.com", "123-456-789",
        "EGP", "جنيه مصري", "Egyptian Pound", "EGP", 2, CurrencySymbolPosition.AfterAmount,
        FinancialYearMode.Standard, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
        false, 0m, false,
        "ar", "dd/MM/yyyy", NumberFormatMode.Latin, DocumentOutputLanguage.FollowUi,
        20, false, true,
        "INV-", "PUR-", "SR-", "PR-", "TRN-", "REC-", "PAY-", 6, true,
        true, true, true, true, true, InvoicePaperSize.A4,
        null, null, null, null,
        false, true, 5m, true, 30, ProductExpiryPolicy.WarnAndAllow,
        true, true, true, true, true, 30, 15, 15,
        [1, 0, 0, 0]);
}

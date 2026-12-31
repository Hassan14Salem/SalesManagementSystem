using SalesSystem.Application.Common;
using SalesSystem.Application.Modules.SystemOperations;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.SystemOperations;
using SalesSystem.Domain.Entities.SystemOperations;
using Xunit;

namespace SalesSystem.UnitTests.SystemOperations;

public class SystemOperationsUnitTests
{
    [Fact]
    public void DocumentNumbering_FormatCandidate_WithYear_ProducesCorrectFormat()
    {
        var result = SettingsFormattingHelper.FormatDocumentNumber(
            prefix: "INV-",
            year: 2026,
            includeYear: true,
            sequenceNumber: 42,
            digits: 6);

        Assert.Equal("INV-2026-000042", result);
    }

    [Fact]
    public void DocumentNumbering_FormatCandidate_WithoutYear_ProducesCorrectFormat()
    {
        var result = SettingsFormattingHelper.FormatDocumentNumber(
            prefix: "PUR-",
            year: 2026,
            includeYear: false,
            sequenceNumber: 5,
            digits: 4);

        Assert.Equal("PUR-0005", result);
    }

    [Fact]
    public void DocumentNumbering_FormatCandidate_DigitsClamping_RespectsBoundaries()
    {
        // Digits clamped between 4 and 10
        var resultMin = SettingsFormattingHelper.FormatDocumentNumber("GR-", 2026, false, 1, 2);
        Assert.Equal("GR-0001", resultMin); // clamped to 4 digits

        var resultMax = SettingsFormattingHelper.FormatDocumentNumber("EXP-", 2026, false, 1, 15);
        Assert.Equal("EXP-0000000001", resultMax); // clamped to 10 digits
    }

    [Fact]
    public void AuditLogFilterValidator_ValidRequest_Passes()
    {
        var validator = new AuditLogFilterValidator();
        var request = new AuditLogFilterRequest
        {
            PageNumber = 1,
            PageSize = 20
        };

        var result = validator.Validate(request);
        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(-1, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public void AuditLogFilterValidator_InvalidPaging_Fails(int pageNumber, int pageSize)
    {
        var validator = new AuditLogFilterValidator();
        var request = new AuditLogFilterRequest
        {
            PageNumber = pageNumber,
            PageSize = pageSize
        };

        var result = validator.Validate(request);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void UpdateDocumentSequenceValidator_ValidRequest_Passes()
    {
        var validator = new UpdateDocumentSequenceValidator();
        var request = new UpdateDocumentSequenceRequest(
            Prefix: "INV-",
            Digits: 6,
            IncludeYear: true,
            NextSequence: 100);

        var result = validator.Validate(request);
        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("", 6, 10L)] // Empty prefix
    [InlineData("INV-", 3, 10L)] // Digits < 4
    [InlineData("INV-", 11, 10L)] // Digits > 10
    [InlineData("INV-", 6, -1L)] // Negative next sequence
    public void UpdateDocumentSequenceValidator_InvalidRequest_Fails(string prefix, int digits, long nextSeq)
    {
        var validator = new UpdateDocumentSequenceValidator();
        var request = new UpdateDocumentSequenceRequest(
            Prefix: prefix,
            Digits: digits,
            IncludeYear: true,
            NextSequence: nextSeq);

        var result = validator.Validate(request);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void RestoreBackupValidator_RequiresExactWord_RESTORE()
    {
        var validator = new RestoreBackupValidator();

        var valid = new RestoreBackupRequest("C:\\backups\\backup.bak", "RESTORE");
        Assert.True(validator.Validate(valid).IsValid);

        var invalid = new RestoreBackupRequest("C:\\backups\\backup.bak", "restore");
        Assert.False(validator.Validate(invalid).IsValid);

        var empty = new RestoreBackupRequest("C:\\backups\\backup.bak", "");
        Assert.False(validator.Validate(empty).IsValid);
    }

    [Fact]
    public void CloseFinancialPeriodValidator_RequiresExactWord_CLOSE()
    {
        var validator = new CloseFinancialPeriodValidator();

        var valid = new CloseFinancialPeriodRequest(1, "All audited", "CLOSE");
        Assert.True(validator.Validate(valid).IsValid);

        var invalidText = new CloseFinancialPeriodRequest(1, "All audited", "close");
        Assert.False(validator.Validate(invalidText).IsValid);

        var invalidId = new CloseFinancialPeriodRequest(0, "All audited", "CLOSE");
        Assert.False(validator.Validate(invalidId).IsValid);
    }

    [Fact]
    public void FinancialPeriod_CoversDate_IdentifiesBoundariesCorrectly()
    {
        var period = new FinancialPeriod
        {
            Year = 2026,
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 12, 31),
            Status = FinancialPeriodStatus.Open
        };

        Assert.True(period.Covers(new DateOnly(2026, 1, 1)));
        Assert.True(period.Covers(new DateOnly(2026, 6, 15)));
        Assert.True(period.Covers(new DateOnly(2026, 12, 31)));

        Assert.False(period.Covers(new DateOnly(2025, 12, 31)));
        Assert.False(period.Covers(new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void ComputeNextPeriodDates_StandardCalendarYear_AdvancesToNextJanToDec()
    {
        var (nextStart, nextEnd) = FinancialClosingService.ComputeNextPeriodDates(
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        Assert.Equal(new DateOnly(2027, 1, 1), nextStart);
        Assert.Equal(new DateOnly(2027, 12, 31), nextEnd);
    }

    [Fact]
    public void ComputeNextPeriodDates_CustomFiscalCycle_PreservesAnnualSpan()
    {
        var (nextStart, nextEnd) = FinancialClosingService.ComputeNextPeriodDates(
            new DateOnly(2026, 7, 1), new DateOnly(2027, 6, 30));

        Assert.Equal(new DateOnly(2027, 7, 1), nextStart);
        Assert.Equal(new DateOnly(2028, 6, 30), nextEnd);
    }

    [Fact]
    public void ComputeNextPeriodDates_CustomCycleAcrossLeapDay_PreservesContiguousYearBoundary()
    {
        var (nextStart, nextEnd) = FinancialClosingService.ComputeNextPeriodDates(
            new DateOnly(2023, 3, 1), new DateOnly(2024, 2, 29));

        Assert.Equal(new DateOnly(2024, 3, 1), nextStart);
        Assert.Equal(new DateOnly(2025, 2, 28), nextEnd);
    }

    [Fact]
    public void ComputeNextPeriodDates_ShortCustomPeriod_PreservesDaySpan()
    {
        var (nextStart, nextEnd) = FinancialClosingService.ComputeNextPeriodDates(
            new DateOnly(2026, 7, 1), new DateOnly(2026, 12, 31));

        var originalSpan = new DateOnly(2026, 12, 31).DayNumber - new DateOnly(2026, 7, 1).DayNumber;
        Assert.Equal(new DateOnly(2027, 1, 1), nextStart);
        Assert.Equal(nextStart.AddDays(originalSpan), nextEnd);
    }
}

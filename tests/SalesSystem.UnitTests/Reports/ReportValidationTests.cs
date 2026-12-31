using FluentValidation.TestHelper;
using SalesSystem.Application.Modules.Reports;
using SalesSystem.Contracts.Reports;
using Xunit;

namespace SalesSystem.UnitTests.Reports;

public sealed class ReportValidationTests
{
    [Fact]
    public void RepresentativePerformanceFilter_DateRangeAndPagingValidation_Works()
    {
        var validator = new RepresentativePerformanceFilterValidator();

        var valid = new RepresentativePerformanceFilterRequest
        {
            FromDate = new DateOnly(2026, 1, 1),
            ToDate = new DateOnly(2026, 1, 31),
            PageNumber = 1,
            PageSize = 20
        };
        var validResult = validator.TestValidate(valid);
        validResult.ShouldNotHaveAnyValidationErrors();

        var invalidDate = new RepresentativePerformanceFilterRequest
        {
            FromDate = new DateOnly(2026, 2, 1),
            ToDate = new DateOnly(2026, 1, 1),
            PageNumber = 1,
            PageSize = 20
        };
        var invalidResult = validator.TestValidate(invalidDate);
        Assert.False(invalidResult.IsValid);

        var invalidPage = new RepresentativePerformanceFilterRequest
        {
            PageNumber = 0,
            PageSize = 20_000
        };
        var pageResult = validator.TestValidate(invalidPage);
        pageResult.ShouldHaveValidationErrorFor(x => x.PageNumber);
        pageResult.ShouldHaveValidationErrorFor(x => x.PageSize);
    }

    [Fact]
    public void CustomerPerformanceFilter_DateRangeValidation_Works()
    {
        var validator = new CustomerPerformanceFilterValidator();

        var valid = new CustomerPerformanceFilterRequest
        {
            FromDate = new DateOnly(2026, 1, 1),
            ToDate = new DateOnly(2026, 12, 31),
            PageSize = 50,
            PageNumber = 1
        };
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        var invalidDate = new CustomerPerformanceFilterRequest
        {
            FromDate = new DateOnly(2026, 5, 1),
            ToDate = new DateOnly(2026, 4, 30),
            PageNumber = 1,
            PageSize = 20
        };
        Assert.False(validator.TestValidate(invalidDate).IsValid);

        var invalidPage = new CustomerPerformanceFilterRequest
        {
            PageSize = 25_000
        };
        validator.TestValidate(invalidPage).ShouldHaveValidationErrorFor(x => x.PageSize);
    }

    [Fact]
    public void ProductPerformanceFilter_DateRangeAndPaging_Works()
    {
        var validator = new ProductPerformanceFilterValidator();

        var valid = new ProductPerformanceFilterRequest
        {
            PageNumber = 1,
            PageSize = 20,
            FromDate = new DateOnly(2026, 1, 1),
            ToDate = new DateOnly(2026, 1, 31)
        };
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        var invalidDate = new ProductPerformanceFilterRequest
        {
            FromDate = new DateOnly(2026, 6, 1),
            ToDate = new DateOnly(2026, 1, 1),
            PageNumber = 1,
            PageSize = 20
        };
        Assert.False(validator.TestValidate(invalidDate).IsValid);
    }

    [Fact]
    public void NonSellingProductsFilter_DateRangeAndPaging_Works()
    {
        var validator = new NonSellingProductsFilterValidator();

        var valid = new NonSellingProductsFilterRequest
        {
            PageNumber = 1,
            PageSize = 20,
            FromDate = new DateOnly(2026, 1, 1),
            ToDate = new DateOnly(2026, 1, 31),
            ReportType = NonSellingReportType.NotSoldDuringPeriod
        };
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        var invalidDate = new NonSellingProductsFilterRequest
        {
            FromDate = new DateOnly(2026, 6, 1),
            ToDate = new DateOnly(2026, 1, 1),
            PageNumber = 1,
            PageSize = 20
        };
        Assert.False(validator.TestValidate(invalidDate).IsValid);

        var invalidPage = new NonSellingProductsFilterRequest
        {
            PageNumber = 0,
            PageSize = 25000
        };
        var res = validator.TestValidate(invalidPage);
        res.ShouldHaveValidationErrorFor(x => x.PageNumber);
        res.ShouldHaveValidationErrorFor(x => x.PageSize);
    }

    [Fact]
    public void SalesReportFilter_Validations_Work()
    {
        var validator = new SalesReportFilterValidator();

        var valid = new SalesReportFilterRequest
        {
            PageNumber = 1,
            PageSize = 100,
            FromDate = new DateOnly(2026, 1, 1),
            ToDate = new DateOnly(2026, 1, 31)
        };
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        var invalidDate = new SalesReportFilterRequest
        {
            FromDate = new DateOnly(2026, 5, 1),
            ToDate = new DateOnly(2026, 1, 1),
            PageNumber = 1,
            PageSize = 20
        };
        Assert.False(validator.TestValidate(invalidDate).IsValid);
    }

    [Fact]
    public void PurchasesReportFilter_Validations_Work()
    {
        var validator = new PurchasesReportFilterValidator();

        var valid = new PurchasesReportFilterRequest
        {
            PageNumber = 1,
            PageSize = 20
        };
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        var invalidDates = new PurchasesReportFilterRequest
        {
            FromDate = new DateOnly(2026, 6, 1),
            ToDate = new DateOnly(2026, 5, 31),
            PageNumber = 1,
            PageSize = 20
        };
        Assert.False(validator.TestValidate(invalidDates).IsValid);
    }

    [Fact]
    public void InventoryReportFilter_Validations_Work()
    {
        var validator = new InventoryReportFilterValidator();

        var valid = new InventoryReportFilterRequest
        {
            WarehouseId = 1,
            CategoryId = 2,
            PageNumber = 1,
            PageSize = 50
        };
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        var invalidPageSize = new InventoryReportFilterRequest
        {
            PageSize = 0,
            PageNumber = 1
        };
        validator.TestValidate(invalidPageSize).ShouldHaveValidationErrorFor(x => x.PageSize);
    }

    [Fact]
    public void PartyBalancesReportFilter_Validations_Work()
    {
        var validator = new PartyBalancesReportFilterValidator();

        var valid = new PartyBalancesReportFilterRequest
        {
            PartyType = PartyType.Customer,
            PageNumber = 1,
            PageSize = 20
        };
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        var invalidDates = new PartyBalancesReportFilterRequest
        {
            PartyType = PartyType.Supplier,
            FromDate = new DateOnly(2026, 3, 1),
            ToDate = new DateOnly(2026, 2, 1),
            PageNumber = 1,
            PageSize = 20
        };
        Assert.False(validator.TestValidate(invalidDates).IsValid);
    }

    [Fact]
    public void CashAndBankReportFilter_Validations_Work()
    {
        var validator = new CashAndBankReportFilterValidator();

        var valid = new CashAndBankReportFilterRequest
        {
            PageNumber = 1,
            PageSize = 20
        };
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        var invalidDates = new CashAndBankReportFilterRequest
        {
            FromDate = new DateOnly(2026, 8, 1),
            ToDate = new DateOnly(2026, 7, 1),
            PageNumber = 1,
            PageSize = 20
        };
        Assert.False(validator.TestValidate(invalidDates).IsValid);
    }

    [Fact]
    public void ExpensesReportFilter_Validations_Work()
    {
        var validator = new ExpensesReportFilterValidator();

        var valid = new ExpensesReportFilterRequest
        {
            PageNumber = 1,
            PageSize = 20
        };
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        var invalidDate = new ExpensesReportFilterRequest
        {
            FromDate = new DateOnly(2026, 12, 1),
            ToDate = new DateOnly(2026, 1, 1),
            PageNumber = 1,
            PageSize = 20
        };
        Assert.False(validator.TestValidate(invalidDate).IsValid);
    }

    [Fact]
    public void MasterDataSummaryFilter_Validations_Work()
    {
        var validator = new MasterDataSummaryFilterValidator();

        var valid = new MasterDataSummaryFilterRequest
        {
            PageNumber = 1,
            PageSize = 20
        };
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();
    }
}

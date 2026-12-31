using FluentValidation;
using SalesSystem.Contracts.Reports;

namespace SalesSystem.Application.Modules.Reports;

public sealed class RepresentativePerformanceFilterValidator : AbstractValidator<RepresentativePerformanceFilterRequest>
{
    public RepresentativePerformanceFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 10_000);
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate <= x.ToDate)
            .WithMessage("From date cannot be after To date.");
    }
}

public sealed class CustomerPerformanceFilterValidator : AbstractValidator<CustomerPerformanceFilterRequest>
{
    public CustomerPerformanceFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 10_000);
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate <= x.ToDate)
            .WithMessage("From date cannot be after To date.");
    }
}

public sealed class ProductPerformanceFilterValidator : AbstractValidator<ProductPerformanceFilterRequest>
{
    public ProductPerformanceFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 10_000);
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate <= x.ToDate)
            .WithMessage("From date cannot be after To date.");
    }
}

public sealed class SalesReportFilterValidator : AbstractValidator<SalesReportFilterRequest>
{
    public SalesReportFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 10_000);
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate <= x.ToDate)
            .WithMessage("From date cannot be after To date.");
    }
}

public sealed class PurchasesReportFilterValidator : AbstractValidator<PurchasesReportFilterRequest>
{
    public PurchasesReportFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 10_000);
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate <= x.ToDate)
            .WithMessage("From date cannot be after To date.");
    }
}

public sealed class InventoryReportFilterValidator : AbstractValidator<InventoryReportFilterRequest>
{
    public InventoryReportFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 10_000);
    }
}

public sealed class PartyBalancesReportFilterValidator : AbstractValidator<PartyBalancesReportFilterRequest>
{
    public PartyBalancesReportFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 10_000);
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate <= x.ToDate)
            .WithMessage("From date cannot be after To date.");
    }
}

public sealed class CashAndBankReportFilterValidator : AbstractValidator<CashAndBankReportFilterRequest>
{
    public CashAndBankReportFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 10_000);
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate <= x.ToDate)
            .WithMessage("From date cannot be after To date.");
    }
}

public sealed class ExpensesReportFilterValidator : AbstractValidator<ExpensesReportFilterRequest>
{
    public ExpensesReportFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 10_000);
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate <= x.ToDate)
            .WithMessage("From date cannot be after To date.");
    }
}

public sealed class MasterDataSummaryFilterValidator : AbstractValidator<MasterDataSummaryFilterRequest>
{
    public MasterDataSummaryFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 10_000);
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate <= x.ToDate)
            .WithMessage("From date cannot be after To date.");
    }
}

public sealed class NonSellingProductsFilterValidator : AbstractValidator<NonSellingProductsFilterRequest>
{
    public NonSellingProductsFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 10_000);
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate <= x.ToDate)
            .WithMessage("From date cannot be after To date.");
    }
}

public sealed class VehiclePerformanceFilterValidator : AbstractValidator<VehiclePerformanceFilterRequest>
{
    public VehiclePerformanceFilterValidator()
    {
        RuleFor(x => x.VehicleId).GreaterThan(0).WithMessage("Vehicle is required.");
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 10_000);
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate <= x.ToDate)
            .WithMessage("From date cannot be after To date.");
    }
}

public sealed class CustomersWithoutCollectionsFilterValidator : AbstractValidator<CustomersWithoutCollectionsFilterRequest>
{
    public CustomersWithoutCollectionsFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 10_000);
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate <= x.ToDate)
            .WithMessage("From date cannot be after To date.");
    }
}

public sealed class InactiveCustomersFilterValidator : AbstractValidator<InactiveCustomersFilterRequest>
{
    public InactiveCustomersFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 10_000);
        RuleFor(x => x.InactivityDays)
            .Must(d => d is 30 or 60 or 90)
            .WithMessage("Inactivity period must be 30, 60, or 90 days.");
    }
}

public sealed class NewCustomersByRepresentativeFilterValidator : AbstractValidator<NewCustomersByRepresentativeFilterRequest>
{
    public NewCustomersByRepresentativeFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 10_000);
        RuleFor(x => x.FinancialYear)
            .InclusiveBetween(2000, 2100)
            .When(x => x.FinancialYear.HasValue)
            .WithMessage("Financial year must be between 2000 and 2100.");
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate <= x.ToDate)
            .WithMessage("From date cannot be after To date.");
    }
}

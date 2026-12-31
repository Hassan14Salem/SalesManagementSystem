using FluentValidation;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Sales;

namespace SalesSystem.Application.Modules.Sales;

internal sealed class SalesInvoiceLineRequestValidator : AbstractValidator<SalesInvoiceLineRequest>
{
    public SalesInvoiceLineRequestValidator()
    {
        RuleFor(x => x.ProductId).GreaterThan(0);
        RuleFor(x => x.UnitId).GreaterThan(0);
        RuleFor(x => x.Quantity).MustBeIntegerQuantity();
        RuleFor(x => x.UnitPrice).GreaterThanOrEqualTo(0m);
        RuleFor(x => x.DiscountType).IsInEnum();
        RuleFor(x => x.DiscountValue).GreaterThanOrEqualTo(0m);
        RuleFor(x => x.DiscountValue)
            .LessThanOrEqualTo(100m)
            .When(x => x.DiscountType == DiscountType.Percentage)
            .WithMessage("Percentage discount cannot exceed 100%.");
        RuleFor(x => x)
            .Must(x => x.DiscountType != DiscountType.FixedAmount || x.DiscountValue <= x.Quantity * x.UnitPrice)
            .WithMessage("Line discount cannot exceed gross line total.");
        RuleFor(x => x.Notes).MaximumLength(500);
    }
}

internal sealed class SalesInvoiceExpenseRequestValidator : AbstractValidator<SalesInvoiceExpenseRequest>
{
    public SalesInvoiceExpenseRequestValidator()
    {
        RuleFor(x => x.ExpenseType).IsInEnum();
        RuleFor(x => x.Description).NotEmpty().MaximumLength(300);
        RuleFor(x => x.Amount).GreaterThanOrEqualTo(0m);
    }
}

internal sealed class SalesReturnLineRequestValidator : AbstractValidator<SalesReturnLineRequest>
{
    public SalesReturnLineRequestValidator()
    {
        RuleFor(x => x.SalesInvoiceLineId).GreaterThan(0);
        RuleFor(x => x.Quantity).MustBeIntegerQuantity();
        RuleFor(x => x.StockStatus)
            .IsInEnum()
            .Must(s => s is StockStatus.Available or StockStatus.Damaged or StockStatus.Expired)
            .WithMessage("Returned stock status must be Available, Damaged, or Expired.");
        RuleFor(x => x.Reason).MaximumLength(300);
        RuleFor(x => x.Notes).MaximumLength(500);
    }
}

public sealed class CreateSalesInvoiceRequestValidator : AbstractValidator<CreateSalesInvoiceRequest>
{
    public CreateSalesInvoiceRequestValidator()
    {
        RuleFor(x => x.CustomerId).GreaterThan(0);
        RuleFor(x => x.SalesRepresentativeId)
            .NotNull()
            .WithMessage("Sales representative is required.")
            .GreaterThan(0)
            .WithMessage("A valid sales representative must be selected.");
        RuleFor(x => x.WarehouseId).GreaterThan(0);
        RuleFor(x => x.InvoiceNumber).MaximumLength(60);
        RuleFor(x => x.HeaderDiscountType).IsInEnum();
        RuleFor(x => x.HeaderDiscountValue).GreaterThanOrEqualTo(0m);
        RuleFor(x => x.HeaderDiscountValue)
            .LessThanOrEqualTo(100m)
            .When(x => x.HeaderDiscountType == DiscountType.Percentage)
            .WithMessage("Header percentage discount cannot exceed 100%.");
        RuleFor(x => x.TaxRateOverride)
            .InclusiveBetween(0m, 100m)
            .When(x => x.TaxRateOverride.HasValue);
        RuleFor(x => x.PaymentType).IsInEnum();
        RuleFor(x => x.PaidAmount).GreaterThanOrEqualTo(0m);
        RuleFor(x => x.BankAccountName).MaximumLength(200);
        RuleFor(x => x.PaymentReference).MaximumLength(120);
        RuleFor(x => x.Notes).MaximumLength(1000);

        When(x => x.PaymentType != SalesPaymentType.Credit, () =>
        {
            RuleFor(x => x.PaymentMethod).NotNull().IsInEnum();
            RuleFor(x => x.PaymentAccountType).NotNull().IsInEnum();
            RuleFor(x => x.BankAccountName)
                .Must((x, name) => x.PaymentAccountType != PaymentAccountType.BankAccount || x.BankAccountId > 0 || !string.IsNullOrWhiteSpace(name))
                .WithMessage("Bank account must be selected when receiving into a bank account.");
        });

        When(x => x.PaymentType == SalesPaymentType.Partial, () =>
        {
            RuleFor(x => x.PaidAmount).GreaterThan(0m)
                .WithMessage("Partial payment requires a positive paid amount.");
        });

        RuleFor(x => x.Lines).NotEmpty().WithMessage("At least one sales invoice line is required.");
        RuleForEach(x => x.Lines).SetValidator(new SalesInvoiceLineRequestValidator());
        RuleForEach(x => x.Expenses).SetValidator(new SalesInvoiceExpenseRequestValidator());
    }
}

public sealed class UpdateSalesInvoiceRequestValidator : AbstractValidator<UpdateSalesInvoiceRequest>
{
    public UpdateSalesInvoiceRequestValidator()
    {
        RuleFor(x => x.CustomerId).GreaterThan(0);
        RuleFor(x => x.SalesRepresentativeId)
            .NotNull()
            .WithMessage("Sales representative is required.")
            .GreaterThan(0)
            .WithMessage("A valid sales representative must be selected.");
        RuleFor(x => x.WarehouseId).GreaterThan(0);
        RuleFor(x => x.HeaderDiscountType).IsInEnum();
        RuleFor(x => x.HeaderDiscountValue).GreaterThanOrEqualTo(0m);
        RuleFor(x => x.HeaderDiscountValue)
            .LessThanOrEqualTo(100m)
            .When(x => x.HeaderDiscountType == DiscountType.Percentage)
            .WithMessage("Header percentage discount cannot exceed 100%.");
        RuleFor(x => x.TaxRateOverride)
            .InclusiveBetween(0m, 100m)
            .When(x => x.TaxRateOverride.HasValue);
        RuleFor(x => x.PaymentType).IsInEnum();
        RuleFor(x => x.PaidAmount).GreaterThanOrEqualTo(0m);
        RuleFor(x => x.BankAccountName).MaximumLength(200);
        RuleFor(x => x.PaymentReference).MaximumLength(120);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.RowVersion).NotEmpty();

        When(x => x.PaymentType != SalesPaymentType.Credit, () =>
        {
            RuleFor(x => x.PaymentMethod).NotNull().IsInEnum();
            RuleFor(x => x.PaymentAccountType).NotNull().IsInEnum();
            RuleFor(x => x.BankAccountName)
                .Must((x, name) => x.PaymentAccountType != PaymentAccountType.BankAccount || x.BankAccountId > 0 || !string.IsNullOrWhiteSpace(name))
                .WithMessage("Bank account must be selected when receiving into a bank account.");
        });

        When(x => x.PaymentType == SalesPaymentType.Partial, () =>
        {
            RuleFor(x => x.PaidAmount).GreaterThan(0m)
                .WithMessage("Partial payment requires a positive paid amount.");
        });

        RuleFor(x => x.Lines).NotEmpty().WithMessage("At least one sales invoice line is required.");
        RuleForEach(x => x.Lines).SetValidator(new SalesInvoiceLineRequestValidator());
        RuleForEach(x => x.Expenses).SetValidator(new SalesInvoiceExpenseRequestValidator());
    }
}

public sealed class CreateSalesReturnRequestValidator : AbstractValidator<CreateSalesReturnRequest>
{
    public CreateSalesReturnRequestValidator()
    {
        RuleFor(x => x.SalesInvoiceId).GreaterThan(0);
        RuleFor(x => x.ReturnWarehouseId).GreaterThan(0).When(x => x.ReturnWarehouseId.HasValue);
        RuleFor(x => x.ReturnNumber).MaximumLength(60);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(300);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("At least one return line is required.");
        RuleForEach(x => x.Lines).SetValidator(new SalesReturnLineRequestValidator());
    }
}

public sealed class SalesInvoiceFilterRequestValidator : PagedRequestValidator<SalesInvoiceFilterRequest>
{
    public SalesInvoiceFilterRequestValidator()
    {
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate.Value <= x.ToDate.Value)
            .WithMessage("FromDate cannot be after ToDate.");
    }
}

public sealed class SalesReturnFilterRequestValidator : PagedRequestValidator<SalesReturnFilterRequest>
{
    public SalesReturnFilterRequestValidator()
    {
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate.Value <= x.ToDate.Value)
            .WithMessage("FromDate cannot be after ToDate.");
    }
}

public sealed class CustomerBalanceFilterRequestValidator : PagedRequestValidator<CustomerBalanceFilterRequest>;

public sealed class CustomerTransactionFilterRequestValidator : PagedRequestValidator<CustomerTransactionFilterRequest>
{
    public CustomerTransactionFilterRequestValidator()
    {
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate.Value <= x.ToDate.Value)
            .WithMessage("FromDate cannot be after ToDate.");
    }
}

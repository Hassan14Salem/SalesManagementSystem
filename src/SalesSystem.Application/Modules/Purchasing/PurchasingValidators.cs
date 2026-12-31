using FluentValidation;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.Purchasing;

namespace SalesSystem.Application.Modules.Purchasing;

internal sealed class PurchaseInvoiceLineRequestValidator : AbstractValidator<PurchaseInvoiceLineRequest>
{
    public PurchaseInvoiceLineRequestValidator()
    {
        RuleFor(x => x.ProductId).GreaterThan(0);
        RuleFor(x => x.UnitId).GreaterThan(0);
        RuleFor(x => x.Quantity).MustBeIntegerQuantity();
        RuleFor(x => x.UnitPrice).GreaterThanOrEqualTo(0m);
        RuleFor(x => x.DiscountAmount).GreaterThanOrEqualTo(0m);
        RuleFor(x => x)
            .Must(x => x.DiscountAmount <= x.Quantity * x.UnitPrice)
            .WithMessage("Line discount cannot exceed gross line total.");
        RuleFor(x => x.Notes).MaximumLength(500);
    }
}

internal sealed class PurchaseInvoiceExpenseRequestValidator : AbstractValidator<PurchaseInvoiceExpenseRequest>
{
    public PurchaseInvoiceExpenseRequestValidator()
    {
        RuleFor(x => x.ExpenseType).IsInEnum();
        RuleFor(x => x.Description).NotEmpty().MaximumLength(300);
        RuleFor(x => x.Amount).GreaterThanOrEqualTo(0m);
    }
}

internal sealed class PurchaseReturnLineRequestValidator : AbstractValidator<PurchaseReturnLineRequest>
{
    public PurchaseReturnLineRequestValidator()
    {
        RuleFor(x => x.PurchaseInvoiceLineId).GreaterThan(0);
        RuleFor(x => x.Quantity).MustBeIntegerQuantity();
        RuleFor(x => x.StockStatus)
            .IsInEnum()
            .Must(s => s is StockStatus.Available or StockStatus.Damaged or StockStatus.Expired)
            .WithMessage("Purchase return stock status must be Available, Damaged, or Expired.");
        RuleFor(x => x.Reason).MaximumLength(300);
        RuleFor(x => x.Notes).MaximumLength(500);
    }
}

public sealed class CreatePurchaseInvoiceRequestValidator : AbstractValidator<CreatePurchaseInvoiceRequest>
{
    public CreatePurchaseInvoiceRequestValidator()
    {
        RuleFor(x => x.SupplierId).GreaterThan(0);
        RuleFor(x => x.InvoiceNumber).MaximumLength(60);
        RuleFor(x => x.WarehouseId).GreaterThan(0);
        RuleFor(x => x.HeaderDiscountAmount).GreaterThanOrEqualTo(0m);
        RuleFor(x => x.TaxRateOverride)
            .InclusiveBetween(0m, 100m)
            .When(x => x.TaxRateOverride.HasValue);
        RuleFor(x => x.PaymentType).IsInEnum();
        RuleFor(x => x.PaidAmount).GreaterThanOrEqualTo(0m);
        RuleFor(x => x.BankAccountName).MaximumLength(200);
        RuleFor(x => x.PaymentReference).MaximumLength(120);
        RuleFor(x => x.Notes).MaximumLength(1000);

        When(x => x.PaymentType != PurchasePaymentType.Credit, () =>
        {
            RuleFor(x => x.PaymentMethod).NotNull().IsInEnum();
            RuleFor(x => x.PaymentAccountType).NotNull().IsInEnum();
            RuleFor(x => x.BankAccountName)
                .Must((x, name) => x.PaymentAccountType != PaymentAccountType.BankAccount || x.BankAccountId > 0 || !string.IsNullOrWhiteSpace(name))
                .WithMessage("Bank account must be selected when paying from a bank account.");
        });

        When(x => x.PaymentType == PurchasePaymentType.Partial, () =>
        {
            RuleFor(x => x.PaidAmount).GreaterThan(0m)
                .WithMessage("Partial payment requires a positive paid amount.");
        });

        RuleFor(x => x.Lines).NotEmpty().WithMessage("At least one purchase invoice line is required.");
        RuleForEach(x => x.Lines).SetValidator(new PurchaseInvoiceLineRequestValidator());
        RuleForEach(x => x.Expenses).SetValidator(new PurchaseInvoiceExpenseRequestValidator());
    }
}

public sealed class UpdatePurchaseInvoiceRequestValidator : AbstractValidator<UpdatePurchaseInvoiceRequest>
{
    public UpdatePurchaseInvoiceRequestValidator()
    {
        RuleFor(x => x.SupplierId).GreaterThan(0);
        RuleFor(x => x.WarehouseId).GreaterThan(0);
        RuleFor(x => x.HeaderDiscountAmount).GreaterThanOrEqualTo(0m);
        RuleFor(x => x.TaxRateOverride)
            .InclusiveBetween(0m, 100m)
            .When(x => x.TaxRateOverride.HasValue);
        RuleFor(x => x.PaymentType).IsInEnum();
        RuleFor(x => x.PaidAmount).GreaterThanOrEqualTo(0m);
        RuleFor(x => x.BankAccountName).MaximumLength(200);
        RuleFor(x => x.PaymentReference).MaximumLength(120);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.RowVersion).NotEmpty();

        When(x => x.PaymentType != PurchasePaymentType.Credit, () =>
        {
            RuleFor(x => x.PaymentMethod).NotNull().IsInEnum();
            RuleFor(x => x.PaymentAccountType).NotNull().IsInEnum();
            RuleFor(x => x.BankAccountName)
                .Must((x, name) => x.PaymentAccountType != PaymentAccountType.BankAccount || x.BankAccountId > 0 || !string.IsNullOrWhiteSpace(name))
                .WithMessage("Bank account must be selected when paying from a bank account.");
        });

        When(x => x.PaymentType == PurchasePaymentType.Partial, () =>
        {
            RuleFor(x => x.PaidAmount).GreaterThan(0m)
                .WithMessage("Partial payment requires a positive paid amount.");
        });

        RuleFor(x => x.Lines).NotEmpty().WithMessage("At least one purchase invoice line is required.");
        RuleForEach(x => x.Lines).SetValidator(new PurchaseInvoiceLineRequestValidator());
        RuleForEach(x => x.Expenses).SetValidator(new PurchaseInvoiceExpenseRequestValidator());
    }
}

public sealed class CreatePurchaseReturnRequestValidator : AbstractValidator<CreatePurchaseReturnRequest>
{
    public CreatePurchaseReturnRequestValidator()
    {
        RuleFor(x => x.PurchaseInvoiceId).GreaterThan(0);
        RuleFor(x => x.ReturnNumber).MaximumLength(60);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(300);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("At least one return line is required.");
        RuleForEach(x => x.Lines).SetValidator(new PurchaseReturnLineRequestValidator());
    }
}

public sealed class CreateSupplierPaymentRequestValidator : AbstractValidator<CreateSupplierPaymentRequest>
{
    public CreateSupplierPaymentRequestValidator()
    {
        RuleFor(x => x.SupplierId).GreaterThan(0);
        RuleFor(x => x.PurchaseInvoiceId).GreaterThan(0).When(x => x.PurchaseInvoiceId.HasValue);
        RuleFor(x => x.PaymentNumber).MaximumLength(60);
        RuleFor(x => x.Amount).GreaterThan(0m);
        RuleFor(x => x.PaymentMethod).IsInEnum();
        RuleFor(x => x.AccountType).IsInEnum();
        RuleFor(x => x.BankAccountName)
            .Must((x, name) => x.AccountType != PaymentAccountType.BankAccount || x.BankAccountId > 0 || !string.IsNullOrWhiteSpace(name))
            .WithMessage("Bank account must be selected when paying from a bank account.");
        RuleFor(x => x.BankAccountName).MaximumLength(200);
        RuleFor(x => x.ReferenceNumber).MaximumLength(120);
        RuleFor(x => x.Notes).MaximumLength(1000);
    }
}

public sealed class PurchaseInvoiceFilterRequestValidator : PagedRequestValidator<PurchaseInvoiceFilterRequest>
{
    public PurchaseInvoiceFilterRequestValidator()
    {
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate.Value <= x.ToDate.Value)
            .WithMessage("FromDate cannot be after ToDate.");
    }
}

public sealed class PurchaseReturnFilterRequestValidator : PagedRequestValidator<PurchaseReturnFilterRequest>
{
    public PurchaseReturnFilterRequestValidator()
    {
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate.Value <= x.ToDate.Value)
            .WithMessage("FromDate cannot be after ToDate.");
    }
}

public sealed class SupplierPaymentFilterRequestValidator : PagedRequestValidator<SupplierPaymentFilterRequest>
{
    public SupplierPaymentFilterRequestValidator()
    {
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate.Value <= x.ToDate.Value)
            .WithMessage("FromDate cannot be after ToDate.");
    }
}

public sealed class SupplierBalanceFilterRequestValidator : PagedRequestValidator<SupplierBalanceFilterRequest>;

public sealed class SupplierTransactionFilterRequestValidator : PagedRequestValidator<SupplierTransactionFilterRequest>
{
    public SupplierTransactionFilterRequestValidator()
    {
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.FromDate.Value <= x.ToDate.Value)
            .WithMessage("FromDate cannot be after ToDate.");
    }
}

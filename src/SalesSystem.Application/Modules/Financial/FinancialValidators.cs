using FluentValidation;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;

namespace SalesSystem.Application.Modules.Financial;

public sealed class UpdateCashTreasuryRequestValidator : AbstractValidator<UpdateCashTreasuryRequest>
{
    public UpdateCashTreasuryRequestValidator()
    {
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(200);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(200);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

public sealed class CreateBankAccountRequestValidator : AbstractValidator<CreateBankAccountRequest>
{
    public CreateBankAccountRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(40);
        RuleFor(x => x.BankNameAr).NotEmpty().MaximumLength(200);
        RuleFor(x => x.BankNameEn).NotEmpty().MaximumLength(200);
        RuleFor(x => x.AccountNumber).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Iban).MaximumLength(60);
        RuleFor(x => x.BranchName).MaximumLength(150);
    }
}

public sealed class UpdateBankAccountRequestValidator : AbstractValidator<UpdateBankAccountRequest>
{
    public UpdateBankAccountRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(40);
        RuleFor(x => x.BankNameAr).NotEmpty().MaximumLength(200);
        RuleFor(x => x.BankNameEn).NotEmpty().MaximumLength(200);
        RuleFor(x => x.AccountNumber).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Iban).MaximumLength(60);
        RuleFor(x => x.BranchName).MaximumLength(150);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

public sealed class CreateFinancialVoucherRequestValidator : AbstractValidator<CreateFinancialVoucherRequest>
{
    public CreateFinancialVoucherRequestValidator()
    {
        RuleFor(x => x.VoucherType).IsInEnum();
        RuleFor(x => x.VoucherNumber).MaximumLength(60);
        RuleFor(x => x.Amount).GreaterThan(0m);
        RuleFor(x => x.PaymentMethod).IsInEnum();
        RuleFor(x => x.ReferenceNumber).MaximumLength(120);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(300);
        RuleFor(x => x.Notes).MaximumLength(1000);

        When(x => RequiresPrimaryAccount(x.VoucherType), () =>
        {
            RuleFor(x => x.AccountType).NotNull().IsInEnum()
                .WithMessage("Treasury or bank account type is required.");
            RuleFor(x => x.BankAccountId)
                .NotNull().GreaterThan(0)
                .When(x => x.AccountType == PaymentAccountType.BankAccount)
                .WithMessage("Bank account must be selected when account type is BankAccount.");
        });

        When(x => x.VoucherType is FinancialVoucherType.CustomerCollection or FinancialVoucherType.CustomerRefund or FinancialVoucherType.CustomerOpeningBalance, () =>
        {
            RuleFor(x => x.CustomerId).NotNull().GreaterThan(0)
                .WithMessage("Customer is required for customer financial vouchers.");
        });

        When(x => x.VoucherType is FinancialVoucherType.SupplierRefund or FinancialVoucherType.SupplierOpeningBalance, () =>
        {
            RuleFor(x => x.SupplierId).NotNull().GreaterThan(0)
                .WithMessage("Supplier is required for supplier financial vouchers.");
        });

        When(x => x.VoucherType == FinancialVoucherType.ExpensePayment, () =>
        {
            RuleFor(x => x.ExpenseCategory).NotNull().IsInEnum()
                .WithMessage("Expense category is required.");

            When(x => x.ExpenseCategory is FinancialExpenseCategory.Salaries or FinancialExpenseCategory.Incentives, () =>
            {
                RuleFor(x => x)
                    .Must(x => (x.SalesRepresentativeId.HasValue && x.SalesRepresentativeId.Value > 0) ^
                               (x.EmployeeId.HasValue && x.EmployeeId.Value > 0))
                    .WithMessage("Select either a sales representative or an employee for salary or incentive vouchers.");
            });
        });

        RuleFor(x => x)
            .Must(x => !x.SalesRepresentativeId.HasValue && !x.EmployeeId.HasValue)
            .When(x => !(x.VoucherType == FinancialVoucherType.ExpensePayment &&
                         x.ExpenseCategory is FinancialExpenseCategory.Salaries or FinancialExpenseCategory.Incentives))
            .WithMessage("Beneficiary representative or employee is only valid for Salary or Incentive expense vouchers.");

        When(x => x.VoucherType == FinancialVoucherType.Adjustment, () =>
        {
            RuleFor(x => x.AdjustmentDirection).NotNull().IsInEnum()
                .WithMessage("Adjustment direction (Inflow/Outflow) is required.");
        });

        When(x => x.VoucherType == FinancialVoucherType.AccountTransfer, () =>
        {
            RuleFor(x => x.DestinationAccountType).NotNull().IsInEnum()
                .WithMessage("Destination account type is required.");
            RuleFor(x => x.DestinationBankAccountId)
                .NotNull().GreaterThan(0)
                .When(x => x.DestinationAccountType == PaymentAccountType.BankAccount)
                .WithMessage("Destination bank account is required.");
            RuleFor(x => x)
                .Must(x => x.AccountType != x.DestinationAccountType ||
                           (x.AccountType == PaymentAccountType.BankAccount && x.BankAccountId != x.DestinationBankAccountId))
                .WithMessage("Source and destination accounts for a transfer must be different.");
        });
    }

    private static bool RequiresPrimaryAccount(FinancialVoucherType type) =>
        type is FinancialVoucherType.CustomerCollection
            or FinancialVoucherType.CustomerRefund
            or FinancialVoucherType.SupplierRefund
            or FinancialVoucherType.ExpensePayment
            or FinancialVoucherType.TreasuryOpeningBalance
            or FinancialVoucherType.Adjustment
            or FinancialVoucherType.AccountTransfer;
}

public sealed class BankAccountFilterRequestValidator : PagedRequestValidator<BankAccountFilterRequest>
{
}

public sealed class FinancialVoucherFilterRequestValidator : PagedRequestValidator<FinancialVoucherFilterRequest>
{
    public FinancialVoucherFilterRequestValidator()
    {
        RuleFor(x => x.VoucherType).IsInEnum().When(x => x.VoucherType.HasValue);
        RuleFor(x => x.Status).IsInEnum().When(x => x.Status.HasValue);
        RuleFor(x => x.AccountType).IsInEnum().When(x => x.AccountType.HasValue);
    }
}

public sealed class FinancialTransactionFilterRequestValidator : PagedRequestValidator<FinancialTransactionFilterRequest>
{
    public FinancialTransactionFilterRequestValidator()
    {
        RuleFor(x => x.AccountType).IsInEnum().When(x => x.AccountType.HasValue);
        RuleFor(x => x.TransactionType).IsInEnum().When(x => x.TransactionType.HasValue);
        RuleFor(x => x.Direction).IsInEnum().When(x => x.Direction.HasValue);
        RuleFor(x => x.PaymentMethod).IsInEnum().When(x => x.PaymentMethod.HasValue);
    }
}

public sealed class AccountStatementFilterRequestValidator : AbstractValidator<AccountStatementFilterRequest>
{
    public AccountStatementFilterRequestValidator()
    {
        RuleFor(x => x.PartyId).GreaterThan(0);
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 5000);
        RuleFor(x => x.Search).MaximumLength(150);
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.ToDate.Value >= x.FromDate.Value)
            .WithMessage("Statement end date must be on or after start date.");
    }
}

public sealed class AccountStatementSummaryRequestValidator : AbstractValidator<AccountStatementSummaryRequest>
{
    public AccountStatementSummaryRequestValidator()
    {
        RuleFor(x => x.PartyId).GreaterThan(0).When(x => x.PartyId.HasValue);
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.ToDate.Value >= x.FromDate.Value)
            .WithMessage("Statement end date must be on or after start date.");
    }
}

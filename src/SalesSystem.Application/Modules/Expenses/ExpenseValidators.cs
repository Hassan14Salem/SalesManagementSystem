using FluentValidation;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Expenses;

namespace SalesSystem.Application.Modules.Expenses;

public sealed class CreateExpenseCategoryRequestValidator : AbstractValidator<CreateExpenseCategoryRequest>
{
    public CreateExpenseCategoryRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(40);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(150);
    }
}

public sealed class UpdateExpenseCategoryRequestValidator : AbstractValidator<UpdateExpenseCategoryRequest>
{
    public UpdateExpenseCategoryRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(40);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(150);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

public sealed class ExpenseCategoryFilterRequestValidator : PagedRequestValidator<ExpenseCategoryFilterRequest>
{
}

public sealed class CreateExpenseRequestValidator : AbstractValidator<CreateExpenseRequest>
{
    public CreateExpenseRequestValidator()
    {
        RuleFor(x => x.ExpenseCategoryId).GreaterThan(0);
        RuleFor(x => x.ExpenseNumber).MaximumLength(60);
        RuleFor(x => x.Amount).GreaterThan(0m);
        RuleFor(x => x.PaymentMethod).IsInEnum();
        RuleFor(x => x.AccountType).IsInEnum();
        RuleFor(x => x.BankAccountId)
            .NotNull().GreaterThan(0)
            .When(x => x.AccountType == PaymentAccountType.BankAccount)
            .WithMessage("Bank account must be selected when paying from a bank account.");
        RuleFor(x => x.Beneficiary).NotEmpty().MaximumLength(200);
        RuleFor(x => x.ReferenceNumber).MaximumLength(120);
        RuleFor(x => x.Notes).MaximumLength(1000);
    }
}

public sealed class UpdateExpenseRequestValidator : AbstractValidator<UpdateExpenseRequest>
{
    public UpdateExpenseRequestValidator()
    {
        RuleFor(x => x.ExpenseCategoryId).GreaterThan(0);
        RuleFor(x => x.Amount).GreaterThan(0m);
        RuleFor(x => x.PaymentMethod).IsInEnum();
        RuleFor(x => x.AccountType).IsInEnum();
        RuleFor(x => x.BankAccountId)
            .NotNull().GreaterThan(0)
            .When(x => x.AccountType == PaymentAccountType.BankAccount)
            .WithMessage("Bank account must be selected when paying from a bank account.");
        RuleFor(x => x.Beneficiary).NotEmpty().MaximumLength(200);
        RuleFor(x => x.ReferenceNumber).MaximumLength(120);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

public sealed class ExpenseFilterRequestValidator : PagedRequestValidator<ExpenseFilterRequest>
{
    public ExpenseFilterRequestValidator()
    {
        RuleFor(x => x.Status).IsInEnum().When(x => x.Status.HasValue);
        RuleFor(x => x.PaymentMethod).IsInEnum().When(x => x.PaymentMethod.HasValue);
        RuleFor(x => x.AccountType).IsInEnum().When(x => x.AccountType.HasValue);
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.ToDate.Value >= x.FromDate.Value)
            .WithMessage("End date must be on or after start date.");
    }
}

public sealed class ExpenseReportFilterRequestValidator : PagedRequestValidator<ExpenseReportFilterRequest>
{
    public ExpenseReportFilterRequestValidator()
    {
        RuleFor(x => x.PaymentMethod).IsInEnum().When(x => x.PaymentMethod.HasValue);
        RuleFor(x => x.AccountType).IsInEnum().When(x => x.AccountType.HasValue);
        RuleFor(x => x)
            .Must(x => !x.FromDate.HasValue || !x.ToDate.HasValue || x.ToDate.Value >= x.FromDate.Value)
            .WithMessage("Report end date must be on or after start date.");
    }
}

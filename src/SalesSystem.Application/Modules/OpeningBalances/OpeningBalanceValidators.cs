using FluentValidation;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Import;

namespace SalesSystem.Application.Modules.OpeningBalances;

public sealed class CreateInventoryOpeningBalanceValidator : AbstractValidator<CreateInventoryOpeningBalanceRequest>
{
    public CreateInventoryOpeningBalanceValidator()
    {
        RuleFor(x => x.WarehouseId).GreaterThan(0);
        RuleFor(x => x.DocumentDate).NotEmpty();
        RuleFor(x => x.DocumentNumber).MaximumLength(60);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("At least one opening balance line is required.");
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.ProductId).GreaterThan(0);
            line.RuleFor(l => l.UnitId).GreaterThan(0);
            line.RuleFor(l => l.Quantity).MustBeIntegerQuantity();
            line.RuleFor(l => l.UnitCost).GreaterThanOrEqualTo(0m).WithMessage("Unit cost cannot be negative.");
            line.RuleFor(l => l.StockStatus).IsInEnum();
            line.RuleFor(l => l.BatchNumber).MaximumLength(60);
            line.RuleFor(l => l.Notes).MaximumLength(500);
        });
    }
}

public sealed class CreateFinancialOpeningBalanceValidator : AbstractValidator<CreateFinancialOpeningBalanceRequest>
{
    public CreateFinancialOpeningBalanceValidator()
    {
        RuleFor(x => x.OpeningType).IsInEnum();
        RuleFor(x => x.DocumentDate).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0m).WithMessage("Amount must be greater than zero.");
        RuleFor(x => x.Notes).MaximumLength(1000);

        When(x => x.OpeningType == Contracts.Enums.FinancialOpeningType.CustomerReceivable, () =>
        {
            RuleFor(x => x.CustomerId).NotNull().GreaterThan(0).WithMessage("Customer is required for customer opening balance.");
        });

        When(x => x.OpeningType == Contracts.Enums.FinancialOpeningType.SupplierPayable, () =>
        {
            RuleFor(x => x.SupplierId).NotNull().GreaterThan(0).WithMessage("Supplier is required for supplier opening balance.");
        });

        When(x => x.OpeningType == Contracts.Enums.FinancialOpeningType.BankAccount, () =>
        {
            RuleFor(x => x.BankAccountId).NotNull().GreaterThan(0).WithMessage("Bank account is required for bank opening balance.");
        });
    }
}

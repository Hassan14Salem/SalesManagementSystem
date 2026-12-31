using FluentValidation;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Inventory;

namespace SalesSystem.Application.Modules.Inventory;

public sealed class InventoryDocumentFilterValidator : PagedRequestValidator<InventoryDocumentFilterRequest>
{
    public InventoryDocumentFilterValidator()
    {
        When(x => x.DocumentType.HasValue, () => RuleFor(x => x.DocumentType!.Value).IsInEnum());
        When(x => x.Status.HasValue, () => RuleFor(x => x.Status!.Value).IsInEnum());
    }
}

public sealed class StockBalanceFilterValidator : PagedRequestValidator<StockBalanceFilterRequest>
{
    public StockBalanceFilterValidator()
    {
        When(x => x.StockStatus.HasValue, () => RuleFor(x => x.StockStatus!.Value).IsInEnum());
    }
}

public sealed class StockTransactionFilterValidator : PagedRequestValidator<StockTransactionFilterRequest>
{
    public StockTransactionFilterValidator()
    {
        When(x => x.StockStatus.HasValue, () => RuleFor(x => x.StockStatus!.Value).IsInEnum());
        When(x => x.ReferenceType.HasValue, () => RuleFor(x => x.ReferenceType!.Value).IsInEnum());
    }
}

public sealed class BatchExpiryReportFilterValidator : PagedRequestValidator<BatchExpiryReportFilterRequest>
{
    public BatchExpiryReportFilterValidator()
    {
        When(x => x.WithinDays.HasValue, () => RuleFor(x => x.WithinDays!.Value).InclusiveBetween(0, 3650));
    }
}

public sealed class InventoryDocumentLineValidator : AbstractValidator<InventoryDocumentLineRequest>
{
    public InventoryDocumentLineValidator()
    {
        RuleFor(x => x.ProductId).GreaterThan(0);
        RuleFor(x => x.UnitId).GreaterThan(0);
        RuleFor(x => x.Quantity).MustBeIntegerQuantity();
        RuleFor(x => x.UnitCost).GreaterThanOrEqualTo(0m);
        RuleFor(x => x.StockStatus).IsInEnum();
        RuleFor(x => x.Reason).MaximumLength(300);
        RuleFor(x => x.Notes).MaximumLength(500);
    }
}

public sealed class CreateInventoryDocumentValidator : AbstractValidator<CreateInventoryDocumentRequest>
{
    public CreateInventoryDocumentValidator()
    {
        RuleFor(x => x.DocumentType).IsInEnum();
        RuleFor(x => x.DocumentNumber).MaximumLength(60);
        RuleFor(x => x.WarehouseId).GreaterThan(0);
        RuleFor(x => x.Reason).MaximumLength(300);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Document must contain at least one item line.");

        When(x => x.DocumentType == InventoryDocumentType.WarehouseTransfer, () =>
        {
            RuleFor(x => x.DestinationWarehouseId)
                .NotNull().WithMessage("Destination warehouse is required for warehouse transfers.")
                .Must((req, dest) => dest.HasValue && dest.Value != req.WarehouseId)
                .WithMessage("Source and destination warehouses cannot be the same.");
        });

        When(x => x.DocumentType == InventoryDocumentType.StockStatusAdjustment, () =>
        {
            RuleForEach(x => x.Lines).ChildRules(line =>
            {
                line.RuleFor(l => l.TargetStockStatus)
                    .NotNull().WithMessage("Target stock status is required for stock status adjustment lines.")
                    .NotEqual(l => l.StockStatus).WithMessage("Target stock status must differ from source stock status.");
            });
        });

        RuleForEach(x => x.Lines).SetValidator(new InventoryDocumentLineValidator());
    }
}

public sealed class UpdateInventoryDocumentValidator : AbstractValidator<UpdateInventoryDocumentRequest>
{
    public UpdateInventoryDocumentValidator()
    {
        RuleFor(x => x.WarehouseId).GreaterThan(0);
        RuleFor(x => x.Reason).MaximumLength(300);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.RowVersion).NotEmpty();
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Document must contain at least one item line.");
        RuleForEach(x => x.Lines).SetValidator(new InventoryDocumentLineValidator());
    }
}

public sealed class ApproveDocumentValidator : AbstractValidator<ApproveDocumentRequest>
{
    public ApproveDocumentValidator()
    {
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

public sealed class CancelDocumentValidator : AbstractValidator<CancelDocumentRequest>
{
    public CancelDocumentValidator()
    {
        RuleFor(x => x.RowVersion).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

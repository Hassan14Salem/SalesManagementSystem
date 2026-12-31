using FluentValidation;
using SalesSystem.Contracts.Vehicles;

namespace SalesSystem.Application.Modules.Vehicles;

public sealed class VehicleFilterValidator : AbstractValidator<VehicleFilterRequest>
{
    public VehicleFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
    }
}

public sealed class CreateVehicleValidator : AbstractValidator<CreateVehicleRequest>
{
    public CreateVehicleValidator()
    {
        RuleFor(x => x.PlateNumber).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Make).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Model).NotEmpty().MaximumLength(100);
        RuleFor(x => x.ManufacturingYear).InclusiveBetween(1970, 2100);
        RuleFor(x => x.PurchaseCost).GreaterThanOrEqualTo(0);
        RuleFor(x => x.InitialOdometerReading).GreaterThanOrEqualTo(0);
        RuleFor(x => x.WeeklyCustodyTarget).GreaterThanOrEqualTo(0);
        RuleFor(x => x.ChassisNumber).MaximumLength(100);
        RuleFor(x => x.EngineNumber).MaximumLength(100);
    }
}

public sealed class UpdateVehicleValidator : AbstractValidator<UpdateVehicleRequest>
{
    public UpdateVehicleValidator()
    {
        RuleFor(x => x.PlateNumber).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Make).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Model).NotEmpty().MaximumLength(100);
        RuleFor(x => x.ManufacturingYear).InclusiveBetween(1970, 2100);
        RuleFor(x => x.PurchaseCost).GreaterThanOrEqualTo(0);
        RuleFor(x => x.WeeklyCustodyTarget).GreaterThanOrEqualTo(0);
        RuleFor(x => x.ChassisNumber).MaximumLength(100);
        RuleFor(x => x.EngineNumber).MaximumLength(100);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

public sealed class AssignVehicleValidator : AbstractValidator<AssignVehicleRequest>
{
    public AssignVehicleValidator()
    {
        RuleFor(x => x.VehicleId).GreaterThan(0);
        RuleFor(x => x.ResponsiblePersonId).GreaterThan(0);
        RuleFor(x => x.AssignmentStartDate).NotEmpty();
        RuleFor(x => x.OdometerAtHandover).GreaterThanOrEqualTo(0);
    }
}

public sealed class EndVehicleAssignmentValidator : AbstractValidator<EndVehicleAssignmentRequest>
{
    public EndVehicleAssignmentValidator()
    {
        RuleFor(x => x.AssignmentId).GreaterThan(0);
        RuleFor(x => x.EndDate).NotEmpty();
        RuleFor(x => x.OdometerAtReturn).GreaterThanOrEqualTo(0);
    }
}

public sealed class VehicleExpenseFilterValidator : AbstractValidator<VehicleExpenseFilterRequest>
{
    public VehicleExpenseFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
    }
}

public sealed class CreateVehicleExpenseValidator : AbstractValidator<CreateVehicleExpenseRequest>
{
    public CreateVehicleExpenseValidator()
    {
        RuleFor(x => x.VehicleId).GreaterThan(0);
        RuleFor(x => x.ExpenseDate).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.OdometerReading).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(500);
        RuleFor(x => x.FuelLiters).GreaterThan(0).When(x => x.FuelLiters.HasValue);
        RuleFor(x => x.PricePerLiter).GreaterThan(0).When(x => x.PricePerLiter.HasValue);
        RuleFor(x => x.SupplierName).MaximumLength(200);
        RuleFor(x => x.ReceiptNumber).MaximumLength(100);
        RuleFor(x => x.VehicleAssignmentId).GreaterThan(0).When(x => x.VehicleAssignmentId.HasValue);
    }
}

public sealed class UpdateVehicleExpenseValidator : AbstractValidator<UpdateVehicleExpenseRequest>
{
    public UpdateVehicleExpenseValidator()
    {
        RuleFor(x => x.ExpenseDate).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.OdometerReading).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(500);
        RuleFor(x => x.FuelLiters).GreaterThan(0).When(x => x.FuelLiters.HasValue);
        RuleFor(x => x.PricePerLiter).GreaterThan(0).When(x => x.PricePerLiter.HasValue);
        RuleFor(x => x.SupplierName).MaximumLength(200);
        RuleFor(x => x.ReceiptNumber).MaximumLength(100);
        RuleFor(x => x.RowVersion).NotEmpty();
        RuleFor(x => x.VehicleAssignmentId).GreaterThan(0).When(x => x.VehicleAssignmentId.HasValue);
    }
}

public sealed class VehicleWeeklyCustodyFilterValidator : AbstractValidator<VehicleWeeklyCustodyFilterRequest>
{
    public VehicleWeeklyCustodyFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
    }
}

public sealed class DisburseWeeklyCustodyValidator : AbstractValidator<DisburseWeeklyCustodyRequest>
{
    public DisburseWeeklyCustodyValidator()
    {
        RuleFor(x => x.VehicleId).GreaterThan(0);
        RuleFor(x => x.WeekStartDate).NotEmpty();
        RuleFor(x => x.DisbursedAmount).GreaterThanOrEqualTo(0);
    }
}

public sealed class SettleWeeklyCustodyValidator : AbstractValidator<SettleWeeklyCustodyRequest>
{
    public SettleWeeklyCustodyValidator()
    {
        RuleFor(x => x.WeeklyCustodyId).GreaterThan(0);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

public sealed class CancelWeeklyCustodySettlementValidator : AbstractValidator<CancelWeeklyCustodySettlementRequest>
{
    public CancelWeeklyCustodySettlementValidator()
    {
        RuleFor(x => x.WeeklyCustodyId).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

public sealed class HandoverCustodyValidator : AbstractValidator<HandoverCustodyRequest>
{
    public HandoverCustodyValidator()
    {
        RuleFor(x => x.WeeklyCustodyId).GreaterThan(0);
        RuleFor(x => x.NewResponsiblePersonType).IsInEnum();
        RuleFor(x => x.NewResponsiblePersonId).GreaterThan(0);
        RuleFor(x => x.HandoverDate).NotEmpty();
        RuleFor(x => x.OdometerAtHandover).GreaterThanOrEqualTo(0);
        RuleFor(x => x.VehicleConditionAtHandover).MaximumLength(500);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

public sealed class RecordOdometerReadingValidator : AbstractValidator<RecordOdometerReadingRequest>
{
    public RecordOdometerReadingValidator()
    {
        RuleFor(x => x.VehicleId).GreaterThan(0);
        RuleFor(x => x.ReadingDate).NotEmpty();
        RuleFor(x => x.Reading).GreaterThanOrEqualTo(0);
    }
}

public sealed class CorrectOdometerReadingValidator : AbstractValidator<CorrectOdometerReadingRequest>
{
    public CorrectOdometerReadingValidator()
    {
        RuleFor(x => x.LogId).GreaterThan(0);
        RuleFor(x => x.CorrectedReading).GreaterThanOrEqualTo(0);
        RuleFor(x => x.CorrectionReason).NotEmpty().MaximumLength(500);
    }
}

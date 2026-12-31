using FluentValidation;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.MasterData;

namespace SalesSystem.Application.Modules.MasterData.Warehouses;

public sealed class SalesRepresentativeFilterValidator : PagedRequestValidator<SalesRepresentativeFilterRequest> { }

public sealed class CreateSalesRepresentativeValidator : AbstractValidator<CreateSalesRepresentativeRequest>
{
    public CreateSalesRepresentativeValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Phone).MaximumLength(50).Must(SalesSystem.Application.Common.EgyptianPhoneValidator.IsValidOrEmpty).WithMessage(SalesSystem.Application.Common.EgyptianPhoneValidator.InvalidPhoneMessage);
    }
}

public sealed class UpdateSalesRepresentativeValidator : AbstractValidator<UpdateSalesRepresentativeRequest>
{
    public UpdateSalesRepresentativeValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Phone).MaximumLength(50).Must(SalesSystem.Application.Common.EgyptianPhoneValidator.IsValidOrEmpty).WithMessage(SalesSystem.Application.Common.EgyptianPhoneValidator.InvalidPhoneMessage);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

public sealed class WarehouseFilterValidator : PagedRequestValidator<WarehouseFilterRequest> { }

public sealed class CreateWarehouseValidator : AbstractValidator<CreateWarehouseRequest>
{
    public CreateWarehouseValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.SalesRepresentativeId)
            .Null()
            .When(x => x.Type == WarehouseType.Main)
            .WithMessage("The Main Warehouse cannot be assigned to a sales representative.");
    }
}

public sealed class UpdateWarehouseValidator : AbstractValidator<UpdateWarehouseRequest>
{
    public UpdateWarehouseValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.SalesRepresentativeId)
            .Null()
            .When(x => x.Type == WarehouseType.Main)
            .WithMessage("The Main Warehouse cannot be assigned to a sales representative.");
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

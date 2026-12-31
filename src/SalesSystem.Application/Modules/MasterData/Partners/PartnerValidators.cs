using FluentValidation;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.MasterData;

namespace SalesSystem.Application.Modules.MasterData.Partners;

public sealed class CustomerFilterValidator : PagedRequestValidator<CustomerFilterRequest> { }

public sealed class CreateCustomerValidator : AbstractValidator<CreateCustomerRequest>
{
    public CreateCustomerValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(200);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Phone).MaximumLength(50).Must(SalesSystem.Application.Common.EgyptianPhoneValidator.IsValidOrEmpty).WithMessage(SalesSystem.Application.Common.EgyptianPhoneValidator.InvalidPhoneMessage);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email)).MaximumLength(150);
        RuleFor(x => x.AreaId).GreaterThan(0);
        RuleFor(x => x.DetailedAddress).MaximumLength(500);
        RuleFor(x => x.CreditLimit)
            .GreaterThanOrEqualTo(0)
            .When(x => !x.HasUnlimitedCredit)
            .WithMessage("Credit limit cannot be negative.");
        RuleFor(x => x.SalesRepresentativeId)
            .GreaterThan(0)
            .WithMessage("A sales representative must be selected for the customer.");
    }
}

public sealed class UpdateCustomerValidator : AbstractValidator<UpdateCustomerRequest>
{
    public UpdateCustomerValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(200);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Phone).MaximumLength(50).Must(SalesSystem.Application.Common.EgyptianPhoneValidator.IsValidOrEmpty).WithMessage(SalesSystem.Application.Common.EgyptianPhoneValidator.InvalidPhoneMessage);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email)).MaximumLength(150);
        RuleFor(x => x.AreaId).GreaterThan(0);
        RuleFor(x => x.DetailedAddress).MaximumLength(500);
        RuleFor(x => x.CreditLimit)
            .GreaterThanOrEqualTo(0)
            .When(x => !x.HasUnlimitedCredit)
            .WithMessage("Credit limit cannot be negative.");
        RuleFor(x => x.SalesRepresentativeId)
            .GreaterThan(0)
            .WithMessage("A sales representative must be selected for the customer.");
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

public sealed class SupplierFilterValidator : PagedRequestValidator<SupplierFilterRequest> { }

public sealed class CreateSupplierValidator : AbstractValidator<CreateSupplierRequest>
{
    public CreateSupplierValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(200);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Phone).MaximumLength(50).Must(SalesSystem.Application.Common.EgyptianPhoneValidator.IsValidOrEmpty).WithMessage(SalesSystem.Application.Common.EgyptianPhoneValidator.InvalidPhoneMessage);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email)).MaximumLength(150);
        RuleFor(x => x.AreaId).GreaterThan(0);
        RuleFor(x => x.DetailedAddress).MaximumLength(500);
    }
}

public sealed class UpdateSupplierValidator : AbstractValidator<UpdateSupplierRequest>
{
    public UpdateSupplierValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(200);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Phone).MaximumLength(50).Must(SalesSystem.Application.Common.EgyptianPhoneValidator.IsValidOrEmpty).WithMessage(SalesSystem.Application.Common.EgyptianPhoneValidator.InvalidPhoneMessage);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email)).MaximumLength(150);
        RuleFor(x => x.AreaId).GreaterThan(0);
        RuleFor(x => x.DetailedAddress).MaximumLength(500);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

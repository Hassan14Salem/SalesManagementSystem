using FluentValidation;
using SalesSystem.Contracts.MasterData;

namespace SalesSystem.Application.Modules.MasterData.Employees;

public sealed class EmployeeFilterValidator : AbstractValidator<EmployeeFilterRequest>
{
    public EmployeeFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
    }
}

public sealed class CreateEmployeeValidator : AbstractValidator<CreateEmployeeRequest>
{
    public CreateEmployeeValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(100);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(100);
        RuleFor(x => x.JobTitle).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Department).MaximumLength(100);
        RuleFor(x => x.Phone).MaximumLength(50).Must(SalesSystem.Application.Common.EgyptianPhoneValidator.IsValidOrEmpty).WithMessage(SalesSystem.Application.Common.EgyptianPhoneValidator.InvalidPhoneMessage);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email)).MaximumLength(100);
        RuleFor(x => x.NationalId).MaximumLength(50);
    }
}

public sealed class UpdateEmployeeValidator : AbstractValidator<UpdateEmployeeRequest>
{
    public UpdateEmployeeValidator()
    {
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(100);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(100);
        RuleFor(x => x.JobTitle).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Department).MaximumLength(100);
        RuleFor(x => x.Phone).MaximumLength(50).Must(SalesSystem.Application.Common.EgyptianPhoneValidator.IsValidOrEmpty).WithMessage(SalesSystem.Application.Common.EgyptianPhoneValidator.InvalidPhoneMessage);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email)).MaximumLength(100);
        RuleFor(x => x.NationalId).MaximumLength(50);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

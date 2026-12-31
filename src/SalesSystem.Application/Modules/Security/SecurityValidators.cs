using FluentValidation;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Security;

namespace SalesSystem.Application.Modules.Security;

public sealed class RoleFilterValidator : PagedRequestValidator<RoleFilterRequest> { }

public sealed class CreateRoleValidator : AbstractValidator<CreateRoleRequest>
{
    public CreateRoleValidator()
    {
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(100);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Description).MaximumLength(500);
        RuleFor(x => x.PermissionCodes)
            .NotNull()
            .Must(codes => codes.All(c => Permissions.AllSet.Contains(c)))
            .WithMessage("One or more permission codes are invalid.");
    }
}

public sealed class UpdateRoleValidator : AbstractValidator<UpdateRoleRequest>
{
    public UpdateRoleValidator()
    {
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(100);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Description).MaximumLength(500);
        RuleFor(x => x.RowVersion).NotEmpty();
        RuleFor(x => x.PermissionCodes)
            .NotNull()
            .Must(codes => codes.All(c => Permissions.AllSet.Contains(c)))
            .WithMessage("One or more permission codes are invalid.");
    }
}

public sealed class UserFilterValidator : PagedRequestValidator<UserFilterRequest> { }

public sealed class CreateUserValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserValidator()
    {
        RuleFor(x => x.Username).NotEmpty().MinimumLength(3).MaximumLength(100)
            .Matches("^[a-zA-Z0-9._-]+$").WithMessage("Username may contain letters, digits, dots, underscores, or hyphens only.");
        RuleFor(x => x.FullNameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.FullNameEn).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(200);
        RuleFor(x => x.RoleId).GreaterThan(0);
        RuleFor(x => x.AssignedWarehouseIds).NotNull();
    }
}

public sealed class UpdateUserValidator : AbstractValidator<UpdateUserRequest>
{
    public UpdateUserValidator()
    {
        RuleFor(x => x.Username).NotEmpty().MinimumLength(3).MaximumLength(100)
            .Matches("^[a-zA-Z0-9._-]+$").WithMessage("Username may contain letters, digits, dots, underscores, or hyphens only.");
        RuleFor(x => x.FullNameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.FullNameEn).NotEmpty().MaximumLength(150);
        RuleFor(x => x.RoleId).GreaterThan(0);
        RuleFor(x => x.AssignedWarehouseIds).NotNull();
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

public sealed class ResetUserPasswordValidator : AbstractValidator<ResetUserPasswordRequest>
{
    public ResetUserPasswordValidator()
    {
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(8).MaximumLength(200);
    }
}

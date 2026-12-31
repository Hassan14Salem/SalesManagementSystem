using SalesSystem.Application.Common;
using SalesSystem.Application.Modules.Security;
using SalesSystem.Contracts.Security;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class SecurityValidatorTests
{
    [Fact]
    public void CreateRoleValidator_RejectsUnknownPermissionCodes()
    {
        var validator = new CreateRoleValidator();
        var req = new CreateRoleRequest("مخصص", "Custom", null, true, ["Invalid.Permission.Code"]);

        var result = validator.Validate(req);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void CreateRoleValidator_AcceptsAllCatalogPermissions()
    {
        var validator = new CreateRoleValidator();
        var req = new CreateRoleRequest("مخصص", "Custom", "desc", true, Permissions.All);

        var result = validator.Validate(req);
        Assert.True(result.IsValid);
    }

    [Fact]
    public void CreateUserValidator_RejectsShortPasswordAndInvalidUsername()
    {
        var validator = new CreateUserValidator();
        var req = new CreateUserRequest("bad user!", "مستخدم", "User", "123", 1, true, [], null);

        var result = validator.Validate(req);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateUserRequest.Username));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateUserRequest.Password));
    }

    [Fact]
    public void ResetUserPasswordValidator_RejectsShortPassword()
    {
        var validator = new ResetUserPasswordValidator();
        Assert.False(validator.Validate(new ResetUserPasswordRequest("short")).IsValid);
        Assert.True(validator.Validate(new ResetUserPasswordRequest("ValidPass@123")).IsValid);
    }
}

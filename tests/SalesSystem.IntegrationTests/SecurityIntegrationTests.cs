using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Auth;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Security;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class SecurityIntegrationTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task RolesCrud_ConfigurablePermissionsAndSystemRoleProtection_Works()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();

        // Permission catalog returns structured actions including Approve/Cancel/Print/Export
        var catalog = await admin.GetFromJsonAsync<List<PermissionDefinitionDto>>("api/v1/roles/permissions");
        Assert.NotNull(catalog);
        Assert.Contains(catalog, p => p.Code == Permissions.Sales.Approve);
        Assert.Contains(catalog, p => p.Code == Permissions.Inventory.Cancel);

        // Seeded Admin role cannot be modified or deleted
        var rolesPage = await admin.GetFromJsonAsync<PagedResult<RoleDto>>("api/v1/roles?search=Admin");
        var adminRole = Assert.Single(rolesPage!.Items, r => r.NameEn == "Admin");
        var adminDetail = await admin.GetFromJsonAsync<RoleDetailDto>($"api/v1/roles/{adminRole.Id}");
        var modAdminResp = await admin.PutAsJsonAsync($"api/v1/roles/{adminRole.Id}", new UpdateRoleRequest(
            adminDetail!.NameAr, adminDetail.NameEn, "Modified", true, adminDetail.RowVersion, [Permissions.Security.RolesView]));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, modAdminResp.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.DeleteAsync($"api/v1/roles/{adminRole.Id}")).StatusCode);

        // Create custom role
        var createResp = await admin.PostAsJsonAsync("api/v1/roles", new CreateRoleRequest(
            "مراجع مبيعات", "Sales Auditor", "Can view & export sales", true,
            [Permissions.Sales.View, Permissions.Sales.Export, Permissions.MasterData.CatalogView]));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = (await createResp.Content.ReadFromJsonAsync<RoleDetailDto>())!;
        Assert.Equal(3, created.PermissionCodes.Count);

        // Update custom role permissions
        var updateResp = await admin.PutAsJsonAsync($"api/v1/roles/{created.Id}", new UpdateRoleRequest(
            "مراجع مبيعات محدث", "Sales Auditor Updated", "Updated", true, created.RowVersion,
            [Permissions.Sales.View, Permissions.Sales.Approve]));
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var updated = (await updateResp.Content.ReadFromJsonAsync<RoleDetailDto>())!;
        Assert.Equal(2, updated.PermissionCodes.Count);

        // Delete unused custom role
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"api/v1/roles/{created.Id}")).StatusCode);
    }

    [Fact]
    public async Task WarehouseKeeper_AndSalesRepWithAndWithoutCar_EnforceWarehouseAccess()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();

        // Create Main Warehouse + Sub-Warehouse A + Rep Car Warehouse B
        var whMain = (await (await admin.PostAsJsonAsync("api/v1/warehouses",
            new CreateWarehouseRequest("WH-MAIN", "الرئيسي", "Main Warehouse", WarehouseType.Main, null))).Content.ReadFromJsonAsync<WarehouseDto>())!;
        var whSub = (await (await admin.PostAsJsonAsync("api/v1/warehouses",
            new CreateWarehouseRequest("WH-SUB", "فرع 1", "Sub Branch 1", WarehouseType.SubWarehouse, null))).Content.ReadFromJsonAsync<WarehouseDto>())!;

        var repWithCar = (await (await admin.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-CAR", "مندوب سيارة", "Rep With Car", null, null))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;
        var whCar = (await (await admin.PostAsJsonAsync("api/v1/warehouses",
            new CreateWarehouseRequest("WH-CAR", "سيارة المندوب", "Rep Car Warehouse", WarehouseType.SubWarehouse, repWithCar.Id))).Content.ReadFromJsonAsync<WarehouseDto>())!;

        // Rep without car warehouse is allowed (e.g. owner/seller issuing from Main Warehouse)
        var repNoCar = (await (await admin.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-MAIN", "مندوب بدون سيارة", "Rep Without Car", null, null))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;

        var roles = await admin.GetFromJsonAsync<PagedResult<RoleDto>>("api/v1/roles?pageSize=20");
        var keeperRole = roles!.Items.First(r => r.NameEn == "Warehouse Keeper");
        var repRole = roles.Items.First(r => r.NameEn == "Sales Representative");

        // 1. Warehouse Keeper assigned ONLY to whSub
        var keeperResp = await admin.PostAsJsonAsync("api/v1/users", new CreateUserRequest(
            "keeper1", "أمين 1", "Keeper 1", "Keeper@123", keeperRole.Id, true, [whSub.Id], null));
        Assert.Equal(HttpStatusCode.Created, keeperResp.StatusCode);

        var keeperClient = factory.CreateClient();
        var keeperLogin = await (await keeperClient.PostAsJsonAsync("api/v1/auth/login",
            new LoginRequest("keeper1", "Keeper@123"))).Content.ReadFromJsonAsync<LoginResponse>();
        keeperClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", keeperLogin!.AccessToken);

        var keeperWarehouses = await keeperClient.GetFromJsonAsync<PagedResult<WarehouseDto>>("api/v1/warehouses");
        Assert.Single(keeperWarehouses!.Items);
        Assert.Equal(whSub.Id, keeperWarehouses.Items[0].Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await keeperClient.GetAsync($"api/v1/warehouses/{whMain.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await keeperClient.GetAsync($"api/v1/warehouses/{whCar.Id}")).StatusCode);

        // 2. Sales Rep WITH car automatically gets access to their car warehouse (even with AssignedWarehouseIds = [])
        var repCarUserResp = await admin.PostAsJsonAsync("api/v1/users", new CreateUserRequest(
            "repcar1", "مندوب 1", "Rep Car 1", "RepCar@123", repRole.Id, true, [], repWithCar.Id));
        Assert.Equal(HttpStatusCode.Created, repCarUserResp.StatusCode);

        var repCarClient = factory.CreateClient();
        var repCarLogin = await (await repCarClient.PostAsJsonAsync("api/v1/auth/login",
            new LoginRequest("repcar1", "RepCar@123"))).Content.ReadFromJsonAsync<LoginResponse>();
        Assert.Contains(whCar.Id, repCarLogin!.User.AllowedWarehouseIds);
        repCarClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", repCarLogin.AccessToken);

        var repCarWarehouses = await repCarClient.GetFromJsonAsync<PagedResult<WarehouseDto>>("api/v1/warehouses");
        Assert.Single(repCarWarehouses!.Items);
        Assert.Equal(whCar.Id, repCarWarehouses.Items[0].Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await repCarClient.GetAsync($"api/v1/warehouses/{whMain.Id}")).StatusCode);

        // 3. Sales Rep WITHOUT car assigned to Main Warehouse accesses Main Warehouse
        var repMainUserResp = await admin.PostAsJsonAsync("api/v1/users", new CreateUserRequest(
            "repmain1", "مندوب رئيسي", "Rep Main 1", "RepMain@123", repRole.Id, true, [whMain.Id], repNoCar.Id));
        Assert.Equal(HttpStatusCode.Created, repMainUserResp.StatusCode);

        var repMainClient = factory.CreateClient();
        var repMainLogin = await (await repMainClient.PostAsJsonAsync("api/v1/auth/login",
            new LoginRequest("repmain1", "RepMain@123"))).Content.ReadFromJsonAsync<LoginResponse>();
        repMainClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", repMainLogin!.AccessToken);

        var repMainWarehouses = await repMainClient.GetFromJsonAsync<PagedResult<WarehouseDto>>("api/v1/warehouses");
        Assert.Single(repMainWarehouses!.Items);
        Assert.Equal(whMain.Id, repMainWarehouses.Items[0].Id);
    }

    [Fact]
    public async Task LiveRevocation_AndPasswordReset_AndDeactivation_TakeEffectImmediately()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();

        var role = (await (await admin.PostAsJsonAsync("api/v1/roles", new CreateRoleRequest(
            "مؤقت", "Temp Role", null, true, [Permissions.MasterData.CatalogView]))).Content.ReadFromJsonAsync<RoleDetailDto>())!;

        var user = (await (await admin.PostAsJsonAsync("api/v1/users", new CreateUserRequest(
            "tempuser", "مؤقت", "Temp User", "Initial@123", role.Id, true, [], null))).Content.ReadFromJsonAsync<UserDto>())!;

        var userClient = factory.CreateClient();
        var loginResp = await (await userClient.PostAsJsonAsync("api/v1/auth/login",
            new LoginRequest("tempuser", "Initial@123"))).Content.ReadFromJsonAsync<LoginResponse>();
        userClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loginResp!.AccessToken);

        // Initially succeeds
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("api/v1/products")).StatusCode);

        // Remove CatalogView permission from role -> existing JWT immediately gets 403
        await admin.PutAsJsonAsync($"api/v1/roles/{role.Id}", new UpdateRoleRequest(
            role.NameAr, role.NameEn, null, true, role.RowVersion, []));
        Assert.Equal(HttpStatusCode.Forbidden, (await userClient.GetAsync("api/v1/products")).StatusCode);

        // Reset password revokes existing refresh token
        var resetResp = await admin.PostAsJsonAsync($"api/v1/users/{user.Id}/reset-password",
            new ResetUserPasswordRequest("NewPass@456"));
        Assert.Equal(HttpStatusCode.NoContent, resetResp.StatusCode);

        var oldRefreshResp = await userClient.PostAsJsonAsync("api/v1/auth/refresh",
            new RefreshTokenRequest(loginResp.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, oldRefreshResp.StatusCode);

        // Deactivate user -> existing JWT immediately rejected with 401
        var latestUser = (await admin.GetFromJsonAsync<UserDto>($"api/v1/users/{user.Id}"))!;
        await admin.PutAsJsonAsync($"api/v1/users/{user.Id}", new UpdateUserRequest(
            latestUser.Username, latestUser.FullNameAr, latestUser.FullNameEn, latestUser.RoleId,
            IsActive: false, [], null, latestUser.RowVersion));

        Assert.Equal(HttpStatusCode.Unauthorized, (await userClient.GetAsync("api/v1/auth/me")).StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("CHANGE_THIS_IN_PRODUCTION_TO_A_LONG_SECRET_KEY_32_CHARS_MIN")]
    [InlineData("too_short_key")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void JwtConfiguration_MissingPlaceholderOrWeakSigningKey_PreventsStartup(string badKey)
    {
        using var customFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:DefaultConnection", factory.ConnectionString);
            builder.UseSetting("Jwt:Issuer", "SalesSystem.Test");
            builder.UseSetting("Jwt:Audience", "SalesSystem.TestClients");
            builder.UseSetting("Jwt:SigningKey", badKey);
            builder.UseSetting("Jwt:AccessTokenMinutes", "15");
        });

        var ex = Assert.ThrowsAny<Exception>(() => customFactory.CreateClient());
        if (!string.IsNullOrEmpty(badKey))
        {
            Assert.DoesNotContain(badKey, ex.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void JwtConfiguration_OmittedSigningKey_PreventsStartup()
    {
        using var customFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = factory.ConnectionString,
                    ["Jwt:Issuer"] = "SalesSystem.Test",
                    ["Jwt:Audience"] = "SalesSystem.TestClients",
                    ["Jwt:SigningKey"] = null,
                    ["Jwt:AccessTokenMinutes"] = "15"
                });
            });
        });

        var ex = Assert.Throws<OptionsValidationException>(() => customFactory.CreateClient());
        Assert.Contains("Jwt:SigningKey is missing", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task JwtConfiguration_AndExplicitPermissions_LoginRefreshAndAdminRoleAuthorizationWork()
    {
        // 1. Valid secure key startup (factory) supports login, refresh, and authorized Admin workflows
        var loginClient = factory.CreateClient();
        var loginResp = await loginClient.PostAsJsonAsync("api/v1/auth/login", new LoginRequest("admin", "Admin@12345", "JwtVerify"));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        var login = (await loginResp.Content.ReadFromJsonAsync<LoginResponse>())!;
        Assert.NotEmpty(login.AccessToken);
        Assert.NotEmpty(login.RefreshToken);
        Assert.Contains(Permissions.Reports.View, login.User.Permissions);
        Assert.Contains(Permissions.Treasury.View, login.User.Permissions);

        // 2. Refresh token flow succeeds
        var refreshResp = await loginClient.PostAsJsonAsync("api/v1/auth/refresh", new RefreshTokenRequest(login.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, refreshResp.StatusCode);
        var refreshed = (await refreshResp.Content.ReadFromJsonAsync<LoginResponse>())!;
        Assert.NotEmpty(refreshed.AccessToken);

        // 3. Authenticated Admin with explicit Reports.View & Treasury.View accesses reports and salaries
        loginClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", refreshed.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await loginClient.GetAsync("api/v1/reports/sales")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await loginClient.GetAsync("api/v1/salaries/representatives")).StatusCode);

        // 4. Custom user with Reports.View but WITHOUT Treasury.View accesses reports (200) and gets 403 on salaries
        var reportsOnlyClient = await factory.CreateUserClientAsync(
            "reports_no_treasury",
            "User@12345",
            [Permissions.Reports.View],
            []);
        Assert.Equal(HttpStatusCode.OK, (await reportsOnlyClient.GetAsync("api/v1/reports/sales")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reportsOnlyClient.GetAsync("api/v1/salaries/representatives")).StatusCode);
    }
}

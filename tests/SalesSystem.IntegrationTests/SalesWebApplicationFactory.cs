using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Respawn;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Contracts.Auth;
using SalesSystem.Infrastructure.Persistence;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace SalesSystem.IntegrationTests;

public sealed class SalesWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _dbName = $"SalesSystem_Test_{Guid.NewGuid():N}";
    private Respawner? _respawner;

    public string ConnectionString =>
        $"Server=(localdb)\\MSSQLLocalDB;Database={_dbName};Trusted_Connection=True;MultipleActiveResultSets=True;TrustServerCertificate=True";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection", ConnectionString);
        builder.UseSetting("Jwt:Issuer", "SalesSystem.Test");
        builder.UseSetting("Jwt:Audience", "SalesSystem.TestClients");
        builder.UseSetting("Jwt:SigningKey", "INTEGRATION_TEST_SIGNING_KEY_AT_LEAST_32_CHARS_LONG");
        builder.UseSetting("Jwt:AccessTokenMinutes", "30");
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        await DbInitializer.InitializeAsync(scope.ServiceProvider, config);

        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync();
        _respawner = await Respawner.CreateAsync(conn, new RespawnerOptions
        {
            DbAdapter = DbAdapter.SqlServer,
            TablesToIgnore = ["__EFMigrationsHistory"]
        });
    }

    public async Task ResetDatabaseAsync()
    {
        if (_respawner is not null)
        {
            await using var conn = new SqlConnection(ConnectionString);
            await conn.OpenAsync();
            await _respawner.ResetAsync(conn);
        }

        using var scope = Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ISystemSettingsCache>().Invalidate();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        await DbInitializer.InitializeAsync(scope.ServiceProvider, config);
    }

    public async Task<HttpClient> CreateAuthenticatedClientAsync()
    {
        var client = CreateClient();
        var resp = await client.PostAsJsonAsync("api/v1/auth/login", new LoginRequest("admin", "Admin@12345", "IntegrationTest"));
        resp.EnsureSuccessStatusCode();
        var login = await resp.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        return client;
    }

    public async Task<HttpClient> CreateUserClientAsync(
        string username,
        string password,
        IEnumerable<string> permissions,
        IEnumerable<int> warehouseIds)
    {
        using (var scope = Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

            var role = new SalesSystem.Domain.Entities.Security.Role
            {
                NameAr = $"دور_{username}",
                NameEn = $"Role_{username}_{Guid.NewGuid():N}",
                IsSystemRole = false,
                IsActive = true,
                Permissions = permissions.Select(p => new SalesSystem.Domain.Entities.Security.RolePermission
                {
                    PermissionCode = p
                }).ToList()
            };
            db.Roles.Add(role);
            await db.SaveChangesAsync();

            var user = new SalesSystem.Domain.Entities.Security.AppUser
            {
                Username = username,
                FullNameAr = username,
                FullNameEn = username,
                PasswordHash = hasher.HashPassword(password),
                RoleId = role.Id,
                IsActive = true,
                WarehouseAccesses = warehouseIds.Select(w => new SalesSystem.Domain.Entities.Security.UserWarehouseAccess
                {
                    WarehouseId = w
                }).ToList()
            };
            db.Users.Add(user);
            await db.SaveChangesAsync();
        }

        var client = CreateClient();
        var resp = await client.PostAsJsonAsync("api/v1/auth/login", new LoginRequest(username, password, "TestUser"));
        resp.EnsureSuccessStatusCode();
        var login = await resp.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        return client;
    }

    public new async Task DisposeAsync()
    {
        using (var scope = Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.EnsureDeletedAsync();
        }
        await base.DisposeAsync();
    }
}

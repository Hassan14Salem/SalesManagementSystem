using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Import;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Infrastructure.Export;
using SalesSystem.Infrastructure.Import;
using SalesSystem.Infrastructure.Persistence;
using SalesSystem.Infrastructure.Security;
using SalesSystem.Infrastructure.Services;

namespace SalesSystem.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");

        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                sql.EnableRetryOnFailure(maxRetryCount: 3);
            }));

        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();

        services.AddScoped<IAuditLogger, AuditLogger>();
        services.AddScoped<IMasterDataUsageGuard, MasterDataUsageGuard>();
        services.AddScoped<IDatabaseBackupExecutionEngine, DatabaseBackupExecutionEngine>();
        services.AddMemoryCache();
        services.AddSingleton<ISystemSettingsCache, MemorySystemSettingsCache>();
        services.AddSingleton<IExcelExportService, ClosedXmlExcelExportService>();
        services.AddSingleton<IPdfExportService, QuestPdfExportService>();
        services.AddSingleton<IExcelImportService, ClosedXmlExcelImportService>();

        return services;
    }
}

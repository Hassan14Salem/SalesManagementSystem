using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Modules.SystemOperations;
using SalesSystem.Infrastructure.Persistence;

namespace SalesSystem.Infrastructure.Services;

public sealed class DatabaseBackupExecutionEngine(
    AppDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime) : IDatabaseBackupExecutionEngine
{
    public async Task ExecuteBackupAsync(string targetFilePath, string backupName, CancellationToken cancellationToken = default)
    {
        if (BackupPathValidator.ContainsInvalidControlChars(targetFilePath) ||
            BackupPathValidator.ContainsInvalidControlChars(backupName))
        {
            throw new ArgumentException("Backup path or name contains disallowed control characters.");
        }

        var targetDir = Path.GetDirectoryName(targetFilePath);
        if (!string.IsNullOrWhiteSpace(targetDir) && !Directory.Exists(targetDir))
        {
            Directory.CreateDirectory(targetDir);
        }

        if (db.Database.IsSqlServer())
        {
            var dbConnection = db.Database.GetDbConnection();
            var dbName = dbConnection.Database;
            if (string.IsNullOrWhiteSpace(dbName) || BackupPathValidator.ContainsInvalidControlChars(dbName))
                throw new InvalidOperationException("Target database name is invalid.");

            var escapedDbName = BackupPathValidator.EscapeSqlIdentifier(dbName);
            var safePath = BackupPathValidator.EscapeSqlStringLiteral(targetFilePath);
            var safeName = BackupPathValidator.EscapeSqlStringLiteral(backupName);

            // SQL Server BACKUP DATABASE / RESTORE VERIFYONLY syntax does not support parameterization
            // for database identifiers or disk paths; dbName is bracket-escaped and paths are validated.
            var sql = $@"
                BACKUP DATABASE [{escapedDbName}] TO DISK = N'{safePath}' WITH FORMAT, INIT, NAME = N'{safeName}', SKIP, NOREWIND, NOUNLOAD, STATS = 10;
                RESTORE VERIFYONLY FROM DISK = N'{safePath}';
            ";
            await db.Database.ExecuteSqlRawAsync(sql, cancellationToken);
        }
        else
        {
            // Simulated backup generation for testing and non-SQL Server providers
            var mockContent = $"SALES_SYSTEM_BACKUP_DUMP\nTimestamp: {dateTime.UtcNow:O}\nUser: {currentUser.Username}\nVersion: 1.0\nName: {backupName}";
            await File.WriteAllTextAsync(targetFilePath, mockContent, cancellationToken);
        }
    }

    public async Task ExecuteRestoreAsync(string sourceFilePath, CancellationToken cancellationToken = default)
    {
        if (BackupPathValidator.ContainsInvalidControlChars(sourceFilePath))
            throw new ArgumentException("Restore file path contains disallowed control characters.");

        if (!File.Exists(sourceFilePath))
            throw new FileNotFoundException("Backup file not found.");

        if (db.Database.IsSqlServer())
        {
            var rawConnStr = db.Database.GetConnectionString();
            if (string.IsNullOrWhiteSpace(rawConnStr))
            {
                rawConnStr = db.Database.GetDbConnection().ConnectionString;
            }

            var builder = new SqlConnectionStringBuilder(rawConnStr)
            {
                InitialCatalog = "master",
                Pooling = false
            };

            var dbName = db.Database.GetDbConnection().Database;
            if (string.IsNullOrWhiteSpace(dbName) || BackupPathValidator.ContainsInvalidControlChars(dbName))
                throw new InvalidOperationException("Target database name is invalid.");

            var escapedDbName = BackupPathValidator.EscapeSqlIdentifier(dbName);
            var safePath = BackupPathValidator.EscapeSqlStringLiteral(sourceFilePath);

            // Release connection pools holding the target database
            SqlConnection.ClearAllPools();

            await using var masterConn = new SqlConnection(builder.ConnectionString);
            await masterConn.OpenAsync(cancellationToken);

            // TRY/CATCH ensures the database is returned to MULTI_USER mode even if RESTORE fails.
            var sql = $@"
                BEGIN TRY
                    ALTER DATABASE [{escapedDbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    RESTORE DATABASE [{escapedDbName}] FROM DISK = N'{safePath}' WITH REPLACE;
                    ALTER DATABASE [{escapedDbName}] SET MULTI_USER;
                END TRY
                BEGIN CATCH
                    IF EXISTS (SELECT 1 FROM sys.databases WHERE name = N'{BackupPathValidator.EscapeSqlStringLiteral(dbName)}' AND user_access_desc = 'SINGLE_USER')
                    BEGIN
                        ALTER DATABASE [{escapedDbName}] SET MULTI_USER;
                    END
                    ;THROW;
                END CATCH;
            ";

            await using var cmd = masterConn.CreateCommand();
            cmd.CommandText = sql;
            cmd.CommandTimeout = 300;
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}

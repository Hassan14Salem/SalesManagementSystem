using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.SystemOperations;
using SalesSystem.Domain.Entities.SystemOperations;

namespace SalesSystem.Application.Modules.SystemOperations;

public sealed class DatabaseBackupService(
    IApplicationDbContext db,
    IDatabaseBackupExecutionEngine backupEngine,
    ICurrentUserService currentUser,
    IAuditLogger auditLogger,
    IDateTimeProvider dateTime,
    ILogger<DatabaseBackupService> logger) : IDatabaseBackupService
{
    private static readonly SemaphoreSlim OperationLock = new(1, 1);

    private static string DefaultBackupRoot => Path.Combine(AppContext.BaseDirectory, "backups");

    public async Task<Result<BackupRecordDto>> CreateBackupAsync(
        CreateBackupRequest request,
        CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<BackupRecordDto>(Permissions.SystemAdmin.BackupManage) is { } authError)
            return authError;

        if (!await OperationLock.WaitAsync(0, ct))
        {
            return Result<BackupRecordDto>.Failure(
                "Backup.OperationInProgress",
                "Another backup or restore operation is already in progress. Please try again later.",
                ErrorType.Conflict);
        }

        try
        {
            var setting = await db.SystemSettings.FirstOrDefaultAsync(ct);
            var rootRes = BackupPathValidator.ValidateAndResolveRoot(setting?.BackupDirectoryPath, DefaultBackupRoot);
            if (rootRes.IsFailure)
                return Result<BackupRecordDto>.Failure(rootRes.Error!);

            var dirRes = BackupPathValidator.ValidateDestinationDirectory(rootRes.Value!, request.CustomDestinationPath);
            if (dirRes.IsFailure)
                return Result<BackupRecordDto>.Failure(dirRes.Error!);

            var baseDir = dirRes.Value!;
            try
            {
                Directory.CreateDirectory(baseDir);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to create backup directory {BackupDirectory}.", baseDir);
                return Result<BackupRecordDto>.Failure(
                    "Backup.DirectoryCreationFailed",
                    "Could not prepare the backup directory.",
                    ErrorType.Validation);
            }

            var timestamp = dateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff");
            var uniqueSuffix = Guid.NewGuid().ToString("N")[..8];
            var fileName = $"SalesSystem_Backup_{timestamp}_{uniqueSuffix}.bak";
            var fullPath = Path.Combine(baseDir, fileName);

            var record = new DatabaseBackupRecord
            {
                FileName = fileName,
                FilePath = fullPath,
                Status = BackupStatus.InProgress,
                Notes = request.Notes,
                IsAutomated = false,
                CreatedBy = currentUser.Username ?? "System"
            };

            db.DatabaseBackupRecords.Add(record);
            await db.SaveChangesAsync(ct);

            try
            {
                await backupEngine.ExecuteBackupAsync(fullPath, fileName, ct);

                var fileInfo = new FileInfo(fullPath);
                if (!fileInfo.Exists || fileInfo.Length <= 0)
                {
                    record.Status = BackupStatus.Failed;
                    record.ErrorMessage = "Backup verification failed: output file is missing or empty.";
                    record.CompletedAtUtc = dateTime.UtcNow;
                    await db.SaveChangesAsync(ct);

                    logger.LogError("Backup verification failed for {FileName}: exists={Exists}, size={Size}.", fileName, fileInfo.Exists, fileInfo.Exists ? fileInfo.Length : 0);
                    return Result<BackupRecordDto>.Failure(
                        "Backup.VerificationFailed",
                        "Backup completed but verification failed.",
                        ErrorType.Unexpected);
                }

                record.FileSizeBytes = fileInfo.Length;
                record.Status = BackupStatus.Success;
                record.CompletedAtUtc = dateTime.UtcNow;

                if (setting != null)
                {
                    setting.LastBackupAtUtc = dateTime.UtcNow;
                }

                await db.SaveChangesAsync(ct);

                await auditLogger.LogAsync(
                    "CreateBackup",
                    "DatabaseBackup",
                    record.Id.ToString(),
                    null,
                    new { record.FileName, record.FileSizeBytes, record.Status },
                    ct);

                return Result<BackupRecordDto>.Success(MapToDto(record));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Backup execution failed for {FileName}.", fileName);
                record.Status = BackupStatus.Failed;
                record.ErrorMessage = "Backup execution failed.";
                record.CompletedAtUtc = dateTime.UtcNow;
                await db.SaveChangesAsync(ct);

                return Result<BackupRecordDto>.Failure(
                    "Backup.ExecutionFailed",
                    "Backup execution failed. Please contact the administrator with the correlation ID.",
                    ErrorType.Unexpected);
            }
        }
        finally
        {
            OperationLock.Release();
        }
    }

    public async Task<Result<PagedResult<BackupRecordDto>>> GetBackupHistoryAsync(
        PagedRequest request,
        CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<BackupRecordDto>>(Permissions.SystemAdmin.BackupManage) is { } authError)
            return authError;

        var query = db.DatabaseBackupRecords.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(x =>
                x.FileName.Contains(term) ||
                x.FilePath.Contains(term) ||
                (x.CreatedBy != null && x.CreatedBy.Contains(term)) ||
                (x.Notes != null && x.Notes.Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(x => x.CreatedAtUtc)
            .ThenByDescending(x => x.Id)
            .Skip((request.PageNumber - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(ct);

        return Result<PagedResult<BackupRecordDto>>.Success(
            new PagedResult<BackupRecordDto>(
                items.Select(MapToDto).ToList(),
                totalCount,
                request.PageNumber,
                request.PageSize));
    }

    public async Task<Result<BackupSummaryDto>> GetBackupSummaryAsync(CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<BackupSummaryDto>(Permissions.SystemAdmin.BackupManage) is { } authError)
            return authError;

        var setting = await db.SystemSettings.FirstOrDefaultAsync(ct);
        var totalBackups = await db.DatabaseBackupRecords.CountAsync(ct);
        var lastBackup = await db.DatabaseBackupRecords
            .OrderByDescending(x => x.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

        var configuredPath = !string.IsNullOrWhiteSpace(setting?.BackupDirectoryPath)
            ? setting.BackupDirectoryPath
            : DefaultBackupRoot;

        return Result<BackupSummaryDto>.Success(new BackupSummaryDto(
            totalBackups,
            lastBackup?.CreatedAtUtc,
            lastBackup?.FileName,
            lastBackup is null ? null : (BackupStatusContract)lastBackup.Status,
            configuredPath,
            setting?.EnableBackupNotifications ?? true,
            setting?.BackupReminderDays ?? 7));
    }

    public async Task<Result> RestoreBackupAsync(
        RestoreBackupRequest request,
        CancellationToken ct = default)
    {
        if (currentUser.CheckPermission(Permissions.SystemAdmin.BackupRestore) is { } authError)
            return authError;

        if (string.IsNullOrWhiteSpace(request.ConfirmationText) ||
            !string.Equals(request.ConfirmationText.Trim(), "RESTORE", StringComparison.Ordinal))
        {
            return Result.Failure(
                "Backup.InvalidConfirmation",
                "Confirmation text must be exactly 'RESTORE' to proceed.",
                ErrorType.Validation);
        }

        if (!await OperationLock.WaitAsync(0, ct))
        {
            return Result.Failure(
                "Backup.OperationInProgress",
                "Another backup or restore operation is already in progress. Please try again later.",
                ErrorType.Conflict);
        }

        try
        {
            var setting = await db.SystemSettings.FirstOrDefaultAsync(ct);
            var rootRes = BackupPathValidator.ValidateAndResolveRoot(setting?.BackupDirectoryPath, DefaultBackupRoot);
            if (rootRes.IsFailure)
                return Result.Failure(rootRes.Error!);

            var pathRes = BackupPathValidator.ValidateRestoreFilePath(rootRes.Value!, request.BackupFilePath);
            if (pathRes.IsFailure)
                return Result.Failure(pathRes.Error!);

            var resolvedPath = pathRes.Value!;
            if (!File.Exists(resolvedPath))
            {
                return Result.Failure(
                    "Backup.FileNotFound",
                    "The requested backup file was not found.",
                    ErrorType.NotFound);
            }

            try
            {
                await backupEngine.ExecuteRestoreAsync(resolvedPath, ct);

                await auditLogger.LogAsync(
                    "RestoreDatabase",
                    "DatabaseBackup",
                    "0",
                    null,
                    new { FileName = Path.GetFileName(resolvedPath), RestoredAt = dateTime.UtcNow },
                    ct);

                return Result.Success();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Database restore failed for file {FileName}.", Path.GetFileName(resolvedPath));

                try
                {
                    await auditLogger.LogAsync(
                        "RestoreDatabaseFailed",
                        "DatabaseBackup",
                        "0",
                        null,
                        new { FileName = Path.GetFileName(resolvedPath), FailedAt = dateTime.UtcNow },
                        ct);
                }
                catch (Exception auditEx)
                {
                    logger.LogWarning(auditEx, "Failed to record audit log for failed restore attempt.");
                }

                return Result.Failure(
                    "Backup.RestoreFailed",
                    "Database restore failed. Please contact the administrator with the correlation ID.",
                    ErrorType.Unexpected);
            }
        }
        finally
        {
            OperationLock.Release();
        }
    }

    private static BackupRecordDto MapToDto(DatabaseBackupRecord r) =>
        new(
            r.Id,
            r.FileName,
            r.FilePath,
            r.FileSizeBytes,
            FormatBytes(r.FileSizeBytes),
            (BackupStatusContract)r.Status,
            r.ErrorMessage,
            r.IsAutomated,
            r.Notes,
            r.CreatedAtUtc,
            r.CreatedBy,
            r.CompletedAtUtc);

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024)
            return $"{bytes} B";
        if (bytes < 1024 * 1024)
            return $"{bytes / 1024.0:F1} KB";
        return $"{bytes / (1024.0 * 1024.0):F2} MB";
    }
}

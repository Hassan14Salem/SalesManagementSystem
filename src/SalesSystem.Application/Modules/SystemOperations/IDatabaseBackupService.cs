using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.SystemOperations;

namespace SalesSystem.Application.Modules.SystemOperations;

public interface IDatabaseBackupService
{
    Task<Result<BackupRecordDto>> CreateBackupAsync(
        CreateBackupRequest request,
        CancellationToken ct = default);

    Task<Result<PagedResult<BackupRecordDto>>> GetBackupHistoryAsync(
        PagedRequest request,
        CancellationToken ct = default);

    Task<Result<BackupSummaryDto>> GetBackupSummaryAsync(
        CancellationToken ct = default);

    Task<Result> RestoreBackupAsync(
        RestoreBackupRequest request,
        CancellationToken ct = default);
}

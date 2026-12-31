using SalesSystem.Domain.Common;

namespace SalesSystem.Domain.Entities.SystemOperations;

public class DatabaseBackupRecord : AuditableEntity
{
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
    public BackupStatus Status { get; set; } = BackupStatus.InProgress;
    public string? ErrorMessage { get; set; }
    public bool IsAutomated { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
}

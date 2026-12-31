namespace SalesSystem.Application.Abstractions.Persistence;

public interface IDatabaseBackupExecutionEngine
{
    Task ExecuteBackupAsync(string targetFilePath, string backupName, CancellationToken cancellationToken = default);
    Task ExecuteRestoreAsync(string sourceFilePath, CancellationToken cancellationToken = default);
}

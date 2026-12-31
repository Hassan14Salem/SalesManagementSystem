using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.Logging.Abstractions;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Modules.SystemOperations;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.SystemOperations;
using SalesSystem.Domain.Entities.Settings;
using SalesSystem.Domain.Entities.SystemOperations;
using Xunit;

namespace SalesSystem.UnitTests.SystemOperations;

public sealed class BackupSecurityTests
{
    private static readonly string TestRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "SalesSys_BackupRoot_UnitTest"));

    [Fact]
    public void ValidateDestinationDirectory_AllowsRootAndNestedSubdirectory()
    {
        var rootRes = BackupPathValidator.ValidateDestinationDirectory(TestRoot, null);
        Assert.True(rootRes.IsSuccess);
        Assert.Equal(TestRoot, rootRes.Value);

        var nested = Path.Combine(TestRoot, "daily");
        var nestedRes = BackupPathValidator.ValidateDestinationDirectory(TestRoot, nested);
        Assert.True(nestedRes.IsSuccess);
        Assert.Equal(Path.GetFullPath(nested), nestedRes.Value);
    }

    [Theory]
    [InlineData(@"..\other")]
    [InlineData(@"daily\..\..\outside")]
    [InlineData(@"\\server\share\backups")]
    [InlineData(@"//server/share/backups")]
    [InlineData(@"bad\0path")]
    [InlineData("bad\npath")]
    public void ValidateDestinationDirectory_RejectsTraversalUncAndControlChars(string requested)
    {
        var normalized = requested.Replace(@"\0", "\0");
        var res = BackupPathValidator.ValidateDestinationDirectory(TestRoot, normalized);
        Assert.True(res.IsFailure);
        Assert.Equal(ErrorType.Validation, res.Error!.Type);
    }

    [Fact]
    public void ValidateDestinationDirectory_RejectsPrefixBoundaryEscape()
    {
        var siblingWithSamePrefix = TestRoot + "Evil";
        var res = BackupPathValidator.ValidateDestinationDirectory(TestRoot, siblingWithSamePrefix);
        Assert.True(res.IsFailure);
        Assert.Equal("Backup.PathOutsideRoot", res.Error!.Code);
    }

    [Fact]
    public void ValidateRestoreFilePath_AllowsBakInsideRoot()
    {
        var validPath = Path.Combine(TestRoot, "SalesSystem_Backup_20261224_120000_000_abcdef12.bak");
        var res = BackupPathValidator.ValidateRestoreFilePath(TestRoot, validPath);
        Assert.True(res.IsSuccess);
        Assert.Equal(Path.GetFullPath(validPath), res.Value);
    }

    [Theory]
    [InlineData("backup.txt")]
    [InlineData("backup.sql")]
    [InlineData("backup")]
    public void ValidateRestoreFilePath_RejectsNonBakExtensions(string fileName)
    {
        var res = BackupPathValidator.ValidateRestoreFilePath(TestRoot, Path.Combine(TestRoot, fileName));
        Assert.True(res.IsFailure);
        Assert.Equal("Backup.InvalidExtension", res.Error!.Code);
    }

    [Theory]
    [InlineData(@"..\outside.bak")]
    [InlineData(@"\\server\share\backup.bak")]
    [InlineData(@"//server/share/backup.bak")]
    [InlineData(@"backup\0.bak")]
    [InlineData("backup\r.bak")]
    public void ValidateRestoreFilePath_RejectsTraversalUncAndControlChars(string requested)
    {
        var normalized = requested.Replace(@"\0", "\0");
        var res = BackupPathValidator.ValidateRestoreFilePath(TestRoot, normalized);
        Assert.True(res.IsFailure);
        Assert.Equal(ErrorType.Validation, res.Error!.Type);
    }

    [Fact]
    public void ValidateRestoreFilePath_RejectsOutsideRootAbsolutePath()
    {
        var outside = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "OtherFolder_Backup", "evil.bak"));
        var res = BackupPathValidator.ValidateRestoreFilePath(TestRoot, outside);
        Assert.True(res.IsFailure);
        Assert.Equal("Backup.PathOutsideRoot", res.Error!.Code);
    }

    [Fact]
    public void SqlEscapingHelpers_EscapeClosingBracketsAndSingleQuotes()
    {
        Assert.Equal("Sales]]Db", BackupPathValidator.EscapeSqlIdentifier("Sales]Db"));
        Assert.Equal("C:\\dir\\it''s.bak", BackupPathValidator.EscapeSqlStringLiteral("C:\\dir\\it's.bak"));
    }

    [Fact]
    public void ValidatePaths_RejectsDirectoryJunctionEscapingApprovedRoot()
    {
        if (!OperatingSystem.IsWindows())
            return; // Junction test via mklink /J applies to Windows filesystems only

        var tempBase = Path.Combine(Path.GetTempPath(), $"SalesSys_JunctionTest_{Guid.NewGuid():N}");
        var approvedRoot = Path.Combine(tempBase, "Approved");
        var outsideDir = Path.Combine(tempBase, "Outside");
        var junctionPath = Path.Combine(approvedRoot, "EscapeLink");

        Directory.CreateDirectory(approvedRoot);
        Directory.CreateDirectory(outsideDir);
        try
        {
            var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junctionPath}\" \"{outsideDir}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(5000);
            if (proc is null || proc.ExitCode != 0 || !Directory.Exists(junctionPath))
                return; // Environment does not permit junction creation

            var dirRes = BackupPathValidator.ValidateDestinationDirectory(approvedRoot, junctionPath);
            Assert.True(dirRes.IsFailure);
            Assert.Equal("Backup.SymlinkNotAllowed", dirRes.Error!.Code);

            var fileRes = BackupPathValidator.ValidateRestoreFilePath(approvedRoot, Path.Combine(junctionPath, "evil.bak"));
            Assert.True(fileRes.IsFailure);
            Assert.Equal("Backup.SymlinkNotAllowed", fileRes.Error!.Code);
        }
        finally
        {
            try { if (Directory.Exists(junctionPath)) Directory.Delete(junctionPath, false); } catch { }
            try { if (Directory.Exists(tempBase)) Directory.Delete(tempBase, true); } catch { }
        }
    }

    [Fact]
    public async Task CreateBackupAsync_RejectsZeroByteOutput_AndDoesNotReportSuccess()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"SalesSys_ZeroByte_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            var records = new List<DatabaseBackupRecord>();
            var db = CreateFakeDb([new SystemSetting { BackupDirectoryPath = tempRoot }], records);
            var engine = new FakeBackupEngine(onBackup: (path, _) =>
            {
                File.WriteAllBytes(path, []);
                return Task.CompletedTask;
            });
            var audit = new FakeAuditLogger();
            var svc = new DatabaseBackupService(db, engine, new FakeAdminUser(), audit, new FakeClock(), NullLogger<DatabaseBackupService>.Instance);

            var res = await svc.CreateBackupAsync(new CreateBackupRequest(null, "zero byte test"));
            Assert.True(res.IsFailure);
            Assert.Equal("Backup.VerificationFailed", res.Error!.Code);
            Assert.Single(records);
            Assert.Equal(BackupStatus.Failed, records[0].Status);
        }
        finally
        {
            try { Directory.Delete(tempRoot, true); } catch { }
        }
    }

    [Fact]
    public async Task CreateBackupAsync_PreventsConcurrentExecution_AndReleasesLockAfterward()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"SalesSys_LockTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var callCount = 0;

            var records = new List<DatabaseBackupRecord>();
            var db = CreateFakeDb([new SystemSetting { BackupDirectoryPath = tempRoot }], records);
            var engine = new FakeBackupEngine(onBackup: async (path, _) =>
            {
                var n = Interlocked.Increment(ref callCount);
                if (n == 1)
                {
                    entered.SetResult();
                    await release.Task;
                }
                await File.WriteAllTextAsync(path, "fake-bak-content");
            });
            var svc = new DatabaseBackupService(db, engine, new FakeAdminUser(), new FakeAuditLogger(), new FakeClock(), NullLogger<DatabaseBackupService>.Instance);

            var firstTask = svc.CreateBackupAsync(new CreateBackupRequest(null, "first"));
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var secondRes = await svc.CreateBackupAsync(new CreateBackupRequest(null, "second-concurrent"));
            Assert.True(secondRes.IsFailure);
            Assert.Equal("Backup.OperationInProgress", secondRes.Error!.Code);
            Assert.Equal(ErrorType.Conflict, secondRes.Error.Type);

            release.SetResult();
            var firstRes = await firstTask;
            Assert.True(firstRes.IsSuccess);
            Assert.Equal(BackupStatusContract.Success, firstRes.Value!.Status);

            var thirdRes = await svc.CreateBackupAsync(new CreateBackupRequest(null, "third-after-release"));
            Assert.True(thirdRes.IsSuccess);
            Assert.NotEqual(firstRes.Value.FileName, thirdRes.Value!.FileName);
        }
        finally
        {
            try { Directory.Delete(tempRoot, true); } catch { }
        }
    }

    [Fact]
    public async Task RestoreBackupAsync_AuditsFailure_SanitizesError_AndSurvivesAuditException()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"SalesSys_RestoreAudit_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        var bakPath = Path.Combine(tempRoot, "fake.bak");
        await File.WriteAllTextAsync(bakPath, "fake-bak-data");
        try
        {
            var db = CreateFakeDb([new SystemSetting { BackupDirectoryPath = tempRoot }], []);
            var engine = new FakeBackupEngine(onRestore: _ =>
                throw new InvalidOperationException($"Sensitive internal failure at {bakPath}"));

            // Case A: Audit succeeds -> RestoreDatabaseFailed recorded and error sanitized
            var audit = new FakeAuditLogger();
            var svc = new DatabaseBackupService(db, engine, new FakeAdminUser(), audit, new FakeClock(), NullLogger<DatabaseBackupService>.Instance);

            var res = await svc.RestoreBackupAsync(new RestoreBackupRequest(bakPath, "RESTORE"));
            Assert.True(res.IsFailure);
            Assert.Equal("Backup.RestoreFailed", res.Error!.Code);
            Assert.DoesNotContain(bakPath, res.Error.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Sensitive internal failure", res.Error.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(audit.Actions, a => a == "RestoreDatabaseFailed");

            // Case B: Audit itself throws -> original RestoreFailed error is preserved
            var failingAudit = new FakeAuditLogger(throwOnLog: true);
            var svc2 = new DatabaseBackupService(db, engine, new FakeAdminUser(), failingAudit, new FakeClock(), NullLogger<DatabaseBackupService>.Instance);

            var res2 = await svc2.RestoreBackupAsync(new RestoreBackupRequest(bakPath, "RESTORE"));
            Assert.True(res2.IsFailure);
            Assert.Equal("Backup.RestoreFailed", res2.Error!.Code);
        }
        finally
        {
            try { Directory.Delete(tempRoot, true); } catch { }
        }
    }

    private sealed class FakeBackupEngine(
        Func<string, string, Task>? onBackup = null,
        Func<string, Task>? onRestore = null) : IDatabaseBackupExecutionEngine
    {
        public Task ExecuteBackupAsync(string targetFilePath, string backupName, CancellationToken cancellationToken = default) =>
            onBackup is null ? Task.CompletedTask : onBackup(targetFilePath, backupName);

        public Task ExecuteRestoreAsync(string sourceFilePath, CancellationToken cancellationToken = default) =>
            onRestore is null ? Task.CompletedTask : onRestore(sourceFilePath);
    }

    private sealed class FakeAuditLogger(bool throwOnLog = false) : IAuditLogger
    {
        public List<string> Actions { get; } = [];

        public Task LogAsync(string action, string entityName, string entityId, object? oldValues, object? newValues, CancellationToken cancellationToken = default)
        {
            if (throwOnLog) throw new InvalidOperationException("Audit store unavailable");
            Actions.Add(action);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeClock : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class FakeAdminUser : ICurrentUserService
    {
        public int? UserId => 1;
        public string? Username => "admin";
        public string? Role => "Admin";
        public bool IsAuthenticated => true;
        public bool IsAdmin => true;
        public string? CorrelationId => "test-corr-id";
        public bool CanAccessAllWarehouses => true;
        public IReadOnlyCollection<string> Permissions => [];
        public IReadOnlyCollection<int> AllowedWarehouseIds => [];
        public bool HasPermission(string permissionCode) => true;
        public bool CanAccessWarehouse(int warehouseId) => true;
    }

    private static IApplicationDbContext CreateFakeDb(List<SystemSetting> settings, List<DatabaseBackupRecord> records)
    {
        var proxy = DispatchProxy.Create<IApplicationDbContext, FakeDbContextProxy>();
        var fake = (FakeDbContextProxy)(object)proxy;
        fake.Settings = new FakeAsyncDbSet<SystemSetting>(settings);
        fake.Records = new FakeAsyncDbSet<DatabaseBackupRecord>(records);
        return proxy;
    }

    private class FakeDbContextProxy : DispatchProxy
    {
        public FakeAsyncDbSet<SystemSetting> Settings { get; set; } = null!;
        public FakeAsyncDbSet<DatabaseBackupRecord> Records { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            "get_SystemSettings" => Settings,
            "get_DatabaseBackupRecords" => Records,
            "SaveChangesAsync" => Task.FromResult(1),
            _ => throw new NotSupportedException($"Unexpected IApplicationDbContext member: {targetMethod?.Name}")
        };
    }

    private sealed class FakeAsyncDbSet<T>(List<T> data) : DbSet<T>, IQueryable<T>, IAsyncEnumerable<T> where T : class
    {
        private readonly IQueryable<T> _queryable = data.AsQueryable();

        public override Microsoft.EntityFrameworkCore.Metadata.IEntityType EntityType => throw new NotSupportedException();
        public override Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<T> Add(T entity)
        {
            data.Add(entity);
            return null!;
        }

        public Type ElementType => _queryable.ElementType;
        public Expression Expression => _queryable.Expression;
        public IQueryProvider Provider => new FakeAsyncQueryProvider<T>(_queryable.Provider);
        public IEnumerator<T> GetEnumerator() => data.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => data.GetEnumerator();
        public override IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default) => new FakeAsyncEnumerator<T>(data.GetEnumerator());
    }

    private sealed class FakeAsyncQueryProvider<TEntity>(IQueryProvider inner) : IAsyncQueryProvider
    {
        public IQueryable CreateQuery(Expression expression) => inner.CreateQuery(expression);
        public IQueryable<TElement> CreateQuery<TElement>(Expression expression) => inner.CreateQuery<TElement>(expression);
        public object? Execute(Expression expression) => inner.Execute(expression);
        public TResult Execute<TResult>(Expression expression) => inner.Execute<TResult>(expression);
        public TResult ExecuteAsync<TResult>(Expression expression, CancellationToken cancellationToken = default)
        {
            var resultType = typeof(TResult).GetGenericArguments()[0];
            var execMethod = typeof(IQueryProvider).GetMethods()
                .First(m => m.Name == nameof(IQueryProvider.Execute) && m.IsGenericMethod)
                .MakeGenericMethod(resultType);
            var value = execMethod.Invoke(inner, [expression]);
            return (TResult)typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(resultType).Invoke(null, [value])!;
        }
    }

    private sealed class FakeAsyncEnumerator<T>(IEnumerator<T> inner) : IAsyncEnumerator<T>
    {
        public T Current => inner.Current;
        public ValueTask DisposeAsync() { inner.Dispose(); return ValueTask.CompletedTask; }
        public ValueTask<bool> MoveNextAsync() => ValueTask.FromResult(inner.MoveNext());
    }
}

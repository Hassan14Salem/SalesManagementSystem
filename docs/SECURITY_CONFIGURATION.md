# Security Configuration Setup (JWT Signing Key)

`SalesSystem.Api` does not ship a default or placeholder `Jwt:SigningKey` in `appsettings.json`. The API validates `Jwt:SigningKey` on startup and refuses to start if the key is missing, shorter than 32 characters/UTF-8 bytes, matches a placeholder pattern, or has insufficient entropy.

## Local Development (`ASPNETCORE_ENVIRONMENT=Development`)

Configure `Jwt:SigningKey` in .NET User Secrets (stored outside the repository):

```powershell
# Generate a 48-byte cryptographically random Base64 key and store in User Secrets
$bytes = New-Object byte[] 48
[System.Security.Cryptography.RandomNumberGenerator]::Fill($bytes)
$key = [Convert]::ToBase64String($bytes)

dotnet user-secrets set "Jwt:SigningKey" $key --project src\SalesSystem.Api\SalesSystem.Api.csproj
```

Never commit `Jwt:SigningKey` values to `appsettings.json` or `appsettings.Development.json`.

## Production / Staging / Release Execution

Supply `Jwt:SigningKey` via an approved secret provider or environment variable before starting `SalesSystem.Api`:

- **Windows (PowerShell):**
  ```powershell
  $env:Jwt__SigningKey = "<48-byte-base64-secret>"
  ```
- **Linux / Container:**
  ```bash
  export Jwt__SigningKey="<48-byte-base64-secret>"
  ```

Keep `Jwt:Issuer`, `Jwt:Audience`, and `Jwt:AccessTokenMinutes` in `appsettings.json` (or override per environment as needed).

## AllowedHosts (`SEC-01`)

`src/SalesSystem.Api/appsettings.json` currently keeps `AllowedHosts: "*"` so local development is unaffected. Before exposing the API in production, override `AllowedHosts` with the exact approved hostname(s):

```powershell
$env:AllowedHosts = "api.example.com"
```

*(Do not leave `*` in production.)*

## Database Backup & Restore Deployment Prerequisites & Known Limitations

### 1. Approved Backup Root & OS ACLs (`BACKUP-PATH-01`)
- Configure `SystemSettings.BackupDirectoryPath` to a dedicated local disk directory (UNC paths, device paths, `..` traversal, non-`.bak` extensions, and reparse points/symlinks are rejected).
- Grant **only** the API service identity and the SQL Server service identity minimum required ACL permissions on the backup root (and disallow non-admin write/replace on parent directories). Do **not** grant broad `Everyone` or `Users` write permissions.
- **Known TOCTOU limitation:** Application-side path and reparse-point checks execute before SQL Server independently opens the `.bak` file. Strict OS ACLs preventing unauthorized modification of the backup root and its parent directories are required to mitigate TOCTOU risks.

### 2. Concurrency Scope (`BACKUP-OPS-01`)
- `DatabaseBackupService` uses an in-process `SemaphoreSlim(1, 1)` guard to reject concurrent backup/restore operations with HTTP `409 Conflict` (`Backup.OperationInProgress`).
- **Single-instance restriction:** This lock protects a **single API process only**. Running multiple API instances against the same database requires adding a cross-process/distributed lock (e.g., SQL Server `sp_getapplock`).

### 3. Restore Failure Recovery Limitations (`BACKUP-OPS-01`)
- `DatabaseBackupExecutionEngine.ExecuteRestoreAsync` wraps `SET SINGLE_USER WITH ROLLBACK IMMEDIATE`, `RESTORE DATABASE ... WITH REPLACE`, and `SET MULTI_USER` inside a SQL Server `TRY...CATCH` block that restores `MULTI_USER` on catchable T-SQL errors and rethrows the original error via `;THROW;`.
- **Unrecoverable automatically:** If the TCP connection drops, the API process terminates, the 300-second command timeout fires mid-restore, or a severe media error leaves the database in `RESTORING` state, `BEGIN CATCH` may not run (or `SET MULTI_USER` may itself fail). Manual DBA intervention is required in those cases:
  ```sql
  ALTER DATABASE [<DatabaseName>] SET MULTI_USER;
  ```

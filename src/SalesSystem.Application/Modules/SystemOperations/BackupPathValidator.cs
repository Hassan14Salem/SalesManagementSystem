using SalesSystem.Application.Common;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Application.Modules.SystemOperations;

/// <summary>
/// Validates backup directories and restore file paths against an approved backup root,
/// rejecting traversal, UNC paths, control/null characters, invalid extensions, and reparse points.
/// </summary>
public static class BackupPathValidator
{
    public const string RequiredExtension = ".bak";

    public static Result<string> ValidateAndResolveRoot(string? configuredRoot, string fallbackRoot)
    {
        var candidate = !string.IsNullOrWhiteSpace(configuredRoot)
            ? configuredRoot.Trim()
            : fallbackRoot;

        if (ContainsInvalidControlChars(candidate) || IsUncOrDevicePath(candidate))
        {
            return Result<string>.Failure(
                "Backup.InvalidRoot",
                "Configured backup root path is invalid.",
                ErrorType.Validation);
        }

        string fullRoot;
        try
        {
            fullRoot = Path.GetFullPath(candidate).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return Result<string>.Failure(
                "Backup.InvalidRoot",
                "Configured backup root path is invalid.",
                ErrorType.Validation);
        }

        if (HasReparsePointInExistingHierarchy(fullRoot, stopAtRoot: null))
        {
            return Result<string>.Failure(
                "Backup.InvalidRoot",
                "Configured backup root cannot contain symbolic links or reparse points.",
                ErrorType.Validation);
        }

        return Result<string>.Success(fullRoot);
    }

    public static Result<string> ValidateDestinationDirectory(string approvedRoot, string? requestedDirectory)
    {
        if (string.IsNullOrWhiteSpace(requestedDirectory))
            return Result<string>.Success(approvedRoot);

        var trimmed = requestedDirectory.Trim();
        if (ContainsInvalidControlChars(trimmed) || IsUncOrDevicePath(trimmed) || ContainsTraversalSegment(trimmed))
        {
            return Result<string>.Failure(
                "Backup.InvalidPath",
                "Destination path is not allowed.",
                ErrorType.Validation);
        }

        string fullPath;
        try
        {
            fullPath = Path.IsPathRooted(trimmed)
                ? Path.GetFullPath(trimmed)
                : Path.GetFullPath(Path.Combine(approvedRoot, trimmed));
            fullPath = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return Result<string>.Failure(
                "Backup.InvalidPath",
                "Destination path is invalid.",
                ErrorType.Validation);
        }

        if (!IsWithinRoot(approvedRoot, fullPath, allowEqual: true))
        {
            return Result<string>.Failure(
                "Backup.PathOutsideRoot",
                "Destination path must reside inside the approved backup directory.",
                ErrorType.Validation);
        }

        if (HasReparsePointInExistingHierarchy(fullPath, stopAtRoot: approvedRoot))
        {
            return Result<string>.Failure(
                "Backup.SymlinkNotAllowed",
                "Destination path cannot contain symbolic links or reparse points.",
                ErrorType.Validation);
        }

        return Result<string>.Success(fullPath);
    }

    public static Result<string> ValidateRestoreFilePath(string approvedRoot, string? requestedFilePath)
    {
        if (string.IsNullOrWhiteSpace(requestedFilePath))
        {
            return Result<string>.Failure(
                "Backup.InvalidPath",
                "Backup file path is required.",
                ErrorType.Validation);
        }

        var trimmed = requestedFilePath.Trim();
        if (ContainsInvalidControlChars(trimmed) || IsUncOrDevicePath(trimmed) || ContainsTraversalSegment(trimmed))
        {
            return Result<string>.Failure(
                "Backup.InvalidPath",
                "Backup file path is not allowed.",
                ErrorType.Validation);
        }

        if (!string.Equals(Path.GetExtension(trimmed), RequiredExtension, StringComparison.OrdinalIgnoreCase))
        {
            return Result<string>.Failure(
                "Backup.InvalidExtension",
                $"Backup file must have the '{RequiredExtension}' extension.",
                ErrorType.Validation);
        }

        string fullPath;
        try
        {
            fullPath = Path.IsPathRooted(trimmed)
                ? Path.GetFullPath(trimmed)
                : Path.GetFullPath(Path.Combine(approvedRoot, trimmed));
        }
        catch
        {
            return Result<string>.Failure(
                "Backup.InvalidPath",
                "Backup file path is invalid.",
                ErrorType.Validation);
        }

        if (!IsWithinRoot(approvedRoot, fullPath, allowEqual: false))
        {
            return Result<string>.Failure(
                "Backup.PathOutsideRoot",
                "Backup file path must reside inside the approved backup directory.",
                ErrorType.Validation);
        }

        if (HasReparsePointInExistingHierarchy(fullPath, stopAtRoot: approvedRoot))
        {
            return Result<string>.Failure(
                "Backup.SymlinkNotAllowed",
                "Backup file path cannot contain symbolic links or reparse points.",
                ErrorType.Validation);
        }

        return Result<string>.Success(fullPath);
    }

    public static bool ContainsInvalidControlChars(string value)
    {
        foreach (var ch in value)
        {
            if (ch == '\0' || char.IsControl(ch))
                return true;
        }
        return false;
    }

    public static string EscapeSqlIdentifier(string identifier) =>
        identifier.Replace("]", "]]", StringComparison.Ordinal);

    public static string EscapeSqlStringLiteral(string value) =>
        value.Replace("'", "''", StringComparison.Ordinal);

    private static bool IsUncOrDevicePath(string path) =>
        path.StartsWith(@"\\", StringComparison.Ordinal) ||
        path.StartsWith("//", StringComparison.Ordinal) ||
        path.StartsWith(@"\??\", StringComparison.Ordinal);

    private static bool ContainsTraversalSegment(string path)
    {
        var segments = path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        return segments.Any(s => string.Equals(s, "..", StringComparison.Ordinal));
    }

    private static bool IsWithinRoot(string approvedRoot, string candidateFullPath, bool allowEqual)
    {
        var normalizedRoot = approvedRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var normalizedCandidate = candidateFullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        if (string.Equals(normalizedRoot, normalizedCandidate, StringComparison.OrdinalIgnoreCase))
            return allowEqual;

        var rootWithSeparator = normalizedRoot + Path.DirectorySeparatorChar;
        return normalizedCandidate.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasReparsePointInExistingHierarchy(string fullPath, string? stopAtRoot)
    {
        string? current = fullPath;
        var normalizedStop = stopAtRoot?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        while (!string.IsNullOrEmpty(current))
        {
            try
            {
                if (File.Exists(current) || Directory.Exists(current))
                {
                    var attrs = File.GetAttributes(current);
                    if ((attrs & FileAttributes.ReparsePoint) != 0)
                        return true;
                }
            }
            catch
            {
                return true;
            }

            if (normalizedStop is not null &&
                string.Equals(current.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), normalizedStop, StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            var parent = Path.GetDirectoryName(current);
            if (string.Equals(parent, current, StringComparison.OrdinalIgnoreCase))
                break;
            current = parent;
        }

        return false;
    }
}

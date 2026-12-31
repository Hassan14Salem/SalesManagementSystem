using SalesSystem.Contracts.Enums;

namespace SalesSystem.Contracts.Common;

public sealed record ApiError(
    string Code,
    string Message,
    ErrorType Type,
    string? CorrelationId = null,
    IReadOnlyDictionary<string, string[]>? ValidationErrors = null);

public sealed record ExportFileResponse(
    string FileName,
    string ContentType,
    byte[] Content);

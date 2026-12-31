using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.SystemOperations;
using SalesSystem.Domain.Entities.SystemOperations;

namespace SalesSystem.Application.Modules.SystemOperations;

public interface IDocumentNumberingService
{
    Task<Result<string>> GenerateNextNumberAsync(
        SystemDocumentType documentType,
        int year,
        CancellationToken ct = default);

    Task<Result<string>> ValidateManualOrGenerateAsync(
        SystemDocumentType documentType,
        string? manualNumber,
        int year,
        CancellationToken ct = default);

    Task<IReadOnlyList<DocumentSequenceDto>> GetAllSequencesAsync(
        int? year = null,
        CancellationToken ct = default);

    Task<Result<DocumentSequenceDto>> UpdateSequenceAsync(
        SystemDocumentType documentType,
        int year,
        UpdateDocumentSequenceRequest request,
        CancellationToken ct = default);
}

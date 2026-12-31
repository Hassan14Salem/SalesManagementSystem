using SalesSystem.Contracts.Enums;
using SalesSystem.Domain.Common;

namespace SalesSystem.Domain.Entities.Import;

public sealed class DataImportJob : AuditableEntity
{
    public ImportType ImportType { get; set; }
    public string FileName { get; set; } = string.Empty;
    public int TotalRows { get; set; }
    public int ValidRows { get; set; }
    public int ErrorRows { get; set; }
    public ImportJobStatus Status { get; set; } = ImportJobStatus.Pending;
    public string? ErrorSummary { get; set; }
    public string? DetailsJson { get; set; }

    public void MarkCompleted(int total, int valid, int error, string? summary = null)
    {
        TotalRows = total;
        ValidRows = valid;
        ErrorRows = error;
        Status = error > 0 ? (valid > 0 ? ImportJobStatus.Completed : ImportJobStatus.Failed) : ImportJobStatus.Completed;
        ErrorSummary = summary;
    }

    public void MarkFailed(string summary)
    {
        Status = ImportJobStatus.Failed;
        ErrorSummary = summary;
    }
}

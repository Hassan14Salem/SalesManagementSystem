using SalesSystem.Domain.Common;

namespace SalesSystem.Domain.Entities.SystemOperations;

public class DocumentSequence : BaseEntity
{
    public SystemDocumentType DocumentType { get; set; }
    public int Year { get; set; }
    public long LastSequence { get; set; }
    public string Prefix { get; set; } = string.Empty;
    public int Digits { get; set; } = 6;
    public bool IncludeYear { get; set; } = true;
    public DateTimeOffset LastAssignedAtUtc { get; set; }

    public static DocumentSequence Create(SystemDocumentType documentType, int year, string prefix, int digits = 6, bool includeYear = true) =>
        new()
        {
            DocumentType = documentType,
            Year = year,
            LastSequence = 0,
            Prefix = prefix,
            Digits = digits,
            IncludeYear = includeYear,
            LastAssignedAtUtc = DateTimeOffset.UtcNow
        };
}

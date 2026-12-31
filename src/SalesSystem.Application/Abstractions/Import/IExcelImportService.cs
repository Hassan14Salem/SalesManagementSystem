using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Application.Abstractions.Import;

public sealed record RawExcelRow(
    int RowNumber,
    IReadOnlyDictionary<string, string> Cells);

public sealed record RawExcelData(
    IReadOnlyList<string> Headers,
    IReadOnlyList<RawExcelRow> Rows);

public interface IExcelImportService
{
    ExportFileResponse GenerateTemplate(ImportType importType);
    Result<RawExcelData> ParseSheet(Stream excelStream);
}

using FluentValidation;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Import;

namespace SalesSystem.Application.Modules.Import;

public sealed class DataImportJobFilterValidator : PagedRequestValidator<DataImportJobFilterRequest>
{
    public DataImportJobFilterValidator()
    {
        When(x => x.ImportType.HasValue, () => RuleFor(x => x.ImportType!.Value).IsInEnum());
        When(x => x.Status.HasValue, () => RuleFor(x => x.Status!.Value).IsInEnum());
    }
}

public sealed class CommitImportValidator : AbstractValidator<CommitImportRequest>
{
    public CommitImportValidator()
    {
        RuleFor(x => x.ImportType).IsInEnum();
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.RowsJson).NotEmpty();
    }
}

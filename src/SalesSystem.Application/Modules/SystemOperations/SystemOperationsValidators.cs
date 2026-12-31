using FluentValidation;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.SystemOperations;

namespace SalesSystem.Application.Modules.SystemOperations;

public sealed class AuditLogFilterValidator : AbstractValidator<AuditLogFilterRequest>
{
    public AuditLogFilterValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, PaginationDefaults.MaxPageSize);
    }
}

public sealed class UpdateDocumentSequenceValidator : AbstractValidator<UpdateDocumentSequenceRequest>
{
    public UpdateDocumentSequenceValidator()
    {
        RuleFor(x => x.Prefix)
            .NotEmpty()
            .MaximumLength(20);

        RuleFor(x => x.Digits)
            .InclusiveBetween(4, 10);

        RuleFor(x => x.NextSequence)
            .GreaterThanOrEqualTo(0)
            .When(x => x.NextSequence.HasValue);
    }
}

public sealed class CreateBackupValidator : AbstractValidator<CreateBackupRequest>
{
    public CreateBackupValidator()
    {
        RuleFor(x => x.CustomDestinationPath)
            .MaximumLength(500)
            .When(x => !string.IsNullOrWhiteSpace(x.CustomDestinationPath));

        RuleFor(x => x.Notes)
            .MaximumLength(500)
            .When(x => !string.IsNullOrWhiteSpace(x.Notes));
    }
}

public sealed class RestoreBackupValidator : AbstractValidator<RestoreBackupRequest>
{
    public RestoreBackupValidator()
    {
        RuleFor(x => x.BackupFilePath)
            .NotEmpty()
            .MaximumLength(500);

        RuleFor(x => x.ConfirmationText)
            .Equal("RESTORE")
            .WithMessage("Restore confirmation text must be exactly 'RESTORE'.");
    }
}

public sealed class CloseFinancialPeriodValidator : AbstractValidator<CloseFinancialPeriodRequest>
{
    public CloseFinancialPeriodValidator()
    {
        RuleFor(x => x.PeriodId)
            .GreaterThan(0);

        RuleFor(x => x.ConfirmationText)
            .Equal("CLOSE")
            .WithMessage("Closing confirmation text must be exactly 'CLOSE'.");

        RuleFor(x => x.ClosingNotes)
            .MaximumLength(500)
            .When(x => !string.IsNullOrWhiteSpace(x.ClosingNotes));
    }
}

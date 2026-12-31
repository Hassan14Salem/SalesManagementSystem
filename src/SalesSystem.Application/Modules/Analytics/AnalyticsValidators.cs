using FluentValidation;
using SalesSystem.Contracts.Analytics;

namespace SalesSystem.Application.Modules.Analytics;

public sealed class AnalyticsFilterValidator : AbstractValidator<AnalyticsFilterRequest>
{
    public AnalyticsFilterValidator()
    {
        RuleFor(x => x.FromDate)
            .LessThanOrEqualTo(x => x.ToDate!.Value)
            .When(x => x.FromDate.HasValue && x.ToDate.HasValue)
            .WithMessage("From date cannot be after to date.");

        RuleFor(x => x.FinancialYear)
            .InclusiveBetween(2000, 2100)
            .When(x => x.FinancialYear.HasValue)
            .WithMessage("Financial year must be between 2000 and 2100.");
    }
}

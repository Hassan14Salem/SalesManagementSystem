using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.SystemOperations;

namespace SalesSystem.Application.Modules.SystemOperations;

public interface IFinancialClosingService
{
    Task<Result<PreCloseValidationResultDto>> PreCloseValidateAsync(
        int periodYear,
        CancellationToken ct = default);

    Task<Result<FinancialPeriodDto>> ClosePeriodAsync(
        CloseFinancialPeriodRequest request,
        CancellationToken ct = default);

    Task<IReadOnlyList<FinancialPeriodDto>> GetAllPeriodsAsync(
        CancellationToken ct = default);

    Task<Result<FinancialPeriodDto>> GetActivePeriodAsync(
        CancellationToken ct = default);

    Task<bool> IsDateInClosedPeriodAsync(
        DateOnly date,
        CancellationToken ct = default);
}

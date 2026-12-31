using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Sales;

namespace SalesSystem.Application.Modules.Sales;

public interface ISalesTargetService
{
    Task<Result<IReadOnlyList<SalesRepresentativeTargetDto>>> GetTargetsAsync(SalesTargetFilterRequest request, CancellationToken ct = default);
    Task<Result<SalesRepresentativeTargetDto>> GetTargetByRepAndYearAsync(int representativeId, int financialYear, CancellationToken ct = default);
    Task<Result<IReadOnlyList<SalesRepresentativeTargetDto>>> GetTargetHistoryAsync(int representativeId, int financialYear, CancellationToken ct = default);
    Task<Result<SalesRepresentativeTargetDto>> SetTargetAsync(SetSalesRepresentativeTargetRequest request, CancellationToken ct = default);
}

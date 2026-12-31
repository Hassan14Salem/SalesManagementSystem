using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Financial;

namespace SalesSystem.Application.Modules.Financial;

public interface ICompensationReadService
{
    Task<Result<IReadOnlyList<SalesRepresentativeSalaryDto>>> GetRepresentativeSalariesAsync(RepresentativeCompensationFilterRequest request, CancellationToken ct = default);
    Task<Result<IReadOnlyList<EmployeeSalaryDto>>> GetEmployeeSalariesAsync(EmployeeCompensationFilterRequest request, CancellationToken ct = default);
    Task<Result<IReadOnlyList<SalesRepresentativeIncentiveDto>>> GetRepresentativeIncentivesAsync(RepresentativeCompensationFilterRequest request, CancellationToken ct = default);
    Task<Result<IReadOnlyList<EmployeeIncentiveDto>>> GetEmployeeIncentivesAsync(EmployeeCompensationFilterRequest request, CancellationToken ct = default);
}

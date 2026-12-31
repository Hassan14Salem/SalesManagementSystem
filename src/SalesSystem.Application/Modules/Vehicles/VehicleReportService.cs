using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Vehicles;

namespace SalesSystem.Application.Modules.Vehicles;

public interface IVehicleReportService
{
    Task<Result<IReadOnlyList<VehicleExpenseReportRowDto>>> GetExpenseReportAsync(VehicleReportFilterRequest request, CancellationToken ct = default);
    Task<Result<VehicleSummaryKpiDto>> GetSummaryKpisAsync(CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportReportExcelAsync(VehicleReportFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportReportPdfAsync(VehicleReportFilterRequest request, bool isArabic, CancellationToken ct = default);
}

public sealed class VehicleReportService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    ISystemSettingsAccessor settingsAccessor,
    IExcelExportService excelExport,
    IPdfExportService pdfExport) : IVehicleReportService
{
    public async Task<Result<IReadOnlyList<VehicleExpenseReportRowDto>>> GetExpenseReportAsync(VehicleReportFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<IReadOnlyList<VehicleExpenseReportRowDto>>(Permissions.Vehicles.View) is not null &&
            currentUser.CheckPermission<IReadOnlyList<VehicleExpenseReportRowDto>>(Permissions.Reports.View) is not null)
        {
            return Result<IReadOnlyList<VehicleExpenseReportRowDto>>.Failure("Auth.Forbidden", "Permission 'Vehicles.View' or 'Reports.View' is required.", ErrorType.Forbidden);
        }

        var vehQuery = db.Vehicles.AsNoTracking().AsQueryable();
        if (request.VehicleId.HasValue)
            vehQuery = vehQuery.Where(v => v.Id == request.VehicleId.Value);

        var vehicles = await vehQuery.OrderBy(v => v.PlateNumber).ToListAsync(ct);

        var expQuery = db.VehicleExpenses
            .AsNoTracking()
            .Where(e => e.Status == DocumentStatus.Approved);

        if (request.VehicleId.HasValue)
            expQuery = expQuery.Where(e => e.VehicleId == request.VehicleId.Value);
        if (request.FromDate.HasValue)
            expQuery = expQuery.Where(e => e.ExpenseDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            expQuery = expQuery.Where(e => e.ExpenseDate <= request.ToDate.Value);

        var expenses = await expQuery.ToListAsync(ct);
        var expGroup = expenses.GroupBy(e => e.VehicleId).ToDictionary(g => g.Key, g => g.ToList());

        var odoQuery = db.VehicleOdometerLogs.AsNoTracking().AsQueryable();
        if (request.VehicleId.HasValue)
            odoQuery = odoQuery.Where(o => o.VehicleId == request.VehicleId.Value);
        if (request.FromDate.HasValue)
            odoQuery = odoQuery.Where(o => o.ReadingDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            odoQuery = odoQuery.Where(o => o.ReadingDate <= request.ToDate.Value);

        var odoLogs = await odoQuery.ToListAsync(ct);
        var odoGroup = odoLogs.GroupBy(o => o.VehicleId).ToDictionary(g => g.Key, g => g.ToList());

        var result = new List<VehicleExpenseReportRowDto>();

        foreach (var v in vehicles)
        {
            expGroup.TryGetValue(v.Id, out var vExpenses);
            vExpenses ??= [];

            odoGroup.TryGetValue(v.Id, out var vOdos);
            vOdos ??= [];

            var fuelTotal = vExpenses.Where(e => e.CategoryType == VehicleExpenseCategoryType.Fuel).Sum(e => e.Amount);
            var maintTotal = vExpenses.Where(e => e.CategoryType == VehicleExpenseCategoryType.MaintenanceAndRepairs).Sum(e => e.Amount);
            var oilsTotal = vExpenses.Where(e => e.CategoryType == VehicleExpenseCategoryType.OilsAndFilters).Sum(e => e.Amount);
            var tiresTotal = vExpenses.Where(e => e.CategoryType == VehicleExpenseCategoryType.Tires).Sum(e => e.Amount);
            var otherTotal = vExpenses.Where(e => e.CategoryType != VehicleExpenseCategoryType.Fuel &&
                                                   e.CategoryType != VehicleExpenseCategoryType.MaintenanceAndRepairs &&
                                                   e.CategoryType != VehicleExpenseCategoryType.OilsAndFilters &&
                                                   e.CategoryType != VehicleExpenseCategoryType.Tires).Sum(e => e.Amount);
            var grandTotal = vExpenses.Sum(e => e.Amount);

            var fuelLiters = vExpenses.Where(e => e.CategoryType == VehicleExpenseCategoryType.Fuel && e.FuelLiters.HasValue).Sum(e => e.FuelLiters!.Value);

            decimal distance = 0m;
            if (vOdos.Count >= 2)
            {
                var min = vOdos.Min(o => o.Reading);
                var max = vOdos.Max(o => o.Reading);
                distance = Math.Max(0m, max - min);
            }
            else if (vExpenses.Any(e => e.OdometerReading > 0))
            {
                var readings = vExpenses.Where(e => e.OdometerReading > 0).Select(e => e.OdometerReading).ToList();
                if (readings.Count >= 2)
                    distance = Math.Max(0m, readings.Max() - readings.Min());
            }

            var costPerKm = distance > 0 ? decimal.Round(grandTotal / distance, 2, MidpointRounding.AwayFromZero) : 0m;
            var kmPerLiter = fuelLiters > 0 && distance > 0 ? decimal.Round(distance / fuelLiters, 2, MidpointRounding.AwayFromZero) : 0m;

            result.Add(new VehicleExpenseReportRowDto(
                v.Id,
                v.PlateNumber,
                $"{v.Make} {v.Model}",
                fuelTotal,
                maintTotal,
                oilsTotal,
                tiresTotal,
                otherTotal,
                grandTotal,
                distance,
                costPerKm,
                fuelLiters,
                kmPerLiter));
        }

        return Result<IReadOnlyList<VehicleExpenseReportRowDto>>.Success(result);
    }

    public async Task<Result<VehicleSummaryKpiDto>> GetSummaryKpisAsync(CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleSummaryKpiDto>(Permissions.Vehicles.View) is { } authError)
            return authError;

        var totalVehicles = await db.Vehicles.CountAsync(ct);
        var activeVehicles = await db.Vehicles.CountAsync(v => v.Status == VehicleStatus.Active, ct);

        var activeCustodies = await db.VehicleWeeklyCustodies
            .AsNoTracking()
            .Where(c => c.Status == WeeklyCustodyStatus.Active)
            .ToListAsync(ct);

        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        decimal activeCustodiesRemainingBalance = 0m;
        if (activeCustodies.Count > 0)
        {
            var stats = await VehicleCustodyEligibility.ComputeActiveStatsLookupAsync(db, activeCustodies, runtime.BusinessTimeZoneId, ct);
            activeCustodiesRemainingBalance = activeCustodies.Sum(c =>
                stats.TryGetValue(c.Id, out var s) ? s.RemainingBalance : c.TotalAvailableFunds);
        }

        var startOfMonth = dateTime.ToBusinessDate(dateTime.UtcNow, runtime.BusinessTimeZoneId);
        startOfMonth = new DateOnly(startOfMonth.Year, startOfMonth.Month, 1);

        var monthlyExpenses = await db.VehicleExpenses
            .Where(e => e.Status == DocumentStatus.Approved && e.ExpenseDate >= startOfMonth)
            .SumAsync(e => (decimal?)e.Amount, ct) ?? 0m;

        return Result<VehicleSummaryKpiDto>.Success(new VehicleSummaryKpiDto(
            totalVehicles,
            activeVehicles,
            decimal.Round(activeCustodiesRemainingBalance, 4, MidpointRounding.AwayFromZero),
            monthlyExpenses));
    }

    public async Task<Result<ExportFileResponse>> ExportReportExcelAsync(VehicleReportFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        var reportRes = await GetExpenseReportAsync(request, ct);
        if (reportRes.IsFailure)
            return Result<ExportFileResponse>.Failure(reportRes.Error!);

        var rows = reportRes.Value!;
        var sheetName = isArabic ? "تقرير مصروفات السيارات" : "Vehicle Expenses";
        var columns = BuildExportColumns(isArabic);

        return Result<ExportFileResponse>.Success(excelExport.Export(sheetName, "VehicleExpensesReport", rows, columns));
    }

    public async Task<Result<ExportFileResponse>> ExportReportPdfAsync(VehicleReportFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        var reportRes = await GetExpenseReportAsync(request, ct);
        if (reportRes.IsFailure)
            return Result<ExportFileResponse>.Failure(reportRes.Error!);

        var rows = reportRes.Value!;
        var title = isArabic ? "تقرير مصروفات وأداء أسطول السيارات" : "Vehicle Fleet Expenses & Performance";
        var columns = BuildExportColumns(isArabic);

        return Result<ExportFileResponse>.Success(pdfExport.ExportTable(title, "VehicleExpensesReport", isArabic, rows, columns));
    }

    private static IReadOnlyList<ExportColumn<VehicleExpenseReportRowDto>> BuildExportColumns(bool isArabic)
    {
        return isArabic
            ?
            [
                new("رقم اللوحة", x => x.PlateNumber),
                new("الماركة والنوع", x => x.MakeModel),
                new("الوقود", x => x.FuelTotal.ToString("N2")),
                new("الصيانة والإصلاح", x => x.MaintenanceTotal.ToString("N2")),
                new("الزيوت", x => x.OilsTotal.ToString("N2")),
                new("الإطارات", x => x.TiresTotal.ToString("N2")),
                new("أخرى", x => x.OtherTotal.ToString("N2")),
                new("إجمالي المصروفات", x => x.GrandTotalExpenses.ToString("N2")),
                new("المسافة (كم)", x => x.DistanceTraveledKm.ToString("N0")),
                new("تكلفة الكيلومتر", x => x.CostPerKm.ToString("N2")),
                new("لترات الوقود", x => x.TotalFuelLiters.ToString("N1")),
                new("كم / لتر", x => x.AverageKmPerLiter.ToString("N1"))
            ]
            :
            [
                new("Plate Number", x => x.PlateNumber),
                new("Make & Model", x => x.MakeModel),
                new("Fuel", x => x.FuelTotal.ToString("N2")),
                new("Maintenance", x => x.MaintenanceTotal.ToString("N2")),
                new("Oils", x => x.OilsTotal.ToString("N2")),
                new("Tires", x => x.TiresTotal.ToString("N2")),
                new("Other", x => x.OtherTotal.ToString("N2")),
                new("Total Expenses", x => x.GrandTotalExpenses.ToString("N2")),
                new("Distance (km)", x => x.DistanceTraveledKm.ToString("N0")),
                new("Cost/km", x => x.CostPerKm.ToString("N2")),
                new("Fuel (Liters)", x => x.TotalFuelLiters.ToString("N1")),
                new("km/L", x => x.AverageKmPerLiter.ToString("N1"))
            ];
    }
}

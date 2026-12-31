using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Vehicles;
using SalesSystem.Domain.Entities.Vehicles;

namespace SalesSystem.Application.Modules.Vehicles;

public interface IVehicleService
{
    Task<Result<PagedResult<VehicleDto>>> GetPagedAsync(VehicleFilterRequest request, CancellationToken ct = default);
    Task<Result<VehicleDetailDto>> GetByIdAsync(int id, CancellationToken ct = default);
    Task<Result<VehicleDto>> CreateAsync(CreateVehicleRequest request, CancellationToken ct = default);
    Task<Result<VehicleDto>> UpdateAsync(int id, UpdateVehicleRequest request, CancellationToken ct = default);
    Task<Result> DeleteAsync(int id, CancellationToken ct = default);
    Task<Result<VehicleAssignmentDto>> AssignVehicleAsync(AssignVehicleRequest request, CancellationToken ct = default);
    Task<Result<VehicleAssignmentDto>> EndAssignmentAsync(EndVehicleAssignmentRequest request, CancellationToken ct = default);
    Task<Result<IReadOnlyList<VehicleAssignmentDto>>> GetAssignmentsAsync(int vehicleId, CancellationToken ct = default);
    Task<Result<VehicleOdometerLogDto>> RecordOdometerReadingAsync(RecordOdometerReadingRequest request, CancellationToken ct = default);
    Task<Result<VehicleOdometerLogDto>> CorrectOdometerReadingAsync(CorrectOdometerReadingRequest request, CancellationToken ct = default);
    Task<Result<IReadOnlyList<VehicleOdometerLogDto>>> GetOdometerLogsAsync(int vehicleId, CancellationToken ct = default);
}

public sealed class VehicleService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    IAuditLogger auditLogger,
    ISystemSettingsAccessor settingsAccessor,
    IValidator<VehicleFilterRequest> filterValidator,
    IValidator<CreateVehicleRequest> createValidator,
    IValidator<UpdateVehicleRequest> updateValidator,
    IValidator<AssignVehicleRequest> assignValidator,
    IValidator<EndVehicleAssignmentRequest> endAssignValidator,
    IValidator<RecordOdometerReadingRequest> odoValidator,
    IValidator<CorrectOdometerReadingRequest> correctOdoValidator) : IVehicleService
{
    public Task<Result<PagedResult<VehicleDto>>> GetPagedAsync(VehicleFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<VehicleDto>>(Permissions.Vehicles.View) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = db.Vehicles
                .AsNoTracking()
                .Include(v => v.CurrentAssignment!)
                    .ThenInclude(a => a.SalesRepresentative)
                .Include(v => v.CurrentAssignment!)
                    .ThenInclude(a => a.Employee)
                .AsQueryable();

            if (request.Status.HasValue)
                query = query.Where(v => v.Status == request.Status.Value);

            if (request.ResponsiblePersonType.HasValue)
                query = query.Where(v => v.CurrentAssignment != null && v.CurrentAssignment.ResponsiblePersonType == request.ResponsiblePersonType.Value);

            if (request.ResponsiblePersonId.HasValue)
            {
                var pid = request.ResponsiblePersonId.Value;
                query = query.Where(v => v.CurrentAssignment != null &&
                    ((v.CurrentAssignment.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative && v.CurrentAssignment.SalesRepresentativeId == pid) ||
                     (v.CurrentAssignment.ResponsiblePersonType == ResponsiblePersonType.Employee && v.CurrentAssignment.EmployeeId == pid)));
            }

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim();
                query = query.Where(v =>
                    v.PlateNumber.Contains(term) ||
                    v.Make.Contains(term) ||
                    v.Model.Contains(term) ||
                    (v.ChassisNumber != null && v.ChassisNumber.Contains(term)) ||
                    (v.EngineNumber != null && v.EngineNumber.Contains(term)));
            }

            query = (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
            {
                ("platenumber", false) => query.OrderBy(v => v.PlateNumber).ThenBy(v => v.Id),
                ("platenumber", true) => query.OrderByDescending(v => v.PlateNumber).ThenByDescending(v => v.Id),
                ("make", false) => query.OrderBy(v => v.Make).ThenBy(v => v.Id),
                ("make", true) => query.OrderByDescending(v => v.Make).ThenByDescending(v => v.Id),
                ("status", false) => query.OrderBy(v => v.Status).ThenBy(v => v.Id),
                ("status", true) => query.OrderByDescending(v => v.Status).ThenByDescending(v => v.Id),
                _ => request.SortDescending
                    ? query.OrderByDescending(v => v.Id)
                    : query.OrderBy(v => v.Id)
            };

            var totalCount = await query.CountAsync(ct);
            var items = await query
                .Skip((request.PageNumber - 1) * request.PageSize)
                .Take(request.PageSize)
                .Select(v => MapToDto(v))
                .ToListAsync(ct);

            return Result<PagedResult<VehicleDto>>.Success(new PagedResult<VehicleDto>(items, totalCount, request.PageNumber, request.PageSize));
        }, ct);
    }

    public async Task<Result<VehicleDetailDto>> GetByIdAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleDetailDto>(Permissions.Vehicles.View) is { } authError)
            return authError;

        var v = await db.Vehicles
            .AsNoTracking()
            .Include(x => x.CurrentAssignment!)
                .ThenInclude(a => a.SalesRepresentative)
            .Include(x => x.CurrentAssignment!)
                .ThenInclude(a => a.Employee)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (v is null)
            return Result<VehicleDetailDto>.Failure("Vehicle.NotFound", "Vehicle not found.", ErrorType.NotFound);

        // Calculate active custody balance (from current unsettled/active custody)
        var activeCustody = await db.VehicleWeeklyCustodies
            .AsNoTracking()
            .Where(c => c.VehicleId == id && c.Status == WeeklyCustodyStatus.Active)
            .OrderByDescending(c => c.DisbursedAtUtc)
            .ThenByDescending(c => c.Id)
            .FirstOrDefaultAsync(ct);

        decimal activeBalance = 0m;
        if (activeCustody != null)
        {
            var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
            var stats = await VehicleCustodyEligibility.ComputeActiveStatsLookupAsync(db, [activeCustody], runtime.BusinessTimeZoneId, ct);
            activeBalance = stats.TryGetValue(activeCustody.Id, out var s)
                ? s.RemainingBalance
                : activeCustody.TotalAvailableFunds;
        }

        var totalApproved = await db.VehicleExpenses
            .AsNoTracking()
            .Where(e => e.VehicleId == id && e.Status == DocumentStatus.Approved)
            .SumAsync(e => (decimal?)e.Amount, ct) ?? 0m;

        VehicleAssignmentDto? assignmentDto = v.CurrentAssignment is not null ? MapAssignmentToDto(v.CurrentAssignment) : null;

        var detail = new VehicleDetailDto(
            v.Id,
            v.PlateNumber,
            v.Make,
            v.Model,
            v.ManufacturingYear,
            v.PurchaseDate,
            v.PurchaseCost,
            v.ChassisNumber,
            v.EngineNumber,
            v.CurrentOdometerReading,
            v.Status,
            v.WeeklyCustodyTarget,
            v.CurrentAssignmentId,
            assignmentDto,
            v.Notes,
            activeBalance,
            totalApproved,
            v.CreatedAtUtc,
            v.RowVersion);

        return Result<VehicleDetailDto>.Success(detail);
    }

    public Task<Result<VehicleDto>> CreateAsync(CreateVehicleRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleDto>(Permissions.Vehicles.Create) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var plate = request.PlateNumber.Trim().ToUpperInvariant();
            if (await db.Vehicles.AnyAsync(v => v.PlateNumber == plate, ct))
                return Result<VehicleDto>.Failure("Vehicle.DuplicatePlate", $"Vehicle with plate number '{plate}' already exists.", ErrorType.Conflict);

            var entity = new Vehicle
            {
                PlateNumber = plate,
                Make = request.Make.Trim(),
                Model = request.Model.Trim(),
                ManufacturingYear = request.ManufacturingYear,
                PurchaseDate = request.PurchaseDate,
                PurchaseCost = decimal.Round(request.PurchaseCost, 4, MidpointRounding.AwayFromZero),
                ChassisNumber = string.IsNullOrWhiteSpace(request.ChassisNumber) ? null : request.ChassisNumber.Trim(),
                EngineNumber = string.IsNullOrWhiteSpace(request.EngineNumber) ? null : request.EngineNumber.Trim(),
                CurrentOdometerReading = decimal.Round(request.InitialOdometerReading, 2, MidpointRounding.AwayFromZero),
                Status = VehicleStatus.Active,
                WeeklyCustodyTarget = decimal.Round(request.WeeklyCustodyTarget, 4, MidpointRounding.AwayFromZero),
                Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim()
            };

            db.Vehicles.Add(entity);
            await db.SaveChangesAsync(ct);

            // Add initial odometer log
            var odoLog = new VehicleOdometerLog
            {
                VehicleId = entity.Id,
                ReadingDate = request.PurchaseDate ?? DateOnly.FromDateTime(dateTime.UtcNow.DateTime),
                Reading = entity.CurrentOdometerReading,
                ReadingSource = OdometerReadingSource.ManualReading,
                Notes = "Initial vehicle odometer on record creation"
            };
            db.VehicleOdometerLogs.Add(odoLog);
            await db.SaveChangesAsync(ct);

            await auditLogger.LogAsync("Create", nameof(Vehicle), entity.Id.ToString(), null,
                new { entity.PlateNumber, entity.Make, entity.Model, entity.WeeklyCustodyTarget }, ct);

            return await GetDtoByIdAsync(entity.Id, ct);
        }, ct);
    }

    public Task<Result<VehicleDto>> UpdateAsync(int id, UpdateVehicleRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleDto>(Permissions.Vehicles.Update) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.Vehicles.FirstOrDefaultAsync(v => v.Id == id, ct);
            if (entity is null)
                return Result<VehicleDto>.Failure("Vehicle.NotFound", "Vehicle not found.", ErrorType.NotFound);

            var plate = request.PlateNumber.Trim().ToUpperInvariant();
            if (await db.Vehicles.AnyAsync(v => v.Id != id && v.PlateNumber == plate, ct))
                return Result<VehicleDto>.Failure("Vehicle.DuplicatePlate", $"Another vehicle with plate number '{plate}' already exists.", ErrorType.Conflict);

            db.SetOriginalRowVersion(entity, request.RowVersion);
            var oldValues = new { entity.PlateNumber, entity.Make, entity.Model, entity.Status, entity.WeeklyCustodyTarget };

            entity.PlateNumber = plate;
            entity.Make = request.Make.Trim();
            entity.Model = request.Model.Trim();
            entity.ManufacturingYear = request.ManufacturingYear;
            entity.PurchaseDate = request.PurchaseDate;
            entity.PurchaseCost = decimal.Round(request.PurchaseCost, 4, MidpointRounding.AwayFromZero);
            entity.ChassisNumber = string.IsNullOrWhiteSpace(request.ChassisNumber) ? null : request.ChassisNumber.Trim();
            entity.EngineNumber = string.IsNullOrWhiteSpace(request.EngineNumber) ? null : request.EngineNumber.Trim();
            entity.Status = request.Status;
            entity.WeeklyCustodyTarget = decimal.Round(request.WeeklyCustodyTarget, 4, MidpointRounding.AwayFromZero);
            entity.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();

            await db.SaveChangesAsync(ct);

            await auditLogger.LogAsync("Update", nameof(Vehicle), entity.Id.ToString(), oldValues,
                new { entity.PlateNumber, entity.Make, entity.Model, entity.Status, entity.WeeklyCustodyTarget }, ct);

            return await GetDtoByIdAsync(entity.Id, ct);
        }, ct);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission(Permissions.Vehicles.Delete) is { } authError)
            return authError;

        var entity = await db.Vehicles.FirstOrDefaultAsync(v => v.Id == id, ct);
        if (entity is null)
            return Result.Failure("Vehicle.NotFound", "Vehicle not found.", ErrorType.NotFound);

        var hasExpenses = await db.VehicleExpenses.AnyAsync(e => e.VehicleId == id, ct);
        var hasCustodies = await db.VehicleWeeklyCustodies.AnyAsync(c => c.VehicleId == id, ct);

        if (hasExpenses || hasCustodies)
            return Result.Failure("Vehicle.HasTransactions", "Cannot delete a vehicle with expenses or custody cycles. Mark vehicle Inactive or Scrapped instead.", ErrorType.BusinessRule);

        db.Vehicles.Remove(entity);
        await db.SaveChangesAsync(ct);

        await auditLogger.LogAsync("Delete", nameof(Vehicle), id.ToString(), new { entity.PlateNumber }, null, ct);

        return Result.Success();
    }

    public Task<Result<VehicleAssignmentDto>> AssignVehicleAsync(AssignVehicleRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleAssignmentDto>(Permissions.Vehicles.Update) is { } authError)
            return Task.FromResult(authError);

        return assignValidator.ValidateAndExecuteAsync(request, async () =>
        {
            // Validate person existence beforehand (read-only)
            string personNameAr = string.Empty;
            string personNameEn = string.Empty;

            if (request.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative)
            {
                var rep = await db.SalesRepresentatives.AsNoTracking().FirstOrDefaultAsync(r => r.Id == request.ResponsiblePersonId, ct);
                if (rep is null)
                    return Result<VehicleAssignmentDto>.Failure("SalesRepresentative.NotFound", "Sales representative not found.", ErrorType.NotFound);
                if (!rep.IsActive)
                    return Result<VehicleAssignmentDto>.Failure("SalesRepresentative.Inactive", "Sales representative is inactive.", ErrorType.BusinessRule);
                personNameAr = rep.NameAr;
                personNameEn = rep.NameEn;
            }
            else
            {
                var emp = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == request.ResponsiblePersonId, ct);
                if (emp is null)
                    return Result<VehicleAssignmentDto>.Failure("Employee.NotFound", "Employee not found.", ErrorType.NotFound);
                if (!emp.IsActive)
                    return Result<VehicleAssignmentDto>.Failure("Employee.Inactive", "Employee is inactive.", ErrorType.BusinessRule);
                personNameAr = emp.NameAr;
                personNameEn = emp.NameEn;
            }

            VehicleAssignment? createdAssignment = null;
            string plateSnapshot = string.Empty;

            try
            {
                await db.ExecuteInTransactionAsync(async innerCt =>
                {
                    await db.AcquireVehicleLockAsync(request.VehicleId, innerCt);

                    var vehicle = await db.Vehicles
                        .Include(v => v.CurrentAssignment)
                        .FirstOrDefaultAsync(v => v.Id == request.VehicleId, innerCt);

                    if (vehicle is null)
                        throw new TransactionAbortException(new ApiError("Vehicle.NotFound", "Vehicle not found.", ErrorType.NotFound));

                    if (vehicle.Status != VehicleStatus.Active)
                        throw new TransactionAbortException(new ApiError("Vehicle.NotActive", $"Cannot assign inactive vehicle '{vehicle.PlateNumber}' (Status: {vehicle.Status}).", ErrorType.BusinessRule));

                    var hasActiveCustody = await db.VehicleWeeklyCustodies
                        .AnyAsync(c => c.VehicleId == vehicle.Id && c.Status == WeeklyCustodyStatus.Active, innerCt);

                    if (hasActiveCustody)
                        throw new TransactionAbortException(new ApiError(
                            "Vehicle.CustodyHandoverRequired",
                            $"Cannot reassign vehicle '{vehicle.PlateNumber}' through a direct assignment while an active custody is open. Please use explicit Open Custody Handover to transfer responsibility.",
                            ErrorType.Conflict));

                    plateSnapshot = vehicle.PlateNumber;

                    var activeAssignments = await db.VehicleAssignments
                        .Where(a => a.VehicleId == vehicle.Id && a.IsActive)
                        .ToListAsync(innerCt);

                    if (activeAssignments.Count > 0)
                    {
                        foreach (var prev in activeAssignments)
                        {
                            prev.IsActive = false;
                            prev.AssignmentEndDate = request.AssignmentStartDate;
                            prev.OdometerAtReturn = request.OdometerAtHandover;
                            prev.VehicleConditionAtReturn = "Reassigned to another responsible person";
                        }

                        await db.SaveChangesAsync(innerCt);
                    }

                    var assignment = new VehicleAssignment
                    {
                        VehicleId = vehicle.Id,
                        ResponsiblePersonType = request.ResponsiblePersonType,
                        SalesRepresentativeId = request.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative ? request.ResponsiblePersonId : null,
                        EmployeeId = request.ResponsiblePersonType == ResponsiblePersonType.Employee ? request.ResponsiblePersonId : null,
                        AssignmentStartDate = request.AssignmentStartDate,
                        OdometerAtHandover = request.OdometerAtHandover,
                        VehicleConditionAtHandover = request.VehicleConditionAtHandover?.Trim(),
                        IsActive = true,
                        Notes = request.Notes?.Trim()
                    };

                    db.VehicleAssignments.Add(assignment);
                    vehicle.CurrentAssignment = assignment;
                    vehicle.CurrentOdometerReading = Math.Max(vehicle.CurrentOdometerReading, request.OdometerAtHandover);

                    db.VehicleOdometerLogs.Add(new VehicleOdometerLog
                    {
                        VehicleId = vehicle.Id,
                        ReadingDate = request.AssignmentStartDate,
                        Reading = request.OdometerAtHandover,
                        ReadingSource = OdometerReadingSource.Handover,
                        ReferenceType = nameof(VehicleAssignment),
                        Notes = $"Handover to {personNameEn} ({personNameAr})"
                    });

                    await db.SaveChangesAsync(innerCt);
                    vehicle.CurrentAssignmentId = assignment.Id;
                    await db.SaveChangesAsync(innerCt);
                    createdAssignment = assignment;
                }, ct);
            }
            catch (TransactionAbortException ex)
            {
                return Result<VehicleAssignmentDto>.Failure(ex.Error);
            }

            await auditLogger.LogAsync("Assign", nameof(VehicleAssignment), createdAssignment!.Id.ToString(), null,
                new { PlateNumber = plateSnapshot, request.ResponsiblePersonType, request.ResponsiblePersonId, request.AssignmentStartDate }, ct);

            return Result<VehicleAssignmentDto>.Success(new VehicleAssignmentDto(
                createdAssignment.Id,
                createdAssignment.VehicleId,
                plateSnapshot,
                createdAssignment.ResponsiblePersonType,
                request.ResponsiblePersonId,
                personNameAr,
                personNameEn,
                createdAssignment.AssignmentStartDate,
                null,
                createdAssignment.OdometerAtHandover,
                null,
                createdAssignment.VehicleConditionAtHandover,
                null,
                true,
                createdAssignment.Notes,
                createdAssignment.CreatedAtUtc,
                createdAssignment.RowVersion));
        }, ct);
    }

    public Task<Result<VehicleAssignmentDto>> EndAssignmentAsync(EndVehicleAssignmentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleAssignmentDto>(Permissions.Vehicles.Update) is { } authError)
            return Task.FromResult(authError);

        return endAssignValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var vehicleId = await db.VehicleAssignments
                .AsNoTracking()
                .Where(a => a.Id == request.AssignmentId)
                .Select(a => (int?)a.VehicleId)
                .FirstOrDefaultAsync(ct);

            if (!vehicleId.HasValue)
                return Result<VehicleAssignmentDto>.Failure("VehicleAssignment.NotFound", "Assignment not found.", ErrorType.NotFound);

            VehicleAssignment? updatedAssignment = null;
            string plateSnapshot = string.Empty;

            try
            {
                await db.ExecuteInTransactionAsync(async innerCt =>
                {
                    await db.AcquireVehicleLockAsync(vehicleId.Value, innerCt);

                    var assignment = await db.VehicleAssignments
                        .Include(a => a.Vehicle)
                        .Include(a => a.SalesRepresentative)
                        .Include(a => a.Employee)
                        .FirstOrDefaultAsync(a => a.Id == request.AssignmentId, innerCt);

                    if (assignment is null)
                        throw new TransactionAbortException(new ApiError("VehicleAssignment.NotFound", "Assignment not found.", ErrorType.NotFound));

                    if (!assignment.IsActive)
                        throw new TransactionAbortException(new ApiError("VehicleAssignment.NotActive", "Assignment is already ended.", ErrorType.BusinessRule));

                    var hasActiveCustody = await db.VehicleWeeklyCustodies
                        .AnyAsync(c => c.VehicleId == assignment.VehicleId && c.Status == WeeklyCustodyStatus.Active, innerCt);

                    if (hasActiveCustody)
                        throw new TransactionAbortException(new ApiError("Vehicle.ActiveCustodyExists", $"Cannot end vehicle assignment for '{assignment.Vehicle.PlateNumber}' while an active custody is unsettled. Please settle the active custody first.", ErrorType.BusinessRule));

                    assignment.IsActive = false;
                    assignment.AssignmentEndDate = request.EndDate;
                    assignment.OdometerAtReturn = request.OdometerAtReturn;
                    assignment.VehicleConditionAtReturn = request.VehicleConditionAtReturn?.Trim();
                    if (!string.IsNullOrWhiteSpace(request.Notes))
                        assignment.Notes = string.IsNullOrWhiteSpace(assignment.Notes) ? request.Notes.Trim() : $"{assignment.Notes} | {request.Notes.Trim()}";

                    var vehicle = assignment.Vehicle;
                    plateSnapshot = vehicle.PlateNumber;
                    if (vehicle.CurrentAssignmentId == assignment.Id)
                    {
                        vehicle.CurrentAssignmentId = null;
                        vehicle.CurrentAssignment = null;
                    }
                    vehicle.CurrentOdometerReading = Math.Max(vehicle.CurrentOdometerReading, request.OdometerAtReturn);

                    db.VehicleOdometerLogs.Add(new VehicleOdometerLog
                    {
                        VehicleId = vehicle.Id,
                        ReadingDate = request.EndDate,
                        Reading = request.OdometerAtReturn,
                        ReadingSource = OdometerReadingSource.Handover,
                        ReferenceType = nameof(VehicleAssignment),
                        ReferenceId = assignment.Id,
                        Notes = "Return on assignment ending"
                    });

                    await db.SaveChangesAsync(innerCt);
                    updatedAssignment = assignment;
                }, ct);
            }
            catch (TransactionAbortException ex)
            {
                return Result<VehicleAssignmentDto>.Failure(ex.Error);
            }

            await auditLogger.LogAsync("EndAssignment", nameof(VehicleAssignment), updatedAssignment!.Id.ToString(), null,
                new { PlateNumber = plateSnapshot, request.EndDate, request.OdometerAtReturn }, ct);

            return Result<VehicleAssignmentDto>.Success(MapAssignmentToDto(updatedAssignment));
        }, ct);
    }

    public async Task<Result<IReadOnlyList<VehicleAssignmentDto>>> GetAssignmentsAsync(int vehicleId, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<IReadOnlyList<VehicleAssignmentDto>>(Permissions.Vehicles.View) is { } authError)
            return authError;

        var items = await db.VehicleAssignments
            .AsNoTracking()
            .Include(a => a.Vehicle)
            .Include(a => a.SalesRepresentative)
            .Include(a => a.Employee)
            .Where(a => a.VehicleId == vehicleId)
            .OrderByDescending(a => a.AssignmentStartDate)
            .ThenByDescending(a => a.Id)
            .Select(a => MapAssignmentToDto(a))
            .ToListAsync(ct);

        return Result<IReadOnlyList<VehicleAssignmentDto>>.Success(items);
    }

    public Task<Result<VehicleOdometerLogDto>> RecordOdometerReadingAsync(RecordOdometerReadingRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleOdometerLogDto>(Permissions.Vehicles.Update) is { } authError)
            return Task.FromResult(authError);

        return odoValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var vehicle = await db.Vehicles.FirstOrDefaultAsync(v => v.Id == request.VehicleId, ct);
            if (vehicle is null)
                return Result<VehicleOdometerLogDto>.Failure("Vehicle.NotFound", "Vehicle not found.", ErrorType.NotFound);

            var log = new VehicleOdometerLog
            {
                VehicleId = vehicle.Id,
                ReadingDate = request.ReadingDate,
                Reading = request.Reading,
                ReadingSource = OdometerReadingSource.ManualReading,
                Notes = request.Notes?.Trim()
            };

            db.VehicleOdometerLogs.Add(log);
            vehicle.CurrentOdometerReading = Math.Max(vehicle.CurrentOdometerReading, request.Reading);

            await db.SaveChangesAsync(ct);

            return Result<VehicleOdometerLogDto>.Success(new VehicleOdometerLogDto(
                log.Id,
                vehicle.Id,
                vehicle.PlateNumber,
                log.ReadingDate,
                log.Reading,
                log.ReadingSource,
                log.ReferenceType,
                log.ReferenceId,
                log.Notes,
                false,
                null,
                null,
                null,
                log.CreatedAtUtc));
        }, ct);
    }

    public Task<Result<VehicleOdometerLogDto>> CorrectOdometerReadingAsync(CorrectOdometerReadingRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleOdometerLogDto>(Permissions.Vehicles.Update) is { } authError)
            return Task.FromResult(authError);

        return correctOdoValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var log = await db.VehicleOdometerLogs
                .Include(l => l.Vehicle)
                .FirstOrDefaultAsync(l => l.Id == request.LogId, ct);

            if (log is null)
                return Result<VehicleOdometerLogDto>.Failure("VehicleOdometerLog.NotFound", "Odometer log not found.", ErrorType.NotFound);

            log.Reading = request.CorrectedReading;
            log.IsCorrection = true;
            log.CorrectionReason = request.CorrectionReason.Trim();
            log.CorrectedAtUtc = dateTime.UtcNow;
            log.CorrectedBy = currentUser.Username ?? "System";

            // Recalculate highest reading
            var highest = await db.VehicleOdometerLogs
                .Where(l => l.VehicleId == log.VehicleId && l.Id != log.Id)
                .MaxAsync(l => (decimal?)l.Reading, ct) ?? 0m;

            log.Vehicle.CurrentOdometerReading = Math.Max(highest, request.CorrectedReading);

            await db.SaveChangesAsync(ct);

            return Result<VehicleOdometerLogDto>.Success(new VehicleOdometerLogDto(
                log.Id,
                log.VehicleId,
                log.Vehicle.PlateNumber,
                log.ReadingDate,
                log.Reading,
                log.ReadingSource,
                log.ReferenceType,
                log.ReferenceId,
                log.Notes,
                true,
                log.CorrectionReason,
                log.CorrectedAtUtc,
                log.CorrectedBy,
                log.CreatedAtUtc));
        }, ct);
    }

    public async Task<Result<IReadOnlyList<VehicleOdometerLogDto>>> GetOdometerLogsAsync(int vehicleId, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<IReadOnlyList<VehicleOdometerLogDto>>(Permissions.Vehicles.View) is { } authError)
            return authError;

        var items = await db.VehicleOdometerLogs
            .AsNoTracking()
            .Include(l => l.Vehicle)
            .Where(l => l.VehicleId == vehicleId)
            .OrderByDescending(l => l.ReadingDate)
            .ThenByDescending(l => l.Id)
            .Select(l => new VehicleOdometerLogDto(
                l.Id,
                l.VehicleId,
                l.Vehicle.PlateNumber,
                l.ReadingDate,
                l.Reading,
                l.ReadingSource,
                l.ReferenceType,
                l.ReferenceId,
                l.Notes,
                l.IsCorrection,
                l.CorrectionReason,
                l.CorrectedAtUtc,
                l.CorrectedBy,
                l.CreatedAtUtc))
            .ToListAsync(ct);

        return Result<IReadOnlyList<VehicleOdometerLogDto>>.Success(items);
    }

    private async Task<Result<VehicleDto>> GetDtoByIdAsync(int id, CancellationToken ct)
    {
        var v = await db.Vehicles
            .AsNoTracking()
            .Include(x => x.CurrentAssignment!)
                .ThenInclude(a => a.SalesRepresentative)
            .Include(x => x.CurrentAssignment!)
                .ThenInclude(a => a.Employee)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (v is null)
            return Result<VehicleDto>.Failure("Vehicle.NotFound", "Vehicle not found.", ErrorType.NotFound);

        return Result<VehicleDto>.Success(MapToDto(v));
    }

    private static VehicleDto MapToDto(Vehicle v)
    {
        var currentAssign = v.CurrentAssignment;
        int? respId = null;
        string? respNameAr = null;
        string? respNameEn = null;
        ResponsiblePersonType? respType = null;

        if (currentAssign != null)
        {
            respType = currentAssign.ResponsiblePersonType;
            if (currentAssign.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative && currentAssign.SalesRepresentative != null)
            {
                respId = currentAssign.SalesRepresentativeId;
                respNameAr = currentAssign.SalesRepresentative.NameAr;
                respNameEn = currentAssign.SalesRepresentative.NameEn;
            }
            else if (currentAssign.ResponsiblePersonType == ResponsiblePersonType.Employee && currentAssign.Employee != null)
            {
                respId = currentAssign.EmployeeId;
                respNameAr = currentAssign.Employee.NameAr;
                respNameEn = currentAssign.Employee.NameEn;
            }
        }

        return new VehicleDto(
            v.Id,
            v.PlateNumber,
            v.Make,
            v.Model,
            v.ManufacturingYear,
            v.PurchaseDate,
            v.PurchaseCost,
            v.ChassisNumber,
            v.EngineNumber,
            v.CurrentOdometerReading,
            v.Status,
            v.WeeklyCustodyTarget,
            v.CurrentAssignmentId,
            respType,
            respId,
            respNameAr,
            respNameEn,
            v.Notes,
            v.CreatedAtUtc,
            v.RowVersion);
    }

    private static VehicleAssignmentDto MapAssignmentToDto(VehicleAssignment a)
    {
        int respId = a.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative
            ? (a.SalesRepresentativeId ?? 0)
            : (a.EmployeeId ?? 0);

        string? nameAr = a.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative
            ? a.SalesRepresentative?.NameAr
            : a.Employee?.NameAr;

        string? nameEn = a.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative
            ? a.SalesRepresentative?.NameEn
            : a.Employee?.NameEn;

        return new VehicleAssignmentDto(
            a.Id,
            a.VehicleId,
            a.Vehicle?.PlateNumber,
            a.ResponsiblePersonType,
            respId,
            nameAr,
            nameEn,
            a.AssignmentStartDate,
            a.AssignmentEndDate,
            a.OdometerAtHandover,
            a.OdometerAtReturn,
            a.VehicleConditionAtHandover,
            a.VehicleConditionAtReturn,
            a.IsActive,
            a.Notes,
            a.CreatedAtUtc,
            a.RowVersion);
    }

    private sealed class TransactionAbortException(ApiError error) : Exception(error.Message)
    {
        public ApiError Error { get; } = error;
    }
}

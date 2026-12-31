using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.Vehicles;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Vehicles;

namespace SalesSystem.Application.Modules.Vehicles;

public interface IVehicleExpenseService
{
    Task<Result<PagedResult<VehicleExpenseDto>>> GetPagedAsync(VehicleExpenseFilterRequest request, CancellationToken ct = default);
    Task<Result<VehicleExpenseDto>> GetByIdAsync(int id, CancellationToken ct = default);
    Task<Result<VehicleExpenseDto>> CreateAsync(CreateVehicleExpenseRequest request, CancellationToken ct = default);
    Task<Result<VehicleExpenseDto>> UpdateAsync(int id, UpdateVehicleExpenseRequest request, CancellationToken ct = default);
    Task<Result> DeleteAsync(int id, CancellationToken ct = default);
    Task<Result<VehicleExpenseDto>> ApproveAsync(int id, ApproveDocumentRequest request, CancellationToken ct = default);
    Task<Result<VehicleExpenseDto>> CancelAsync(int id, CancelDocumentRequest request, CancellationToken ct = default);
}

public sealed class VehicleExpenseService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    IAuditLogger auditLogger,
    IValidator<VehicleExpenseFilterRequest> filterValidator,
    IValidator<CreateVehicleExpenseRequest> createValidator,
    IValidator<UpdateVehicleExpenseRequest> updateValidator) : IVehicleExpenseService
{
    private IQueryable<VehicleExpense> BuildFilteredQuery(VehicleExpenseFilterRequest request)
    {
        var query = db.VehicleExpenses
            .AsNoTracking()
            .Include(e => e.Vehicle)
            .AsQueryable();

        if (request.VehicleId.HasValue)
            query = query.Where(e => e.VehicleId == request.VehicleId.Value);

        if (request.ResponsiblePersonType.HasValue)
            query = query.Where(e => e.ResponsiblePersonType == request.ResponsiblePersonType.Value);

        if (request.ResponsiblePersonId.HasValue)
            query = query.Where(e => e.ResponsiblePersonId == request.ResponsiblePersonId.Value);

        if (request.CategoryType.HasValue)
            query = query.Where(e => e.CategoryType == request.CategoryType.Value);

        if (request.Status.HasValue)
            query = query.Where(e => e.Status == request.Status.Value);

        if (request.WeeklyCustodyId.HasValue)
            query = query.Where(e => e.WeeklyCustodyId == request.WeeklyCustodyId.Value);

        if (request.FromDate.HasValue)
            query = query.Where(e => e.ExpenseDate >= request.FromDate.Value);

        if (request.ToDate.HasValue)
            query = query.Where(e => e.ExpenseDate <= request.ToDate.Value);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(e =>
                e.ExpenseNumber.Contains(term) ||
                e.Description.Contains(term) ||
                (e.SupplierName != null && e.SupplierName.Contains(term)) ||
                (e.ReceiptNumber != null && e.ReceiptNumber.Contains(term)) ||
                e.Vehicle.PlateNumber.Contains(term));
        }

        return (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
        {
            ("expensedate", false) => query.OrderBy(e => e.ExpenseDate).ThenBy(e => e.Id),
            ("expensedate", true) => query.OrderByDescending(e => e.ExpenseDate).ThenByDescending(e => e.Id),
            ("expensenumber", false) => query.OrderBy(e => e.ExpenseNumber).ThenBy(e => e.Id),
            ("expensenumber", true) => query.OrderByDescending(e => e.ExpenseNumber).ThenByDescending(e => e.Id),
            ("amount", false) => query.OrderBy(e => e.Amount).ThenBy(e => e.Id),
            ("amount", true) => query.OrderByDescending(e => e.Amount).ThenByDescending(e => e.Id),
            ("categorytype", false) => query.OrderBy(e => e.CategoryType).ThenBy(e => e.Id),
            ("categorytype", true) => query.OrderByDescending(e => e.CategoryType).ThenByDescending(e => e.Id),
            _ => request.SortDescending
                ? query.OrderByDescending(e => e.ExpenseDate).ThenByDescending(e => e.Id)
                : query.OrderBy(e => e.ExpenseDate).ThenBy(e => e.Id)
        };
    }

    public Task<Result<PagedResult<VehicleExpenseDto>>> GetPagedAsync(VehicleExpenseFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<VehicleExpenseDto>>(Permissions.Vehicles.View) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = BuildFilteredQuery(request);
            var totalCount = await query.CountAsync(ct);
            var rawList = await query
                .Skip((request.PageNumber - 1) * request.PageSize)
                .Take(request.PageSize)
                .ToListAsync(ct);

            var personLookup = await BuildPersonLookupAsync(rawList, ct);
            var dtos = rawList.Select(e => MapToDto(e, personLookup)).ToList();

            return Result<PagedResult<VehicleExpenseDto>>.Success(new PagedResult<VehicleExpenseDto>(dtos, totalCount, request.PageNumber, request.PageSize));
        }, ct);
    }

    public async Task<Result<VehicleExpenseDto>> GetByIdAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleExpenseDto>(Permissions.Vehicles.View) is { } authError)
            return authError;

        var entity = await db.VehicleExpenses
            .AsNoTracking()
            .Include(e => e.Vehicle)
            .FirstOrDefaultAsync(e => e.Id == id, ct);

        if (entity is null)
            return Result<VehicleExpenseDto>.Failure("VehicleExpense.NotFound", "Vehicle expense not found.", ErrorType.NotFound);

        var personLookup = await BuildPersonLookupAsync([entity], ct);
        return Result<VehicleExpenseDto>.Success(MapToDto(entity, personLookup));
    }

    public Task<Result<VehicleExpenseDto>> CreateAsync(CreateVehicleExpenseRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleExpenseDto>(Permissions.Vehicles.Create) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var vehicle = await db.Vehicles
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.Id == request.VehicleId, ct);

            if (vehicle is null)
                return Result<VehicleExpenseDto>.Failure("Vehicle.NotFound", "Vehicle not found.", ErrorType.NotFound);

            var resolution = await ResolveAssignmentForExpenseAsync(
                vehicle.Id,
                vehicle.PlateNumber,
                request.ExpenseDate,
                request.VehicleAssignmentId,
                ct);
            if (resolution.IsFailure)
                return Result<VehicleExpenseDto>.Failure(resolution.Error!);

            var (resolvedAssignmentId, responsiblePersonType, responsiblePersonId) = resolution.Value;

            var expenseNumber = await GenerateExpenseNumberAsync(request.ExpenseDate.Year, ct);

            var entity = new VehicleExpense
            {
                ExpenseNumber = expenseNumber,
                ExpenseDate = request.ExpenseDate,
                VehicleId = vehicle.Id,
                VehicleAssignmentId = resolvedAssignmentId,
                ResponsiblePersonType = responsiblePersonType,
                ResponsiblePersonId = responsiblePersonId,
                CategoryType = request.CategoryType,
                Amount = decimal.Round(request.Amount, 4, MidpointRounding.AwayFromZero),
                OdometerReading = decimal.Round(request.OdometerReading, 2, MidpointRounding.AwayFromZero),
                FuelLiters = request.FuelLiters.HasValue ? decimal.Round(request.FuelLiters.Value, 2, MidpointRounding.AwayFromZero) : null,
                PricePerLiter = request.PricePerLiter.HasValue ? decimal.Round(request.PricePerLiter.Value, 4, MidpointRounding.AwayFromZero) : null,
                SupplierName = string.IsNullOrWhiteSpace(request.SupplierName) ? null : request.SupplierName.Trim(),
                ReceiptNumber = string.IsNullOrWhiteSpace(request.ReceiptNumber) ? null : request.ReceiptNumber.Trim(),
                Description = request.Description.Trim(),
                Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
                Status = DocumentStatus.Draft
            };

            db.VehicleExpenses.Add(entity);

            if (request.OdometerReading > 0)
            {
                vehicle.CurrentOdometerReading = Math.Max(vehicle.CurrentOdometerReading, request.OdometerReading);
                var odoLog = new VehicleOdometerLog
                {
                    VehicleId = vehicle.Id,
                    ReadingDate = request.ExpenseDate,
                    Reading = request.OdometerReading,
                    ReadingSource = OdometerReadingSource.Expense,
                    ReferenceType = nameof(VehicleExpense),
                    Notes = $"Expense {expenseNumber} ({request.CategoryType})"
                };
                db.VehicleOdometerLogs.Add(odoLog);
            }

            await db.SaveChangesAsync(ct);

            await auditLogger.LogAsync("Create", nameof(VehicleExpense), entity.Id.ToString(), null,
                new { entity.ExpenseNumber, entity.VehicleId, entity.VehicleAssignmentId, entity.ResponsiblePersonType, entity.ResponsiblePersonId, entity.CategoryType, entity.Amount }, ct);

            return await GetByIdAsync(entity.Id, ct);
        }, ct);
    }

    public Task<Result<VehicleExpenseDto>> UpdateAsync(int id, UpdateVehicleExpenseRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleExpenseDto>(Permissions.Vehicles.Update) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.VehicleExpenses
                .Include(e => e.Vehicle)
                .FirstOrDefaultAsync(e => e.Id == id, ct);

            if (entity is null)
                return Result<VehicleExpenseDto>.Failure("VehicleExpense.NotFound", "Vehicle expense not found.", ErrorType.NotFound);

            if (entity.Status != DocumentStatus.Draft)
                return Result<VehicleExpenseDto>.Failure("VehicleExpense.Immutable", $"Expense '{entity.ExpenseNumber}' is {entity.Status} and cannot be modified.", ErrorType.Validation);

            var effectiveRequestedAssignmentId = request.VehicleAssignmentId
                ?? (request.ExpenseDate == entity.ExpenseDate ? entity.VehicleAssignmentId : null);

            var resolution = await ResolveAssignmentForExpenseAsync(
                entity.VehicleId,
                entity.Vehicle.PlateNumber,
                request.ExpenseDate,
                effectiveRequestedAssignmentId,
                ct);
            if (resolution.IsFailure)
                return Result<VehicleExpenseDto>.Failure(resolution.Error!);

            var (resolvedAssignmentId, resolvedPersonType, resolvedPersonId) = resolution.Value;

            db.SetOriginalRowVersion(entity, request.RowVersion);
            var oldValues = new
            {
                entity.ExpenseDate,
                OldAssignmentId = entity.VehicleAssignmentId,
                OldResponsiblePersonType = entity.ResponsiblePersonType,
                OldResponsiblePersonId = entity.ResponsiblePersonId,
                entity.CategoryType,
                entity.Amount,
                entity.OdometerReading
            };

            entity.VehicleAssignmentId = resolvedAssignmentId;
            entity.ResponsiblePersonType = resolvedPersonType;
            entity.ResponsiblePersonId = resolvedPersonId;
            entity.ExpenseDate = request.ExpenseDate;
            entity.CategoryType = request.CategoryType;
            entity.Amount = decimal.Round(request.Amount, 4, MidpointRounding.AwayFromZero);
            entity.OdometerReading = decimal.Round(request.OdometerReading, 2, MidpointRounding.AwayFromZero);
            entity.FuelLiters = request.FuelLiters.HasValue ? decimal.Round(request.FuelLiters.Value, 2, MidpointRounding.AwayFromZero) : null;
            entity.PricePerLiter = request.PricePerLiter.HasValue ? decimal.Round(request.PricePerLiter.Value, 4, MidpointRounding.AwayFromZero) : null;
            entity.SupplierName = string.IsNullOrWhiteSpace(request.SupplierName) ? null : request.SupplierName.Trim();
            entity.ReceiptNumber = string.IsNullOrWhiteSpace(request.ReceiptNumber) ? null : request.ReceiptNumber.Trim();
            entity.Description = request.Description.Trim();
            entity.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();

            if (request.OdometerReading > 0)
            {
                entity.Vehicle.CurrentOdometerReading = Math.Max(entity.Vehicle.CurrentOdometerReading, request.OdometerReading);
            }

            await db.SaveChangesAsync(ct);

            await auditLogger.LogAsync("Update", nameof(VehicleExpense), entity.Id.ToString(), oldValues,
                new
                {
                    entity.ExpenseDate,
                    NewAssignmentId = entity.VehicleAssignmentId,
                    NewResponsiblePersonType = entity.ResponsiblePersonType,
                    NewResponsiblePersonId = entity.ResponsiblePersonId,
                    entity.CategoryType,
                    entity.Amount,
                    entity.OdometerReading
                }, ct);

            return await GetByIdAsync(entity.Id, ct);
        }, ct);
    }

    private async Task<Result<(int AssignmentId, ResponsiblePersonType PersonType, int PersonId)>> ResolveAssignmentForExpenseAsync(
        int vehicleId,
        string plateNumber,
        DateOnly expenseDate,
        int? requestedAssignmentId,
        CancellationToken ct)
    {
        var coveringAssignments = await db.VehicleAssignments
            .AsNoTracking()
            .Where(a => a.VehicleId == vehicleId &&
                        a.AssignmentStartDate <= expenseDate &&
                        (a.AssignmentEndDate == null || a.AssignmentEndDate >= expenseDate))
            .OrderByDescending(a => a.AssignmentStartDate)
            .ThenByDescending(a => a.IsActive)
            .ThenByDescending(a => a.Id)
            .ToListAsync(ct);

        if (coveringAssignments.Count == 0)
        {
            return Result<(int, ResponsiblePersonType, int)>.Failure(
                "Vehicle.NoAssignment",
                $"Vehicle '{plateNumber}' does not have an assignment covering expense date {expenseDate:yyyy-MM-dd}.",
                ErrorType.BusinessRule);
        }

        VehicleAssignment selected;
        if (coveringAssignments.Count > 1)
        {
            if (!requestedAssignmentId.HasValue)
            {
                return Result<(int, ResponsiblePersonType, int)>.Failure(
                    "VehicleExpense.AssignmentSelectionRequired",
                    $"Multiple vehicle assignments cover {expenseDate:yyyy-MM-dd} for vehicle '{plateNumber}'. Please explicitly select the responsible assignment.",
                    ErrorType.BusinessRule);
            }

            var match = coveringAssignments.FirstOrDefault(a => a.Id == requestedAssignmentId.Value);
            if (match is null)
            {
                return Result<(int, ResponsiblePersonType, int)>.Failure(
                    "VehicleExpense.InvalidAssignmentForDate",
                    $"Selected assignment #{requestedAssignmentId.Value} does not cover expense date {expenseDate:yyyy-MM-dd} for vehicle '{plateNumber}'.",
                    ErrorType.BusinessRule);
            }

            selected = match;
        }
        else
        {
            selected = coveringAssignments[0];
            if (requestedAssignmentId.HasValue && requestedAssignmentId.Value != selected.Id)
            {
                return Result<(int, ResponsiblePersonType, int)>.Failure(
                    "VehicleExpense.InvalidAssignmentForDate",
                    $"Selected assignment #{requestedAssignmentId.Value} does not cover expense date {expenseDate:yyyy-MM-dd} for vehicle '{plateNumber}'.",
                    ErrorType.BusinessRule);
            }
        }

        var personId = selected.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative
            ? (selected.SalesRepresentativeId ?? 0)
            : (selected.EmployeeId ?? 0);

        if (personId <= 0)
        {
            return Result<(int, ResponsiblePersonType, int)>.Failure(
                "Vehicle.NoAssignment",
                $"Assignment #{selected.Id} on vehicle '{plateNumber}' does not have a valid responsible person.",
                ErrorType.BusinessRule);
        }

        return Result<(int, ResponsiblePersonType, int)>.Success((selected.Id, selected.ResponsiblePersonType, personId));
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission(Permissions.Vehicles.Delete) is { } authError)
            return authError;

        var entity = await db.VehicleExpenses.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entity is null)
            return Result.Failure("VehicleExpense.NotFound", "Vehicle expense not found.", ErrorType.NotFound);

        if (entity.Status != DocumentStatus.Draft)
            return Result.Failure("VehicleExpense.CannotDelete", $"Cannot delete expense '{entity.ExpenseNumber}' because it is {entity.Status}.", ErrorType.BusinessRule);

        db.VehicleExpenses.Remove(entity);
        await db.SaveChangesAsync(ct);

        await auditLogger.LogAsync("Delete", nameof(VehicleExpense), id.ToString(), new { entity.ExpenseNumber }, null, ct);

        return Result.Success();
    }

    public async Task<Result<VehicleExpenseDto>> ApproveAsync(int id, ApproveDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleExpenseDto>(Permissions.Vehicles.Approve) is { } authError)
            return authError;

        var entity = await db.VehicleExpenses
            .Include(e => e.Vehicle)
            .FirstOrDefaultAsync(e => e.Id == id, ct);

        if (entity is null)
            return Result<VehicleExpenseDto>.Failure("VehicleExpense.NotFound", "Vehicle expense not found.", ErrorType.NotFound);

        if (entity.Status != DocumentStatus.Draft)
            return Result<VehicleExpenseDto>.Failure("VehicleExpense.InvalidStatus", $"Only Draft expenses can be approved. Current status is {entity.Status}.", ErrorType.Validation);

        // Explicit attribution revalidation before approval (never silently mutate attribution)
        var coveringAssignments = await db.VehicleAssignments
            .AsNoTracking()
            .Where(a => a.VehicleId == entity.VehicleId &&
                        a.AssignmentStartDate <= entity.ExpenseDate &&
                        (a.AssignmentEndDate == null || a.AssignmentEndDate >= entity.ExpenseDate))
            .ToListAsync(ct);

        VehicleAssignment? matchedAssignment = entity.VehicleAssignmentId.HasValue
            ? coveringAssignments.FirstOrDefault(a => a.Id == entity.VehicleAssignmentId.Value)
            : (coveringAssignments.Count == 1 ? coveringAssignments[0] : null);

        var matchedPersonId = matchedAssignment is null
            ? 0
            : (matchedAssignment.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative
                ? (matchedAssignment.SalesRepresentativeId ?? 0)
                : (matchedAssignment.EmployeeId ?? 0));

        if (matchedAssignment is null ||
            matchedAssignment.ResponsiblePersonType != entity.ResponsiblePersonType ||
            matchedPersonId != entity.ResponsiblePersonId)
        {
            return Result<VehicleExpenseDto>.Failure(
                "VehicleExpense.AttributionStale",
                "Expense assignment or responsible person attribution is no longer valid for its expense date. Update and re-save the draft before approving.",
                ErrorType.BusinessRule);
        }

        db.SetOriginalRowVersion(entity, request.RowVersion);

        try
        {
            entity.MarkApproved(dateTime.UtcNow, currentUser.Username ?? "System");
            await db.SaveChangesAsync(ct);

            await auditLogger.LogAsync("Approve", nameof(VehicleExpense), entity.Id.ToString(),
                new { Status = DocumentStatus.Draft },
                new { Status = entity.Status, entity.ExpenseNumber, entity.Amount },
                ct);
        }
        catch (DomainException ex)
        {
            return Result<VehicleExpenseDto>.Failure("VehicleExpense.DomainError", ex.Message, ErrorType.Validation);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<VehicleExpenseDto>.Failure("Concurrency.Conflict", "Vehicle expense was modified concurrently. Please reload and try again.", ErrorType.Conflict);
        }

        return await GetByIdAsync(entity.Id, ct);
    }

    public async Task<Result<VehicleExpenseDto>> CancelAsync(int id, CancelDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleExpenseDto>(Permissions.Vehicles.Cancel) is { } authError)
            return authError;

        if (string.IsNullOrWhiteSpace(request.Reason))
            return Result<VehicleExpenseDto>.Failure("VehicleExpense.CancelReasonRequired", "Cancellation reason is required.", ErrorType.Validation);

        var entity = await db.VehicleExpenses
            .Include(e => e.Vehicle)
            .FirstOrDefaultAsync(e => e.Id == id, ct);

        if (entity is null)
            return Result<VehicleExpenseDto>.Failure("VehicleExpense.NotFound", "Vehicle expense not found.", ErrorType.NotFound);

        if (entity.Status != DocumentStatus.Approved)
            return Result<VehicleExpenseDto>.Failure("VehicleExpense.InvalidStatus", $"Only Approved expenses can be cancelled. Current status is {entity.Status}.", ErrorType.Validation);

        if (entity.WeeklyCustodyId.HasValue)
            return Result<VehicleExpenseDto>.Failure("VehicleExpense.AlreadySettled", "Cannot cancel an expense that has been settled in a weekly custody. Cancel the weekly custody settlement first.", ErrorType.BusinessRule);

        db.SetOriginalRowVersion(entity, request.RowVersion);

        try
        {
            entity.MarkCancelled(dateTime.UtcNow, currentUser.Username ?? "System", request.Reason);
            await db.SaveChangesAsync(ct);

            await auditLogger.LogAsync("Cancel", nameof(VehicleExpense), entity.Id.ToString(),
                new { Status = DocumentStatus.Approved },
                new { Status = entity.Status, entity.ExpenseNumber, request.Reason },
                ct);
        }
        catch (DomainException ex)
        {
            return Result<VehicleExpenseDto>.Failure("VehicleExpense.DomainError", ex.Message, ErrorType.Validation);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<VehicleExpenseDto>.Failure("Concurrency.Conflict", "Vehicle expense was modified concurrently. Please reload and try again.", ErrorType.Conflict);
        }

        return await GetByIdAsync(entity.Id, ct);
    }

    private async Task<string> GenerateExpenseNumberAsync(int year, CancellationToken ct)
    {
        var settings = await db.SystemSettings.AsNoTracking().Select(s => new { s.VehicleExpensePrefix, s.DocumentSequenceDigits }).FirstOrDefaultAsync(ct);
        var prefix = settings?.VehicleExpensePrefix ?? "VEXP-";
        var digits = settings?.DocumentSequenceDigits ?? 4;
        var basePrefix = $"{prefix}{year}-";

        var lastNumber = await db.VehicleExpenses
            .AsNoTracking()
            .Where(e => e.ExpenseNumber.StartsWith(basePrefix))
            .OrderByDescending(e => e.Id)
            .Select(e => e.ExpenseNumber)
            .FirstOrDefaultAsync(ct);

        var nextSeq = 1;
        if (!string.IsNullOrWhiteSpace(lastNumber))
        {
            var suffix = lastNumber[basePrefix.Length..];
            if (int.TryParse(suffix, out var parsed))
                nextSeq = parsed + 1;
        }

        return $"{basePrefix}{nextSeq.ToString().PadLeft(Math.Max(4, digits), '0')}";
    }

    private async Task<Dictionary<(ResponsiblePersonType, int), (string NameAr, string NameEn)>> BuildPersonLookupAsync(
        IEnumerable<VehicleExpense> expenses,
        CancellationToken ct)
    {
        var lookup = new Dictionary<(ResponsiblePersonType, int), (string NameAr, string NameEn)>();

        var repIds = expenses
            .Where(e => e.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative)
            .Select(e => e.ResponsiblePersonId)
            .Distinct()
            .ToList();

        if (repIds.Count > 0)
        {
            var reps = await db.SalesRepresentatives
                .AsNoTracking()
                .Where(r => repIds.Contains(r.Id))
                .Select(r => new { r.Id, r.NameAr, r.NameEn })
                .ToListAsync(ct);

            foreach (var r in reps)
                lookup[(ResponsiblePersonType.SalesRepresentative, r.Id)] = (r.NameAr, r.NameEn);
        }

        var empIds = expenses
            .Where(e => e.ResponsiblePersonType == ResponsiblePersonType.Employee)
            .Select(e => e.ResponsiblePersonId)
            .Distinct()
            .ToList();

        if (empIds.Count > 0)
        {
            var emps = await db.Employees
                .AsNoTracking()
                .Where(e => empIds.Contains(e.Id))
                .Select(e => new { e.Id, e.NameAr, e.NameEn })
                .ToListAsync(ct);

            foreach (var e in emps)
                lookup[(ResponsiblePersonType.Employee, e.Id)] = (e.NameAr, e.NameEn);
        }

        return lookup;
    }

    private static VehicleExpenseDto MapToDto(
        VehicleExpense e,
        IReadOnlyDictionary<(ResponsiblePersonType, int), (string NameAr, string NameEn)> personLookup)
    {
        string? nameAr = null;
        string? nameEn = null;
        if (personLookup.TryGetValue((e.ResponsiblePersonType, e.ResponsiblePersonId), out var names))
        {
            nameAr = names.NameAr;
            nameEn = names.NameEn;
        }

        return new VehicleExpenseDto(
            e.Id,
            e.ExpenseNumber,
            e.ExpenseDate,
            e.VehicleId,
            e.Vehicle?.PlateNumber,
            e.ResponsiblePersonType,
            e.ResponsiblePersonId,
            nameAr,
            nameEn,
            e.CategoryType,
            e.Amount,
            e.OdometerReading,
            e.FuelLiters,
            e.PricePerLiter,
            e.SupplierName,
            e.ReceiptNumber,
            e.Description,
            e.Notes,
            e.Status,
            e.WeeklyCustodyId,
            e.ApprovedAtUtc,
            e.ApprovedBy,
            e.CancelledAtUtc,
            e.CancelledBy,
            e.CreatedAtUtc,
            e.RowVersion,
            e.VehicleAssignmentId);
    }
}

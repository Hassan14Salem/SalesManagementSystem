using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Application.Modules.Financial;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Vehicles;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Vehicles;

namespace SalesSystem.Application.Modules.Vehicles;

public sealed record WeeklyCustodyPreviewDto(
    int VehicleId,
    string PlateNumber,
    ResponsiblePersonType? ResponsiblePersonType,
    int? ResponsiblePersonId,
    string? ResponsiblePersonNameAr,
    string? ResponsiblePersonNameEn,
    DateOnly WeekStartDate,
    DateOnly WeekEndDate,
    decimal CarriedForwardFromPreviousWeek,
    decimal DisbursedAmount,
    decimal TotalAvailableFunds,
    decimal TotalApprovedExpenses,
    decimal BalanceDifference,
    int ApprovedExpensesCount,
    CustodySettlementAction RecommendedAction,
    DateTimeOffset DisbursedAtUtc = default,
    int? CarriedForwardFromCustodyId = null);

public interface IVehicleCustodyService
{
    Task<Result<PagedResult<VehicleWeeklyCustodyDto>>> GetPagedAsync(VehicleWeeklyCustodyFilterRequest request, CancellationToken ct = default);
    Task<Result<VehicleWeeklyCustodyDto>> GetByIdAsync(int id, CancellationToken ct = default);
    Task<Result<VehicleWeeklyCustodyDto>> DisburseWeeklyCustodyAsync(DisburseWeeklyCustodyRequest request, CancellationToken ct = default);
    Task<Result<VehicleWeeklyCustodyDto>> SettleWeeklyCustodyAsync(SettleWeeklyCustodyRequest request, CancellationToken ct = default);
    Task<Result<VehicleWeeklyCustodyDto>> CancelWeeklyCustodySettlementAsync(CancelWeeklyCustodySettlementRequest request, CancellationToken ct = default);
    Task<Result<VehicleWeeklyCustodyDto>> HandoverOpenCustodyAsync(HandoverCustodyRequest request, CancellationToken ct = default);
    Task<Result<IReadOnlyList<VehicleCustodyHandoverDto>>> GetHandoversAsync(int custodyId, CancellationToken ct = default);
    Task<Result<WeeklyCustodyPreviewDto>> GetWeeklyCustodyPreviewAsync(int custodyId, CancellationToken ct = default);
}

public sealed class VehicleCustodyService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    IAuditLogger auditLogger,
    ISystemSettingsAccessor settingsAccessor,
    IFinancialPostingService financialPostingService,
    IValidator<VehicleWeeklyCustodyFilterRequest> filterValidator,
    IValidator<DisburseWeeklyCustodyRequest> disburseValidator,
    IValidator<SettleWeeklyCustodyRequest> settleValidator,
    IValidator<CancelWeeklyCustodySettlementRequest> cancelValidator,
    IValidator<HandoverCustodyRequest> handoverValidator) : IVehicleCustodyService
{
    private async Task<string> GetBusinessTimeZoneIdAsync(CancellationToken ct) =>
        (await settingsAccessor.GetRuntimeSettingsAsync(ct)).BusinessTimeZoneId;
    private IQueryable<VehicleWeeklyCustody> BuildFilteredQuery(VehicleWeeklyCustodyFilterRequest request)
    {
        var query = db.VehicleWeeklyCustodies
            .AsNoTracking()
            .Include(c => c.Vehicle)
            .AsQueryable();

        if (request.VehicleId.HasValue)
            query = query.Where(c => c.VehicleId == request.VehicleId.Value);

        if (request.ResponsiblePersonType.HasValue)
            query = query.Where(c => c.ResponsiblePersonType == request.ResponsiblePersonType.Value);

        if (request.ResponsiblePersonId.HasValue)
            query = query.Where(c => c.ResponsiblePersonId == request.ResponsiblePersonId.Value);

        if (request.Status.HasValue)
            query = query.Where(c => c.Status == request.Status.Value);

        if (request.FromDate.HasValue)
            query = query.Where(c => c.WeekStartDate >= request.FromDate.Value);

        if (request.ToDate.HasValue)
            query = query.Where(c => c.WeekStartDate <= request.ToDate.Value);

        return (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
        {
            ("weekstartdate", false) => query.OrderBy(c => c.WeekStartDate).ThenBy(c => c.Id),
            ("weekstartdate", true) => query.OrderByDescending(c => c.WeekStartDate).ThenByDescending(c => c.Id),
            ("status", false) => query.OrderBy(c => c.Status).ThenBy(c => c.Id),
            ("status", true) => query.OrderByDescending(c => c.Status).ThenByDescending(c => c.Id),
            _ => request.SortDescending
                ? query.OrderByDescending(c => c.WeekStartDate).ThenByDescending(c => c.Id)
                : query.OrderBy(c => c.WeekStartDate).ThenBy(c => c.Id)
        };
    }

    public Task<Result<PagedResult<VehicleWeeklyCustodyDto>>> GetPagedAsync(VehicleWeeklyCustodyFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<VehicleWeeklyCustodyDto>>(Permissions.Vehicles.View) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = BuildFilteredQuery(request);
            var totalCount = await query.CountAsync(ct);
            var rawList = await query
                .Skip((request.PageNumber - 1) * request.PageSize)
                .Take(request.PageSize)
                .ToListAsync(ct);

            var personLookup = await BuildPersonLookupAsync(rawList.Select(c => (c.ResponsiblePersonType, c.ResponsiblePersonId)), ct);
            var liveStatsLookup = await BuildLiveActiveStatsLookupAsync(rawList, ct);
            var handoverCounts = await BuildHandoverCountLookupAsync(rawList.Select(c => c.Id), ct);
            var dtos = rawList.Select(c => MapToDto(c, personLookup, liveStatsLookup, handoverCounts)).ToList();

            return Result<PagedResult<VehicleWeeklyCustodyDto>>.Success(new PagedResult<VehicleWeeklyCustodyDto>(dtos, totalCount, request.PageNumber, request.PageSize));
        }, ct);
    }

    public async Task<Result<VehicleWeeklyCustodyDto>> GetByIdAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleWeeklyCustodyDto>(Permissions.Vehicles.View) is { } authError)
            return authError;

        var entity = await db.VehicleWeeklyCustodies
            .AsNoTracking()
            .Include(c => c.Vehicle)
            .FirstOrDefaultAsync(c => c.Id == id, ct);

        if (entity is null)
            return Result<VehicleWeeklyCustodyDto>.Failure("VehicleWeeklyCustody.NotFound", "Custody record not found.", ErrorType.NotFound);

        var personLookup = await BuildPersonLookupAsync([(entity.ResponsiblePersonType, entity.ResponsiblePersonId)], ct);
        var liveStatsLookup = await BuildLiveActiveStatsLookupAsync([entity], ct);
        var handoverCounts = await BuildHandoverCountLookupAsync([entity.Id], ct);
        return Result<VehicleWeeklyCustodyDto>.Success(MapToDto(entity, personLookup, liveStatsLookup, handoverCounts));
    }

    public Task<Result<VehicleWeeklyCustodyDto>> DisburseWeeklyCustodyAsync(DisburseWeeklyCustodyRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleWeeklyCustodyDto>(Permissions.Vehicles.Approve) is { } authError)
            return Task.FromResult(authError);

        return disburseValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var vehicle = await db.Vehicles
                .AsNoTracking()
                .Include(v => v.CurrentAssignment!)
                    .ThenInclude(a => a.SalesRepresentative)
                .Include(v => v.CurrentAssignment!)
                    .ThenInclude(a => a.Employee)
                .FirstOrDefaultAsync(v => v.Id == request.VehicleId, ct);

            if (vehicle is null)
                return Result<VehicleWeeklyCustodyDto>.Failure("Vehicle.NotFound", "Vehicle not found.", ErrorType.NotFound);

            if (vehicle.CurrentAssignment == null || !vehicle.CurrentAssignment.IsActive)
                return Result<VehicleWeeklyCustodyDto>.Failure("Vehicle.NoActiveAssignment", $"Vehicle '{vehicle.PlateNumber}' has no active responsible person assigned. Please assign a responsible person first.", ErrorType.BusinessRule);

            var assign = vehicle.CurrentAssignment;
            var respType = assign.ResponsiblePersonType;
            var respId = respType == ResponsiblePersonType.SalesRepresentative
                ? (assign.SalesRepresentativeId ?? 0)
                : (assign.EmployeeId ?? 0);

            if (respId <= 0)
                return Result<VehicleWeeklyCustodyDto>.Failure("Vehicle.NoActiveAssignment", $"Vehicle '{vehicle.PlateNumber}' does not have a valid responsible person ID.", ErrorType.BusinessRule);

            var respNameAr = respType == ResponsiblePersonType.SalesRepresentative ? assign.SalesRepresentative?.NameAr : assign.Employee?.NameAr;
            var respNameEn = respType == ResponsiblePersonType.SalesRepresentative ? assign.SalesRepresentative?.NameEn : assign.Employee?.NameEn;

            // Enforce: At most 1 Active/Unsettled custody per vehicle
            var activeForVehicle = await db.VehicleWeeklyCustodies
                .AsNoTracking()
                .AnyAsync(c => c.VehicleId == request.VehicleId && c.Status == WeeklyCustodyStatus.Active, ct);

            if (activeForVehicle)
                return Result<VehicleWeeklyCustodyDto>.Failure(
                    "VehicleCustody.ActiveVehicleExists",
                    $"Vehicle '{vehicle.PlateNumber}' already has an active unsettled custody. Please settle it before disbursing a new custody.",
                    ErrorType.Conflict);

            // Enforce: At most 1 Active/Unsettled custody per responsible person across all vehicles
            var activeForPerson = await db.VehicleWeeklyCustodies
                .AsNoTracking()
                .AnyAsync(c => c.ResponsiblePersonType == respType &&
                               c.ResponsiblePersonId == respId &&
                               c.Status == WeeklyCustodyStatus.Active, ct);

            if (activeForPerson)
                return Result<VehicleWeeklyCustodyDto>.Failure(
                    "VehicleCustody.ActivePersonExists",
                    "The assigned responsible person already has an active unsettled custody on another vehicle. Please settle it first.",
                    ErrorType.Conflict);

            var nowUtc = dateTime.UtcNow;
            var businessTz = await GetBusinessTimeZoneIdAsync(ct);
            var disbursedAmount = decimal.Round(request.DisbursedAmount, 4, MidpointRounding.AwayFromZero);
            var actor = currentUser.Username ?? "System";

            VehicleWeeklyCustody? createdCustody = null;
            string plateSnapshot = vehicle.PlateNumber;

            try
            {
                await db.ExecuteInTransactionAsync(async innerCt =>
                {
                    await db.AcquireVehicleLockAsync(request.VehicleId, innerCt);

                    var lockedVehicle = await db.Vehicles
                        .Include(v => v.CurrentAssignment!)
                            .ThenInclude(a => a.SalesRepresentative)
                        .Include(v => v.CurrentAssignment!)
                            .ThenInclude(a => a.Employee)
                        .FirstOrDefaultAsync(v => v.Id == request.VehicleId, innerCt);

                    if (lockedVehicle is null)
                        throw new TransactionAbortException(new ApiError("Vehicle.NotFound", "Vehicle not found.", ErrorType.NotFound));

                    if (lockedVehicle.CurrentAssignment is null || !lockedVehicle.CurrentAssignment.IsActive || lockedVehicle.CurrentAssignment.Id <= 0)
                        throw new TransactionAbortException(new ApiError("Vehicle.NoActiveAssignment", $"Vehicle '{lockedVehicle.PlateNumber}' has no active responsible person assigned. Please assign a responsible person first.", ErrorType.BusinessRule));

                    var lockedAssign = lockedVehicle.CurrentAssignment;
                    var lockedRespType = lockedAssign.ResponsiblePersonType;
                    var lockedRespId = lockedRespType == ResponsiblePersonType.SalesRepresentative
                        ? (lockedAssign.SalesRepresentativeId ?? 0)
                        : (lockedAssign.EmployeeId ?? 0);

                    if (lockedRespId <= 0)
                        throw new TransactionAbortException(new ApiError("Vehicle.NoActiveAssignment", $"Vehicle '{lockedVehicle.PlateNumber}' does not have a valid responsible person ID.", ErrorType.BusinessRule));

                    var lockedNameAr = lockedRespType == ResponsiblePersonType.SalesRepresentative ? lockedAssign.SalesRepresentative?.NameAr : lockedAssign.Employee?.NameAr;
                    var lockedNameEn = lockedRespType == ResponsiblePersonType.SalesRepresentative ? lockedAssign.SalesRepresentative?.NameEn : lockedAssign.Employee?.NameEn;
                    plateSnapshot = lockedVehicle.PlateNumber;

                    // Re-check inside transaction for concurrency safety
                    if (await db.VehicleWeeklyCustodies.AnyAsync(c => c.VehicleId == request.VehicleId && c.Status == WeeklyCustodyStatus.Active, innerCt))
                        throw new TransactionAbortException(new ApiError("VehicleCustody.ActiveVehicleExists", $"Vehicle '{lockedVehicle.PlateNumber}' already has an active unsettled custody.", ErrorType.Conflict));

                    if (await db.VehicleWeeklyCustodies.AnyAsync(c => c.ResponsiblePersonType == lockedRespType && c.ResponsiblePersonId == lockedRespId && c.Status == WeeklyCustodyStatus.Active, innerCt))
                        throw new TransactionAbortException(new ApiError("VehicleCustody.ActivePersonExists", "Responsible person already has an active unsettled custody.", ErrorType.Conflict));

                    // Check unconsumed carry-forward from most recent settled custody for this vehicle
                    var prevCustody = await db.VehicleWeeklyCustodies
                        .Where(c => c.VehicleId == request.VehicleId &&
                                    c.Status == WeeklyCustodyStatus.Settled &&
                                    c.CarriedForwardToNextWeekAmount > 0m &&
                                    c.ConsumedByCustodyId == null &&
                                    !db.VehicleWeeklyCustodies.Any(child =>
                                        child.CarriedForwardFromCustodyId == c.Id &&
                                        child.Status != WeeklyCustodyStatus.Cancelled))
                        .OrderByDescending(c => c.SettledAtUtc)
                        .ThenByDescending(c => c.Id)
                        .FirstOrDefaultAsync(innerCt);

                    var carriedForward = prevCustody?.CarriedForwardToNextWeekAmount ?? 0m;
                    var totalAvailable = decimal.Round(carriedForward + disbursedAmount, 4, MidpointRounding.AwayFromZero);

                    if (totalAvailable <= 0m)
                        throw new TransactionAbortException(new ApiError(
                            "Validation.DisbursedAmount",
                            "Disbursed amount must be greater than zero when no carried-forward balance is available.",
                            ErrorType.Validation));

                    var custody = new VehicleWeeklyCustody
                    {
                        VehicleId = lockedVehicle.Id,
                        ResponsiblePersonType = lockedRespType,
                        ResponsiblePersonId = lockedRespId,
                        InitialAssignmentId = lockedAssign.Id,
                        WeekStartDate = request.WeekStartDate,
                        WeekEndDate = request.WeekStartDate,
                        CarriedForwardFromPreviousWeek = carriedForward,
                        CarriedForwardFromCustodyId = prevCustody?.Id,
                        DisbursedAmount = disbursedAmount,
                        TotalAvailableFunds = totalAvailable,
                        TotalApprovedExpenses = 0m,
                        BalanceDifference = 0m,
                        CustodySupplementAmount = 0m,
                        ReturnedAmount = 0m,
                        CarriedForwardToNextWeekAmount = 0m,
                        Status = WeeklyCustodyStatus.Active,
                        DisbursedAtUtc = nowUtc,
                        DisbursedBy = actor,
                        Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim()
                    };

                    db.VehicleWeeklyCustodies.Add(custody);
                    await db.SaveChangesAsync(innerCt);

                    if (prevCustody is not null)
                    {
                        prevCustody.ConsumedByCustodyId = custody.Id;
                    }

                    if (disbursedAmount > 0m)
                    {
                        var disbursementDate = dateTime.ToBusinessDate(nowUtc, businessTz);
                        var postRes = await financialPostingService.PostAccountMovementAsync(new FinancialMovementRequest(
                            disbursementDate,
                            FinancialTransactionType.CustodyDisbursement,
                            FinancialTransactionDirection.Outflow,
                            PaymentAccountType.MainCashTreasury,
                            BankAccountId: null,
                            BankAccountNameFallback: null,
                            PaymentMethod: PaymentMethod.Cash,
                            Amount: disbursedAmount,
                            RelatedPartyType: lockedRespType == ResponsiblePersonType.SalesRepresentative ? "SalesRepresentative" : "Employee",
                            RelatedPartyId: lockedRespId,
                            RelatedPartyNameAr: lockedNameAr,
                            RelatedPartyNameEn: lockedNameEn,
                            ReferenceType: nameof(VehicleWeeklyCustody),
                            ReferenceId: custody.Id,
                            ReferenceNumber: $"CUST-{lockedVehicle.PlateNumber}-{custody.Id}-{disbursementDate:yyyyMMdd}",
                            IsReversal: false,
                            Notes: $"Vehicle custody disbursement for plate {lockedVehicle.PlateNumber} (Start: {request.WeekStartDate:yyyy-MM-dd})",
                            AccountLeg: 1,
                            RequireRegisteredActiveBank: false), innerCt);

                        if (postRes.IsFailure)
                            throw new TransactionAbortException(postRes.Error!);

                        await db.SaveChangesAsync(innerCt);
                        custody.DisbursementTransactionId = postRes.Value!.Id;
                    }

                    await db.SaveChangesAsync(innerCt);
                    createdCustody = custody;
                }, ct);
            }
            catch (TransactionAbortException ex)
            {
                return Result<VehicleWeeklyCustodyDto>.Failure(ex.Error);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result<VehicleWeeklyCustodyDto>.Failure("Concurrency.Conflict", "Vehicle custody state changed concurrently. Please reload and try again.", ErrorType.Conflict);
            }
            catch (DbUpdateException)
            {
                return Result<VehicleWeeklyCustodyDto>.Failure(
                    "VehicleCustody.Conflict",
                    "Cannot disburse custody due to an existing active custody or concurrent carry-forward claim. Please reload and try again.",
                    ErrorType.Conflict);
            }

            await auditLogger.LogAsync("Disburse", nameof(VehicleWeeklyCustody), createdCustody!.Id.ToString(), null,
                new { PlateNumber = plateSnapshot, createdCustody.InitialAssignmentId, createdCustody.WeekStartDate, createdCustody.DisbursedAtUtc, createdCustody.DisbursedAmount, createdCustody.CarriedForwardFromPreviousWeek, createdCustody.CarriedForwardFromCustodyId, createdCustody.TotalAvailableFunds }, ct);

            return await GetByIdAsync(createdCustody.Id, ct);
        }, ct);
    }

    private Task<List<VehicleExpense>> QueryEligibleExpensesForCustodyAsync(
        VehicleWeeklyCustody custody,
        bool track,
        string businessTimeZoneId,
        CancellationToken ct) =>
        VehicleCustodyEligibility.GetEligibleExpensesForCustodyAsync(db, custody, track, businessTimeZoneId, ct);

    public Task<Result<VehicleWeeklyCustodyDto>> SettleWeeklyCustodyAsync(SettleWeeklyCustodyRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleWeeklyCustodyDto>(Permissions.Vehicles.Approve) is { } authError)
            return Task.FromResult(authError);

        return settleValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var custodyCheck = await db.VehicleWeeklyCustodies
                .AsNoTracking()
                .Include(c => c.Vehicle)
                .FirstOrDefaultAsync(c => c.Id == request.WeeklyCustodyId, ct);

            if (custodyCheck is null)
                return Result<VehicleWeeklyCustodyDto>.Failure("VehicleWeeklyCustody.NotFound", "Custody record not found.", ErrorType.NotFound);

            if (custodyCheck.Status != WeeklyCustodyStatus.Active)
                return Result<VehicleWeeklyCustodyDto>.Failure("VehicleWeeklyCustody.NotActive", $"Custody is {custodyCheck.Status} and cannot be settled.", ErrorType.Validation);

            // Fetch responsible person names
            string? respNameAr = null;
            string? respNameEn = null;
            if (custodyCheck.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative)
            {
                var rep = await db.SalesRepresentatives.AsNoTracking().FirstOrDefaultAsync(r => r.Id == custodyCheck.ResponsiblePersonId, ct);
                respNameAr = rep?.NameAr;
                respNameEn = rep?.NameEn;
            }
            else
            {
                var emp = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == custodyCheck.ResponsiblePersonId, ct);
                respNameAr = emp?.NameAr;
                respNameEn = emp?.NameEn;
            }

            var settledAtUtc = dateTime.UtcNow;
            var businessTz = await GetBusinessTimeZoneIdAsync(ct);
            var settlementDate = dateTime.ToBusinessDate(settledAtUtc, businessTz);
            var actor = currentUser.Username ?? "System";
            decimal snapshotApprovedExpenses = 0m;
            decimal snapshotDifference = 0m;
            decimal snapshotSupplement = 0m;
            decimal snapshotReturned = 0m;
            decimal snapshotCarryForward = 0m;

            try
            {
                await db.ExecuteInTransactionAsync(async innerCt =>
                {
                    await db.AcquireVehicleLockAsync(custodyCheck.VehicleId, innerCt);

                    var custody = await db.VehicleWeeklyCustodies
                        .Include(c => c.Vehicle)
                        .FirstOrDefaultAsync(c => c.Id == request.WeeklyCustodyId, innerCt);

                    if (custody is null)
                        throw new TransactionAbortException(new ApiError("VehicleWeeklyCustody.NotFound", "Custody record not found.", ErrorType.NotFound));

                    if (custody.Status != WeeklyCustodyStatus.Active)
                        throw new TransactionAbortException(new ApiError("VehicleWeeklyCustody.NotActive", $"Custody is {custody.Status} and cannot be settled.", ErrorType.Validation));

                    db.SetOriginalRowVersion(custody, request.RowVersion);

                    // Gather all eligible approved expenses across the custody assignment chain
                    var expenses = await QueryEligibleExpensesForCustodyAsync(custody, track: true, businessTz, innerCt);

                    var totalApprovedExpenses = decimal.Round(expenses.Sum(e => e.Amount), 4, MidpointRounding.AwayFromZero);
                    var difference = decimal.Round(custody.TotalAvailableFunds - totalApprovedExpenses, 4, MidpointRounding.AwayFromZero);

                    custody.TotalApprovedExpenses = totalApprovedExpenses;
                    custody.BalanceDifference = difference;
                    custody.WeekEndDate = settlementDate;

                    if (difference < 0m)
                    {
                        var supplementAmount = Math.Abs(difference);
                        custody.CustodySupplementAmount = supplementAmount;
                        custody.ReturnedAmount = 0m;
                        custody.CarriedForwardToNextWeekAmount = 0m;

                        var nextLeg = await db.FinancialTransactions.CountAsync(t =>
                            t.ReferenceType == nameof(VehicleWeeklyCustody) &&
                            t.ReferenceId == custody.Id &&
                            t.TransactionType == FinancialTransactionType.CustodySupplement &&
                            !t.IsReversal, innerCt) + 1;

                        var postRes = await financialPostingService.PostAccountMovementAsync(new FinancialMovementRequest(
                            settlementDate,
                            FinancialTransactionType.CustodySupplement,
                            FinancialTransactionDirection.Outflow,
                            PaymentAccountType.MainCashTreasury,
                            BankAccountId: null,
                            BankAccountNameFallback: null,
                            PaymentMethod: PaymentMethod.Cash,
                            Amount: supplementAmount,
                            RelatedPartyType: custody.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative ? "SalesRepresentative" : "Employee",
                            RelatedPartyId: custody.ResponsiblePersonId,
                            RelatedPartyNameAr: respNameAr,
                            RelatedPartyNameEn: respNameEn,
                            ReferenceType: nameof(VehicleWeeklyCustody),
                            ReferenceId: custody.Id,
                            ReferenceNumber: $"SUPP-{custody.Vehicle.PlateNumber}-{custody.Id}-{settlementDate:yyyyMMdd}",
                            IsReversal: false,
                            Notes: $"Custody supplement payment for excess expenses on vehicle {custody.Vehicle.PlateNumber} (Start: {custody.WeekStartDate:yyyy-MM-dd}, Settled: {settlementDate:yyyy-MM-dd})",
                            AccountLeg: nextLeg,
                            RequireRegisteredActiveBank: false), innerCt);

                        if (postRes.IsFailure)
                            throw new TransactionAbortException(postRes.Error!);

                        await db.SaveChangesAsync(innerCt);
                        custody.SupplementTransactionId = postRes.Value!.Id;
                    }
                    else if (difference > 0m)
                    {
                        if (request.Action == CustodySettlementAction.ReturnToTreasury)
                        {
                            custody.ReturnedAmount = difference;
                            custody.CarriedForwardToNextWeekAmount = 0m;
                            custody.CustodySupplementAmount = 0m;

                            var nextLeg = await db.FinancialTransactions.CountAsync(t =>
                                t.ReferenceType == nameof(VehicleWeeklyCustody) &&
                                t.ReferenceId == custody.Id &&
                                t.TransactionType == FinancialTransactionType.CustodyReturn &&
                                !t.IsReversal, innerCt) + 1;

                            var postRes = await financialPostingService.PostAccountMovementAsync(new FinancialMovementRequest(
                                settlementDate,
                                FinancialTransactionType.CustodyReturn,
                                FinancialTransactionDirection.Inflow,
                                PaymentAccountType.MainCashTreasury,
                                BankAccountId: null,
                                BankAccountNameFallback: null,
                                PaymentMethod: PaymentMethod.Cash,
                                Amount: difference,
                                RelatedPartyType: custody.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative ? "SalesRepresentative" : "Employee",
                                RelatedPartyId: custody.ResponsiblePersonId,
                                RelatedPartyNameAr: respNameAr,
                                RelatedPartyNameEn: respNameEn,
                                ReferenceType: nameof(VehicleWeeklyCustody),
                                ReferenceId: custody.Id,
                                ReferenceNumber: $"RET-{custody.Vehicle.PlateNumber}-{custody.Id}-{settlementDate:yyyyMMdd}",
                                IsReversal: false,
                                Notes: $"Custody remaining balance return from vehicle {custody.Vehicle.PlateNumber} (Start: {custody.WeekStartDate:yyyy-MM-dd}, Settled: {settlementDate:yyyy-MM-dd})",
                                AccountLeg: nextLeg,
                                RequireRegisteredActiveBank: false), innerCt);

                            if (postRes.IsFailure)
                                throw new TransactionAbortException(postRes.Error!);

                            await db.SaveChangesAsync(innerCt);
                            custody.ReturnTransactionId = postRes.Value!.Id;
                        }
                        else
                        {
                            custody.CarriedForwardToNextWeekAmount = difference;
                            custody.ReturnedAmount = 0m;
                            custody.CustodySupplementAmount = 0m;
                        }
                    }
                    else
                    {
                        custody.CustodySupplementAmount = 0m;
                        custody.ReturnedAmount = 0m;
                        custody.CarriedForwardToNextWeekAmount = 0m;
                    }

                    foreach (var expense in expenses)
                    {
                        expense.WeeklyCustodyId = custody.Id;
                    }

                    custody.Status = WeeklyCustodyStatus.Settled;
                    custody.SettledAtUtc = settledAtUtc;
                    custody.SettledBy = actor;
                    if (!string.IsNullOrWhiteSpace(request.Notes))
                        custody.Notes = string.IsNullOrWhiteSpace(custody.Notes) ? request.Notes.Trim() : $"{custody.Notes} | {request.Notes.Trim()}";

                    await db.SaveChangesAsync(innerCt);

                    snapshotApprovedExpenses = custody.TotalApprovedExpenses;
                    snapshotDifference = custody.BalanceDifference;
                    snapshotSupplement = custody.CustodySupplementAmount;
                    snapshotReturned = custody.ReturnedAmount;
                    snapshotCarryForward = custody.CarriedForwardToNextWeekAmount;
                }, ct);
            }
            catch (TransactionAbortException ex)
            {
                return Result<VehicleWeeklyCustodyDto>.Failure(ex.Error);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result<VehicleWeeklyCustodyDto>.Failure("Concurrency.Conflict", "Custody record was modified concurrently. Please reload and try again.", ErrorType.Conflict);
            }

            await auditLogger.LogAsync("Settle", nameof(VehicleWeeklyCustody), request.WeeklyCustodyId.ToString(), null,
                new { custodyCheck.Vehicle.PlateNumber, SettlementDate = settlementDate, TotalApprovedExpenses = snapshotApprovedExpenses, BalanceDifference = snapshotDifference, CustodySupplementAmount = snapshotSupplement, ReturnedAmount = snapshotReturned, CarriedForwardToNextWeekAmount = snapshotCarryForward }, ct);

            return await GetByIdAsync(request.WeeklyCustodyId, ct);
        }, ct);
    }

    public Task<Result<VehicleWeeklyCustodyDto>> CancelWeeklyCustodySettlementAsync(CancelWeeklyCustodySettlementRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleWeeklyCustodyDto>(Permissions.Vehicles.Cancel) is { } authError)
            return Task.FromResult(authError);

        return cancelValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var custodyCheck = await db.VehicleWeeklyCustodies
                .AsNoTracking()
                .Include(c => c.Vehicle)
                .FirstOrDefaultAsync(c => c.Id == request.WeeklyCustodyId, ct);

            if (custodyCheck is null)
                return Result<VehicleWeeklyCustodyDto>.Failure("VehicleWeeklyCustody.NotFound", "Custody record not found.", ErrorType.NotFound);

            if (custodyCheck.Status != WeeklyCustodyStatus.Settled)
                return Result<VehicleWeeklyCustodyDto>.Failure("VehicleWeeklyCustody.NotSettled", $"Custody is {custodyCheck.Status} and cannot have its settlement cancelled.", ErrorType.Validation);

            if (custodyCheck.CarriedForwardToNextWeekAmount > 0m)
            {
                var nextConsumed = custodyCheck.ConsumedByCustodyId.HasValue ||
                    await db.VehicleWeeklyCustodies.AnyAsync(c =>
                        c.CarriedForwardFromCustodyId == custodyCheck.Id &&
                        c.Status != WeeklyCustodyStatus.Cancelled, ct);

                if (nextConsumed)
                    return Result<VehicleWeeklyCustodyDto>.Failure(
                        "VehicleWeeklyCustody.CarryForwardAlreadyUsed",
                        "Cannot cancel settlement because the carried forward balance was already consumed in a subsequent custody.",
                        ErrorType.BusinessRule);
            }

            var conflictingActive = await db.VehicleWeeklyCustodies
                .AsNoTracking()
                .AnyAsync(c => c.Id != custodyCheck.Id &&
                               c.Status == WeeklyCustodyStatus.Active &&
                               (c.VehicleId == custodyCheck.VehicleId ||
                                (c.ResponsiblePersonType == custodyCheck.ResponsiblePersonType && c.ResponsiblePersonId == custodyCheck.ResponsiblePersonId)), ct);

            if (conflictingActive)
                return Result<VehicleWeeklyCustodyDto>.Failure(
                    "VehicleCustody.ActiveCustodyConflict",
                    "Cannot reopen this custody because another active unsettled custody currently exists for the vehicle or responsible person.",
                    ErrorType.Conflict);

            var businessTz = await GetBusinessTimeZoneIdAsync(ct);

            try
            {
                await db.ExecuteInTransactionAsync(async innerCt =>
                {
                    await db.AcquireVehicleLockAsync(custodyCheck.VehicleId, innerCt);

                    var custody = await db.VehicleWeeklyCustodies
                        .Include(c => c.Vehicle)
                        .FirstOrDefaultAsync(c => c.Id == request.WeeklyCustodyId, innerCt);

                    if (custody is null)
                        throw new TransactionAbortException(new ApiError("VehicleWeeklyCustody.NotFound", "Custody record not found.", ErrorType.NotFound));

                    if (custody.Status != WeeklyCustodyStatus.Settled)
                        throw new TransactionAbortException(new ApiError("VehicleWeeklyCustody.NotSettled", $"Custody is {custody.Status} and cannot have its settlement cancelled.", ErrorType.Validation));

                    db.SetOriginalRowVersion(custody, request.RowVersion);

                    var origSettlementDate = custody.SettledAtUtc.HasValue
                        ? dateTime.ToBusinessDate(custody.SettledAtUtc.Value, businessTz)
                        : custody.WeekEndDate;

                    // Reversals of financial movements using original settlement date
                    if (custody.SupplementTransactionId.HasValue && custody.CustodySupplementAmount > 0m)
                    {
                        var nextLeg = await db.FinancialTransactions.CountAsync(t =>
                            t.ReferenceType == nameof(VehicleWeeklyCustody) &&
                            t.ReferenceId == custody.Id &&
                            t.TransactionType == FinancialTransactionType.CustodySupplement &&
                            t.IsReversal, innerCt) + 1;

                        var revRes = await financialPostingService.PostAccountMovementAsync(new FinancialMovementRequest(
                            origSettlementDate,
                            FinancialTransactionType.CustodySupplement,
                            FinancialTransactionDirection.Inflow,
                            PaymentAccountType.MainCashTreasury,
                            BankAccountId: null,
                            BankAccountNameFallback: null,
                            PaymentMethod: PaymentMethod.Cash,
                            Amount: custody.CustodySupplementAmount,
                            RelatedPartyType: custody.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative ? "SalesRepresentative" : "Employee",
                            RelatedPartyId: custody.ResponsiblePersonId,
                            RelatedPartyNameAr: null,
                            RelatedPartyNameEn: null,
                            ReferenceType: nameof(VehicleWeeklyCustody),
                            ReferenceId: custody.Id,
                            ReferenceNumber: $"REV-SUPP-{custody.Vehicle.PlateNumber}-{custody.Id}-{origSettlementDate:yyyyMMdd}",
                            IsReversal: true,
                            Notes: $"Reversal of custody supplement due to settlement cancellation: {request.Reason.Trim()}",
                            AccountLeg: nextLeg,
                            RequireRegisteredActiveBank: false), innerCt);

                        if (revRes.IsFailure)
                            throw new TransactionAbortException(revRes.Error!);
                    }

                    if (custody.ReturnTransactionId.HasValue && custody.ReturnedAmount > 0m)
                    {
                        var nextLeg = await db.FinancialTransactions.CountAsync(t =>
                            t.ReferenceType == nameof(VehicleWeeklyCustody) &&
                            t.ReferenceId == custody.Id &&
                            t.TransactionType == FinancialTransactionType.CustodyReturn &&
                            t.IsReversal, innerCt) + 1;

                        var revRes = await financialPostingService.PostAccountMovementAsync(new FinancialMovementRequest(
                            origSettlementDate,
                            FinancialTransactionType.CustodyReturn,
                            FinancialTransactionDirection.Outflow,
                            PaymentAccountType.MainCashTreasury,
                            BankAccountId: null,
                            BankAccountNameFallback: null,
                            PaymentMethod: PaymentMethod.Cash,
                            Amount: custody.ReturnedAmount,
                            RelatedPartyType: custody.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative ? "SalesRepresentative" : "Employee",
                            RelatedPartyId: custody.ResponsiblePersonId,
                            RelatedPartyNameAr: null,
                            RelatedPartyNameEn: null,
                            ReferenceType: nameof(VehicleWeeklyCustody),
                            ReferenceId: custody.Id,
                            ReferenceNumber: $"REV-RET-{custody.Vehicle.PlateNumber}-{custody.Id}-{origSettlementDate:yyyyMMdd}",
                            IsReversal: true,
                            Notes: $"Reversal of custody return due to settlement cancellation: {request.Reason.Trim()}",
                            AccountLeg: nextLeg,
                            RequireRegisteredActiveBank: false), innerCt);

                        if (revRes.IsFailure)
                            throw new TransactionAbortException(revRes.Error!);
                    }

                    // Unlock expenses (keep them approved!)
                    var expenses = await db.VehicleExpenses
                        .Where(e => e.WeeklyCustodyId == custody.Id)
                        .ToListAsync(innerCt);

                    foreach (var expense in expenses)
                    {
                        expense.WeeklyCustodyId = null;
                    }

                    // Reset custody to active
                    custody.Status = WeeklyCustodyStatus.Active;
                    custody.WeekEndDate = custody.WeekStartDate;
                    custody.SettledAtUtc = null;
                    custody.SettledBy = null;
                    custody.SupplementTransactionId = null;
                    custody.ReturnTransactionId = null;
                    custody.CustodySupplementAmount = 0m;
                    custody.ReturnedAmount = 0m;
                    custody.CarriedForwardToNextWeekAmount = 0m;
                    custody.TotalApprovedExpenses = 0m;
                    custody.BalanceDifference = 0m;
                    custody.CancelledAtUtc = dateTime.UtcNow;
                    custody.CancelledBy = currentUser.Username ?? "System";
                    custody.CancellationReason = request.Reason.Trim();

                    await db.SaveChangesAsync(innerCt);
                }, ct);
            }
            catch (TransactionAbortException ex)
            {
                return Result<VehicleWeeklyCustodyDto>.Failure(ex.Error);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result<VehicleWeeklyCustodyDto>.Failure("Concurrency.Conflict", "Custody record was modified concurrently. Please reload and try again.", ErrorType.Conflict);
            }
            catch (DbUpdateException)
            {
                return Result<VehicleWeeklyCustodyDto>.Failure("VehicleCustody.Conflict", "Cannot reopen this custody because another active custody exists.", ErrorType.Conflict);
            }

            await auditLogger.LogAsync("CancelSettlement", nameof(VehicleWeeklyCustody), request.WeeklyCustodyId.ToString(), null,
                new { custodyCheck.Vehicle.PlateNumber, request.Reason }, ct);

            return await GetByIdAsync(request.WeeklyCustodyId, ct);
        }, ct);
    }

    public Task<Result<VehicleWeeklyCustodyDto>> HandoverOpenCustodyAsync(HandoverCustodyRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehicleWeeklyCustodyDto>(Permissions.Vehicles.Approve) is { } authError)
            return Task.FromResult(authError);

        return handoverValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var custodyCheck = await db.VehicleWeeklyCustodies
                .AsNoTracking()
                .Include(c => c.Vehicle)
                .FirstOrDefaultAsync(c => c.Id == request.WeeklyCustodyId, ct);

            if (custodyCheck is null)
                return Result<VehicleWeeklyCustodyDto>.Failure("VehicleWeeklyCustody.NotFound", "Custody record not found.", ErrorType.NotFound);

            if (custodyCheck.Status != WeeklyCustodyStatus.Active)
                return Result<VehicleWeeklyCustodyDto>.Failure("VehicleWeeklyCustody.NotActive", $"Only Active custodies can be handed over (current status: {custodyCheck.Status}).", ErrorType.Validation);

            if (custodyCheck.ResponsiblePersonType == request.NewResponsiblePersonType &&
                custodyCheck.ResponsiblePersonId == request.NewResponsiblePersonId)
            {
                return Result<VehicleWeeklyCustodyDto>.Failure(
                    "VehicleCustody.SameResponsiblePerson",
                    "The new responsible person must be different from the current custody holder.",
                    ErrorType.Validation);
            }

            // Validate new responsible person exists and is active
            string? newNameAr = null;
            string? newNameEn = null;
            if (request.NewResponsiblePersonType == ResponsiblePersonType.SalesRepresentative)
            {
                var rep = await db.SalesRepresentatives.AsNoTracking().FirstOrDefaultAsync(r => r.Id == request.NewResponsiblePersonId, ct);
                if (rep is null)
                    return Result<VehicleWeeklyCustodyDto>.Failure("SalesRepresentative.NotFound", "Sales representative not found.", ErrorType.NotFound);
                if (!rep.IsActive)
                    return Result<VehicleWeeklyCustodyDto>.Failure("SalesRepresentative.Inactive", "Sales representative is inactive.", ErrorType.BusinessRule);
                newNameAr = rep.NameAr;
                newNameEn = rep.NameEn;
            }
            else
            {
                var emp = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == request.NewResponsiblePersonId, ct);
                if (emp is null)
                    return Result<VehicleWeeklyCustodyDto>.Failure("Employee.NotFound", "Employee not found.", ErrorType.NotFound);
                if (!emp.IsActive)
                    return Result<VehicleWeeklyCustodyDto>.Failure("Employee.Inactive", "Employee is inactive.", ErrorType.BusinessRule);
                newNameAr = emp.NameAr;
                newNameEn = emp.NameEn;
            }

            // Enforce: New responsible person must not already hold another Active custody
            var activeForTargetPerson = await db.VehicleWeeklyCustodies
                .AsNoTracking()
                .AnyAsync(c => c.Id != request.WeeklyCustodyId &&
                               c.ResponsiblePersonType == request.NewResponsiblePersonType &&
                               c.ResponsiblePersonId == request.NewResponsiblePersonId &&
                               c.Status == WeeklyCustodyStatus.Active, ct);

            if (activeForTargetPerson)
                return Result<VehicleWeeklyCustodyDto>.Failure(
                    "VehicleCustody.ActivePersonExists",
                    "The target responsible person already has another active unsettled custody.",
                    ErrorType.Conflict);

            var nowUtc = dateTime.UtcNow;
            var businessTz = await GetBusinessTimeZoneIdAsync(ct);
            var actor = currentUser.Username ?? "System";
            ResponsiblePersonType prevTypeSnapshot = custodyCheck.ResponsiblePersonType;
            int prevIdSnapshot = custodyCheck.ResponsiblePersonId;
            decimal balanceAtHandoverSnapshot = 0m;

            try
            {
                await db.ExecuteInTransactionAsync(async innerCt =>
                {
                    // Vehicle-first lock order prevents deadlocks with AssignVehicleAsync / EndAssignmentAsync / DisburseWeeklyCustodyAsync
                    await db.AcquireVehicleLockAsync(custodyCheck.VehicleId, innerCt);

                    var custody = await db.VehicleWeeklyCustodies
                        .Include(c => c.Vehicle)
                        .FirstOrDefaultAsync(c => c.Id == request.WeeklyCustodyId, innerCt);

                    if (custody is null)
                        throw new TransactionAbortException(new ApiError("VehicleWeeklyCustody.NotFound", "Custody record not found.", ErrorType.NotFound));

                    if (custody.Status != WeeklyCustodyStatus.Active)
                        throw new TransactionAbortException(new ApiError("VehicleWeeklyCustody.NotActive", $"Only Active custodies can be handed over (current status: {custody.Status}).", ErrorType.Validation));

                    if (custody.ResponsiblePersonType == request.NewResponsiblePersonType &&
                        custody.ResponsiblePersonId == request.NewResponsiblePersonId)
                    {
                        throw new TransactionAbortException(new ApiError("VehicleCustody.SameResponsiblePerson", "The new responsible person must be different from the current custody holder.", ErrorType.Validation));
                    }

                    db.SetOriginalRowVersion(custody, request.RowVersion);

                    // Re-check active custody uniqueness inside transaction
                    var conflictPerson = await db.VehicleWeeklyCustodies.AnyAsync(c =>
                        c.Id != custody.Id &&
                        c.ResponsiblePersonType == request.NewResponsiblePersonType &&
                        c.ResponsiblePersonId == request.NewResponsiblePersonId &&
                        c.Status == WeeklyCustodyStatus.Active, innerCt);

                    if (conflictPerson)
                        throw new TransactionAbortException(new ApiError("VehicleCustody.ActivePersonExists", "The target responsible person already has another active unsettled custody.", ErrorType.Conflict));

                    // Calculate balance snapshot BEFORE mutating holder
                    var eligibleBeforeHandover = await QueryEligibleExpensesForCustodyAsync(custody, track: false, businessTz, innerCt);
                    var approvedBefore = decimal.Round(eligibleBeforeHandover.Sum(e => e.Amount), 4, MidpointRounding.AwayFromZero);
                    balanceAtHandoverSnapshot = decimal.Round(custody.TotalAvailableFunds - approvedBefore, 4, MidpointRounding.AwayFromZero);

                    prevTypeSnapshot = custody.ResponsiblePersonType;
                    prevIdSnapshot = custody.ResponsiblePersonId;

                    // Transfer same open custody record responsibility (checks RowVersion & UX_VehicleWeeklyCustodies_ActivePerson immediately)
                    custody.ResponsiblePersonType = request.NewResponsiblePersonType;
                    custody.ResponsiblePersonId = request.NewResponsiblePersonId;
                    await db.SaveChangesAsync(innerCt);

                    var vehicle = await db.Vehicles
                        .Include(v => v.CurrentAssignment)
                        .FirstOrDefaultAsync(v => v.Id == custody.VehicleId, innerCt);

                    if (vehicle is null)
                        throw new TransactionAbortException(new ApiError("Vehicle.NotFound", "Vehicle not found.", ErrorType.NotFound));

                    if (vehicle.Status != VehicleStatus.Active)
                        throw new TransactionAbortException(new ApiError("Vehicle.NotActive", $"Cannot hand over custody on inactive vehicle '{vehicle.PlateNumber}'.", ErrorType.BusinessRule));

                    int? prevAssignmentId = null;
                    var activeAssignments = await db.VehicleAssignments
                        .Where(a => a.VehicleId == vehicle.Id && a.IsActive)
                        .ToListAsync(innerCt);

                    if (activeAssignments.Count > 0)
                    {
                        foreach (var prev in activeAssignments)
                        {
                            prev.IsActive = false;
                            prev.AssignmentEndDate = request.HandoverDate;
                            prev.OdometerAtReturn = request.OdometerAtHandover;
                            prev.VehicleConditionAtReturn = "Reassigned via explicit open custody handover";
                        }

                        prevAssignmentId = vehicle.CurrentAssignmentId ?? activeAssignments[0].Id;
                        await db.SaveChangesAsync(innerCt);
                    }

                    var newAssignment = new VehicleAssignment
                    {
                        VehicleId = vehicle.Id,
                        ResponsiblePersonType = request.NewResponsiblePersonType,
                        SalesRepresentativeId = request.NewResponsiblePersonType == ResponsiblePersonType.SalesRepresentative ? request.NewResponsiblePersonId : null,
                        EmployeeId = request.NewResponsiblePersonType == ResponsiblePersonType.Employee ? request.NewResponsiblePersonId : null,
                        AssignmentStartDate = request.HandoverDate,
                        OdometerAtHandover = request.OdometerAtHandover,
                        VehicleConditionAtHandover = string.IsNullOrWhiteSpace(request.VehicleConditionAtHandover) ? null : request.VehicleConditionAtHandover.Trim(),
                        IsActive = true,
                        Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim()
                    };

                    db.VehicleAssignments.Add(newAssignment);
                    vehicle.CurrentAssignment = newAssignment;
                    vehicle.CurrentOdometerReading = Math.Max(vehicle.CurrentOdometerReading, request.OdometerAtHandover);

                    db.VehicleOdometerLogs.Add(new VehicleOdometerLog
                    {
                        VehicleId = vehicle.Id,
                        ReadingDate = request.HandoverDate,
                        Reading = request.OdometerAtHandover,
                        ReadingSource = OdometerReadingSource.Handover,
                        ReferenceType = nameof(VehicleWeeklyCustody),
                        ReferenceId = custody.Id,
                        Notes = $"Custody handover #{custody.Id} to {newNameEn} ({newNameAr})"
                    });

                    await db.SaveChangesAsync(innerCt);

                    vehicle.CurrentAssignmentId = newAssignment.Id;
                    db.VehicleCustodyHandovers.Add(new VehicleCustodyHandover
                    {
                        CustodyId = custody.Id,
                        VehicleId = vehicle.Id,
                        PreviousResponsiblePersonType = prevTypeSnapshot,
                        PreviousResponsiblePersonId = prevIdSnapshot,
                        NewResponsiblePersonType = request.NewResponsiblePersonType,
                        NewResponsiblePersonId = request.NewResponsiblePersonId,
                        HandoverDate = request.HandoverDate,
                        HandedOverAtUtc = nowUtc,
                        HandedOverBy = actor,
                        PreviousAssignmentId = prevAssignmentId,
                        NewAssignmentId = newAssignment.Id,
                        BalanceAtHandover = balanceAtHandoverSnapshot,
                        Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim()
                    });

                    await db.SaveChangesAsync(innerCt);
                }, ct);
            }
            catch (TransactionAbortException ex)
            {
                return Result<VehicleWeeklyCustodyDto>.Failure(ex.Error);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result<VehicleWeeklyCustodyDto>.Failure("Concurrency.Conflict", "Custody or vehicle assignment was modified concurrently. Please reload and try again.", ErrorType.Conflict);
            }
            catch (DbUpdateException)
            {
                return Result<VehicleWeeklyCustodyDto>.Failure(
                    "VehicleCustody.Conflict",
                    "Cannot hand over custody due to an active custody or assignment conflict on the target responsible person or vehicle.",
                    ErrorType.Conflict);
            }

            await auditLogger.LogAsync("Handover", nameof(VehicleWeeklyCustody), request.WeeklyCustodyId.ToString(),
                new { ResponsiblePersonType = prevTypeSnapshot, ResponsiblePersonId = prevIdSnapshot },
                new { custodyCheck.Vehicle.PlateNumber, request.NewResponsiblePersonType, request.NewResponsiblePersonId, request.HandoverDate, HandedOverAtUtc = nowUtc, BalanceAtHandover = balanceAtHandoverSnapshot },
                ct);

            return await GetByIdAsync(request.WeeklyCustodyId, ct);
        }, ct);
    }

    public async Task<Result<IReadOnlyList<VehicleCustodyHandoverDto>>> GetHandoversAsync(int custodyId, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<IReadOnlyList<VehicleCustodyHandoverDto>>(Permissions.Vehicles.View) is { } authError)
            return authError;

        var custodyExists = await db.VehicleWeeklyCustodies.AsNoTracking().AnyAsync(c => c.Id == custodyId, ct);
        if (!custodyExists)
            return Result<IReadOnlyList<VehicleCustodyHandoverDto>>.Failure("VehicleWeeklyCustody.NotFound", "Custody record not found.", ErrorType.NotFound);

        var rows = await db.VehicleCustodyHandovers
            .AsNoTracking()
            .Include(h => h.Vehicle)
            .Where(h => h.CustodyId == custodyId)
            .OrderBy(h => h.HandedOverAtUtc)
            .ThenBy(h => h.Id)
            .ToListAsync(ct);

        if (rows.Count == 0)
            return Result<IReadOnlyList<VehicleCustodyHandoverDto>>.Success(Array.Empty<VehicleCustodyHandoverDto>());

        var personKeys = rows
            .SelectMany(r => new[]
            {
                (r.PreviousResponsiblePersonType, r.PreviousResponsiblePersonId),
                (r.NewResponsiblePersonType, r.NewResponsiblePersonId)
            });
        var personLookup = await BuildPersonLookupAsync(personKeys, ct);

        var dtos = rows.Select(h =>
        {
            personLookup.TryGetValue((h.PreviousResponsiblePersonType, h.PreviousResponsiblePersonId), out var prevNames);
            personLookup.TryGetValue((h.NewResponsiblePersonType, h.NewResponsiblePersonId), out var newNames);
            return new VehicleCustodyHandoverDto(
                h.Id,
                h.CustodyId,
                h.VehicleId,
                h.Vehicle?.PlateNumber,
                h.PreviousResponsiblePersonType,
                h.PreviousResponsiblePersonId,
                prevNames.NameAr,
                prevNames.NameEn,
                h.NewResponsiblePersonType,
                h.NewResponsiblePersonId,
                newNames.NameAr,
                newNames.NameEn,
                h.HandoverDate,
                h.HandedOverAtUtc,
                h.HandedOverBy,
                h.PreviousAssignmentId,
                h.NewAssignmentId,
                h.BalanceAtHandover,
                h.Notes);
        }).ToList();

        return Result<IReadOnlyList<VehicleCustodyHandoverDto>>.Success(dtos);
    }

    public async Task<Result<WeeklyCustodyPreviewDto>> GetWeeklyCustodyPreviewAsync(int custodyId, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<WeeklyCustodyPreviewDto>(Permissions.Vehicles.View) is { } authError)
            return authError;

        var custody = await db.VehicleWeeklyCustodies
            .AsNoTracking()
            .Include(c => c.Vehicle)
            .FirstOrDefaultAsync(c => c.Id == custodyId, ct);

        if (custody is null)
            return Result<WeeklyCustodyPreviewDto>.Failure("VehicleWeeklyCustody.NotFound", "Custody record not found.", ErrorType.NotFound);

        var businessTz = await GetBusinessTimeZoneIdAsync(ct);
        var expenses = await QueryEligibleExpensesForCustodyAsync(custody, track: false, businessTz, ct);

        var totalApproved = decimal.Round(expenses.Sum(e => e.Amount), 4, MidpointRounding.AwayFromZero);
        var difference = decimal.Round(custody.TotalAvailableFunds - totalApproved, 4, MidpointRounding.AwayFromZero);

        var recommendedAction = difference < 0m
            ? CustodySettlementAction.CustodySupplement
            : (difference > 0m ? CustodySettlementAction.CarryForward : CustodySettlementAction.Balanced);

        string? respNameAr = null;
        string? respNameEn = null;
        if (custody.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative)
        {
            var rep = await db.SalesRepresentatives.AsNoTracking().FirstOrDefaultAsync(r => r.Id == custody.ResponsiblePersonId, ct);
            respNameAr = rep?.NameAr;
            respNameEn = rep?.NameEn;
        }
        else
        {
            var emp = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == custody.ResponsiblePersonId, ct);
            respNameAr = emp?.NameAr;
            respNameEn = emp?.NameEn;
        }

        var preview = new WeeklyCustodyPreviewDto(
            custody.VehicleId,
            custody.Vehicle.PlateNumber,
            custody.ResponsiblePersonType,
            custody.ResponsiblePersonId,
            respNameAr,
            respNameEn,
            custody.WeekStartDate,
            custody.Status == WeeklyCustodyStatus.Settled ? custody.WeekEndDate : dateTime.ToBusinessDate(dateTime.UtcNow, businessTz),
            custody.CarriedForwardFromPreviousWeek,
            custody.DisbursedAmount,
            custody.TotalAvailableFunds,
            totalApproved,
            difference,
            expenses.Count,
            recommendedAction,
            custody.DisbursedAtUtc,
            custody.CarriedForwardFromCustodyId);

        return Result<WeeklyCustodyPreviewDto>.Success(preview);
    }

    private async Task<Dictionary<int, (decimal ApprovedExpenses, decimal RemainingBalance)>> BuildLiveActiveStatsLookupAsync(
        IReadOnlyList<VehicleWeeklyCustody> custodies,
        CancellationToken ct)
    {
        if (!custodies.Any(c => c.Status == WeeklyCustodyStatus.Active))
            return new Dictionary<int, (decimal, decimal)>();

        var businessTz = await GetBusinessTimeZoneIdAsync(ct);
        return await VehicleCustodyEligibility.ComputeActiveStatsLookupAsync(db, custodies, businessTz, ct);
    }

    private async Task<Dictionary<int, int>> BuildHandoverCountLookupAsync(
        IEnumerable<int> custodyIds,
        CancellationToken ct)
    {
        var ids = custodyIds.Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<int, int>();

        return await db.VehicleCustodyHandovers
            .AsNoTracking()
            .Where(h => ids.Contains(h.CustodyId))
            .GroupBy(h => h.CustodyId)
            .Select(g => new { CustodyId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CustodyId, x => x.Count, ct);
    }

    private async Task<Dictionary<(ResponsiblePersonType, int), (string NameAr, string NameEn)>> BuildPersonLookupAsync(
        IEnumerable<(ResponsiblePersonType PersonType, int PersonId)> people,
        CancellationToken ct)
    {
        var lookup = new Dictionary<(ResponsiblePersonType, int), (string NameAr, string NameEn)>();
        var list = people.Distinct().ToList();

        var repIds = list
            .Where(p => p.PersonType == ResponsiblePersonType.SalesRepresentative && p.PersonId > 0)
            .Select(p => p.PersonId)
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

        var empIds = list
            .Where(p => p.PersonType == ResponsiblePersonType.Employee && p.PersonId > 0)
            .Select(p => p.PersonId)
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

    private static VehicleWeeklyCustodyDto MapToDto(
        VehicleWeeklyCustody c,
        IReadOnlyDictionary<(ResponsiblePersonType, int), (string NameAr, string NameEn)> personLookup,
        IReadOnlyDictionary<int, (decimal ApprovedExpenses, decimal RemainingBalance)> liveStatsLookup,
        IReadOnlyDictionary<int, int> handoverCountLookup)
    {
        string? nameAr = null;
        string? nameEn = null;
        if (personLookup.TryGetValue((c.ResponsiblePersonType, c.ResponsiblePersonId), out var names))
        {
            nameAr = names.NameAr;
            nameEn = names.NameEn;
        }

        decimal liveApproved = c.TotalApprovedExpenses;
        decimal liveRemaining = c.BalanceDifference;
        if (c.Status == WeeklyCustodyStatus.Active && liveStatsLookup.TryGetValue(c.Id, out var stats))
        {
            liveApproved = stats.ApprovedExpenses;
            liveRemaining = stats.RemainingBalance;
        }

        handoverCountLookup.TryGetValue(c.Id, out var handoverCount);

        return new VehicleWeeklyCustodyDto(
            c.Id,
            c.VehicleId,
            c.Vehicle?.PlateNumber,
            c.ResponsiblePersonType,
            c.ResponsiblePersonId,
            nameAr,
            nameEn,
            c.WeekStartDate,
            c.WeekEndDate,
            c.CarriedForwardFromPreviousWeek,
            c.DisbursedAmount,
            c.TotalAvailableFunds,
            c.TotalApprovedExpenses,
            c.BalanceDifference,
            c.CustodySupplementAmount,
            c.ReturnedAmount,
            c.CarriedForwardToNextWeekAmount,
            c.Status,
            c.DisbursementTransactionId,
            c.SupplementTransactionId,
            c.ReturnTransactionId,
            c.DisbursedAtUtc,
            c.DisbursedBy,
            c.SettledAtUtc,
            c.SettledBy,
            c.Notes,
            c.RowVersion,
            c.CarriedForwardFromCustodyId,
            c.ConsumedByCustodyId,
            liveApproved,
            liveRemaining,
            handoverCount,
            c.InitialAssignmentId);
    }

    private sealed class TransactionAbortException(ApiError error) : Exception(error.Message)
    {
        public ApiError Error { get; } = error;
    }
}

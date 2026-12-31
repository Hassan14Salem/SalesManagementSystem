using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Domain.Entities.Settings;
using SalesSystem.Domain.Entities.Vehicles;

namespace SalesSystem.Application.Modules.Vehicles;

public readonly record struct CustodyOwnershipSegment(
    ResponsiblePersonType PersonType,
    int PersonId,
    DateTimeOffset FromUtc,
    DateTimeOffset? ToUtc);

/// <summary>
/// Canonical custody expense eligibility & remaining-balance calculator shared across
/// custody preview/settlement, vehicle details, vehicle KPIs, and financial closing warnings.
/// Primary mode matches the Custody Assignment Chain ({InitialAssignmentId} U {Handovers.NewAssignmentId});
/// legacy records without assignment links fall back cleanly to timestamp ownership segments.
/// </summary>
public static class VehicleCustodyEligibility
{
    public static DateOnly GetEligibilityStartDate(
        VehicleWeeklyCustody custody,
        string businessTimeZoneId = SystemSetting.DefaultBusinessTimeZoneId) =>
        BusinessTimeZoneResolver.ToBusinessDate(custody.DisbursedAtUtc, businessTimeZoneId);

    public static HashSet<int> BuildAssignmentChain(
        VehicleWeeklyCustody custody,
        IReadOnlyList<VehicleCustodyHandover> orderedHandovers)
    {
        var chain = new HashSet<int>();
        if (custody.InitialAssignmentId.HasValue && custody.InitialAssignmentId.Value > 0)
            chain.Add(custody.InitialAssignmentId.Value);

        for (var i = 0; i < orderedHandovers.Count; i++)
        {
            var h = orderedHandovers[i];
            if (h.PreviousAssignmentId.HasValue && h.PreviousAssignmentId.Value > 0)
                chain.Add(h.PreviousAssignmentId.Value);
            if (h.NewAssignmentId > 0)
                chain.Add(h.NewAssignmentId);
        }

        return chain;
    }

    public static IReadOnlyList<CustodyOwnershipSegment> BuildOwnershipSegments(
        VehicleWeeklyCustody custody,
        IReadOnlyList<VehicleCustodyHandover> orderedHandovers)
    {
        if (orderedHandovers.Count == 0)
        {
            return
            [
                new CustodyOwnershipSegment(
                    custody.ResponsiblePersonType,
                    custody.ResponsiblePersonId,
                    custody.DisbursedAtUtc,
                    null)
            ];
        }

        var segments = new List<CustodyOwnershipSegment>(orderedHandovers.Count + 1);

        var first = orderedHandovers[0];
        segments.Add(new CustodyOwnershipSegment(
            first.PreviousResponsiblePersonType,
            first.PreviousResponsiblePersonId,
            custody.DisbursedAtUtc,
            first.HandedOverAtUtc));

        for (var i = 0; i < orderedHandovers.Count - 1; i++)
        {
            var current = orderedHandovers[i];
            var next = orderedHandovers[i + 1];
            segments.Add(new CustodyOwnershipSegment(
                current.NewResponsiblePersonType,
                current.NewResponsiblePersonId,
                current.HandedOverAtUtc,
                next.HandedOverAtUtc));
        }

        var last = orderedHandovers[^1];
        segments.Add(new CustodyOwnershipSegment(
            custody.ResponsiblePersonType,
            custody.ResponsiblePersonId,
            last.HandedOverAtUtc,
            null));

        return segments;
    }

    public static bool IsExpenseEligible(
        int custodyVehicleId,
        int custodyId,
        int? custodyInitialAssignmentId,
        DateTimeOffset disbursedAtUtc,
        IReadOnlySet<int> assignmentChain,
        IReadOnlyDictionary<int, (ResponsiblePersonType PersonType, int PersonId)>? assignmentHolders,
        IReadOnlyList<CustodyOwnershipSegment> fallbackSegments,
        int expenseVehicleId,
        int? expenseAssignmentId,
        ResponsiblePersonType expensePersonType,
        int expensePersonId,
        DocumentStatus expenseStatus,
        DateTimeOffset expenseCreatedAtUtc,
        DateOnly expenseDate,
        int? expenseWeeklyCustodyId,
        string businessTimeZoneId = SystemSetting.DefaultBusinessTimeZoneId)
    {
        var disbursedBusinessDate = BusinessTimeZoneResolver.ToBusinessDate(disbursedAtUtc, businessTimeZoneId);

        if (expenseVehicleId != custodyVehicleId ||
            expenseStatus != DocumentStatus.Approved ||
            expenseCreatedAtUtc < disbursedAtUtc ||
            expenseDate < disbursedBusinessDate ||
            (expenseWeeklyCustodyId != null && expenseWeeklyCustodyId != custodyId))
        {
            return false;
        }

        // Primary canonical check: Assignment Chain when both custody & expense have explicit assignment links
        if (expenseAssignmentId.HasValue && custodyInitialAssignmentId.HasValue)
        {
            if (!assignmentChain.Contains(expenseAssignmentId.Value))
                return false;

            if (assignmentHolders is not null &&
                assignmentHolders.TryGetValue(expenseAssignmentId.Value, out var holder) &&
                (holder.PersonType != expensePersonType || holder.PersonId != expensePersonId))
            {
                return false;
            }

            return true;
        }

        // Backward-compatibility fallback for historical expenses created prior to AssignmentChain tracking
        for (var i = 0; i < fallbackSegments.Count; i++)
        {
            var seg = fallbackSegments[i];
            if (seg.PersonType == expensePersonType &&
                seg.PersonId == expensePersonId &&
                expenseCreatedAtUtc >= seg.FromUtc &&
                (seg.ToUtc == null || expenseCreatedAtUtc < seg.ToUtc.Value))
            {
                return true;
            }
        }

        return false;
    }

    public static async Task<List<VehicleExpense>> GetEligibleExpensesForCustodyAsync(
        IApplicationDbContext db,
        VehicleWeeklyCustody custody,
        bool track,
        string businessTimeZoneId,
        CancellationToken ct)
    {
        var disbursedBusinessDate = GetEligibilityStartDate(custody, businessTimeZoneId);
        var expQuery = track ? db.VehicleExpenses : db.VehicleExpenses.AsNoTracking();

        var candidates = await expQuery
            .Where(e =>
                e.VehicleId == custody.VehicleId &&
                e.Status == DocumentStatus.Approved &&
                e.CreatedAtUtc >= custody.DisbursedAtUtc &&
                e.ExpenseDate >= disbursedBusinessDate &&
                (e.WeeklyCustodyId == null || e.WeeklyCustodyId == custody.Id))
            .ToListAsync(ct);

        if (candidates.Count == 0)
            return candidates;

        var handovers = await db.VehicleCustodyHandovers
            .AsNoTracking()
            .Where(h => h.CustodyId == custody.Id)
            .OrderBy(h => h.HandedOverAtUtc)
            .ThenBy(h => h.Id)
            .ToListAsync(ct);

        var chain = BuildAssignmentChain(custody, handovers);
        var segments = BuildOwnershipSegments(custody, handovers);
        var assignmentHolders = await LoadAssignmentHoldersAsync(db, chain, ct);

        return candidates
            .Where(e => IsExpenseEligible(
                custody.VehicleId,
                custody.Id,
                custody.InitialAssignmentId,
                custody.DisbursedAtUtc,
                chain,
                assignmentHolders,
                segments,
                e.VehicleId,
                e.VehicleAssignmentId,
                e.ResponsiblePersonType,
                e.ResponsiblePersonId,
                e.Status,
                e.CreatedAtUtc,
                e.ExpenseDate,
                e.WeeklyCustodyId,
                businessTimeZoneId))
            .ToList();
    }

    public static async Task<Dictionary<int, (decimal ApprovedExpenses, decimal RemainingBalance)>> ComputeActiveStatsLookupAsync(
        IApplicationDbContext db,
        IReadOnlyList<VehicleWeeklyCustody> custodies,
        string businessTimeZoneId,
        CancellationToken ct)
    {
        var result = new Dictionary<int, (decimal ApprovedExpenses, decimal RemainingBalance)>();
        var active = custodies.Where(c => c.Status == WeeklyCustodyStatus.Active).ToList();
        if (active.Count == 0)
            return result;

        var vehicleIds = active.Select(c => c.VehicleId).Distinct().ToList();
        var activeIds = active.Select(c => c.Id).ToList();
        var minDisbursed = active.Min(c => c.DisbursedAtUtc);
        var minDisbursedDate = active.Min(c => GetEligibilityStartDate(c, businessTimeZoneId));

        var candidateExpenses = await db.VehicleExpenses
            .AsNoTracking()
            .Where(e => vehicleIds.Contains(e.VehicleId) &&
                        e.Status == DocumentStatus.Approved &&
                        e.CreatedAtUtc >= minDisbursed &&
                        e.ExpenseDate >= minDisbursedDate)
            .Select(e => new
            {
                e.VehicleId,
                e.VehicleAssignmentId,
                e.ResponsiblePersonType,
                e.ResponsiblePersonId,
                e.Status,
                e.CreatedAtUtc,
                e.ExpenseDate,
                e.WeeklyCustodyId,
                e.Amount
            })
            .ToListAsync(ct);

        var handovers = await db.VehicleCustodyHandovers
            .AsNoTracking()
            .Where(h => activeIds.Contains(h.CustodyId))
            .OrderBy(h => h.HandedOverAtUtc)
            .ThenBy(h => h.Id)
            .ToListAsync(ct);

        var handoversByCustody = handovers
            .GroupBy(h => h.CustodyId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<VehicleCustodyHandover>)g.ToList());

        var allAssignmentIds = new HashSet<int>();
        foreach (var c in active)
        {
            if (c.InitialAssignmentId.HasValue && c.InitialAssignmentId.Value > 0)
                allAssignmentIds.Add(c.InitialAssignmentId.Value);
        }
        foreach (var h in handovers)
        {
            if (h.PreviousAssignmentId.HasValue && h.PreviousAssignmentId.Value > 0)
                allAssignmentIds.Add(h.PreviousAssignmentId.Value);
            if (h.NewAssignmentId > 0)
                allAssignmentIds.Add(h.NewAssignmentId);
        }

        var assignmentHolders = await LoadAssignmentHoldersAsync(db, allAssignmentIds, ct);

        foreach (var c in active)
        {
            var custodyHandovers = handoversByCustody.TryGetValue(c.Id, out var hList)
                ? hList
                : Array.Empty<VehicleCustodyHandover>();
            var chain = BuildAssignmentChain(c, custodyHandovers);
            var segments = BuildOwnershipSegments(c, custodyHandovers);

            var approvedSum = decimal.Round(
                candidateExpenses
                    .Where(e => IsExpenseEligible(
                        c.VehicleId,
                        c.Id,
                        c.InitialAssignmentId,
                        c.DisbursedAtUtc,
                        chain,
                        assignmentHolders,
                        segments,
                        e.VehicleId,
                        e.VehicleAssignmentId,
                        e.ResponsiblePersonType,
                        e.ResponsiblePersonId,
                        e.Status,
                        e.CreatedAtUtc,
                        e.ExpenseDate,
                        e.WeeklyCustodyId,
                        businessTimeZoneId))
                    .Sum(e => e.Amount),
                4,
                MidpointRounding.AwayFromZero);

            result[c.Id] = (approvedSum, decimal.Round(c.TotalAvailableFunds - approvedSum, 4, MidpointRounding.AwayFromZero));
        }

        return result;
    }

    private static async Task<Dictionary<int, (ResponsiblePersonType PersonType, int PersonId)>> LoadAssignmentHoldersAsync(
        IApplicationDbContext db,
        IReadOnlySet<int> assignmentIds,
        CancellationToken ct)
    {
        if (assignmentIds.Count == 0)
            return new Dictionary<int, (ResponsiblePersonType, int)>();

        var rows = await db.VehicleAssignments
            .AsNoTracking()
            .Where(a => assignmentIds.Contains(a.Id))
            .Select(a => new
            {
                a.Id,
                a.ResponsiblePersonType,
                a.SalesRepresentativeId,
                a.EmployeeId
            })
            .ToListAsync(ct);

        var dict = new Dictionary<int, (ResponsiblePersonType, int)>(rows.Count);
        foreach (var r in rows)
        {
            var pid = r.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative
                ? (r.SalesRepresentativeId ?? 0)
                : (r.EmployeeId ?? 0);
            dict[r.Id] = (r.ResponsiblePersonType, pid);
        }
        return dict;
    }
}

function roundMoneyValue(value) {
    const rounded = Math.round((value + Number.EPSILON) * 10000) / 10000;
    return Object.is(rounded, -0) ? 0 : rounded;
}
/**
 * Resolves representative incentives amount for UI display.
 * Missing incentive records or vouchers evaluate strictly to 0 and do not depend on salary availability.
 */
export function resolveIncentivesAmount(rawAmount) {
    if (rawAmount == null)
        return 0;
    const parsed = Number(rawAmount);
    return Number.isFinite(parsed) ? roundMoneyValue(parsed) : 0;
}
function buildCompensationMetrics(rawSalary, isSalaryFlag, rawIncentives) {
    const parsedSalary = rawSalary == null ? NaN : Number(rawSalary);
    const isSalaryAvailable = Boolean(isSalaryFlag && Number.isFinite(parsedSalary));
    const salaryCost = isSalaryAvailable ? roundMoneyValue(parsedSalary) : null;
    const incentivesAmount = resolveIncentivesAmount(rawIncentives);
    const isTotalCompensationAvailable = isSalaryAvailable && salaryCost != null;
    const totalCompensation = isTotalCompensationAvailable
        ? roundMoneyValue(salaryCost + incentivesAmount)
        : null;
    return {
        isSalaryAvailable,
        salaryCost,
        incentivesAmount,
        isTotalCompensationAvailable,
        totalCompensation
    };
}
/** Extracts normalized Salary, Incentives, and Total Compensation metrics from the report summary DTO. */
export function extractRepSummaryCompensation(summary) {
    return buildCompensationMetrics(summary.totalSalaryCost, summary.isSalaryDataAvailable, summary.totalIncentivesAmount);
}
/** Extracts normalized Salary, Incentives, and Total Compensation metrics from a representative row DTO. */
export function extractRepRowCompensation(row) {
    return buildCompensationMetrics(row.salaryCost, row.isSalaryDataAvailable, row.incentivesAmount);
}
function buildRemainingTargetMetrics(isTargetDefinedFlag, rawTarget, rawAchievementPct, rawRemaining) {
    const parsedTarget = rawTarget == null ? NaN : Number(rawTarget);
    const parsedRemaining = rawRemaining == null ? NaN : Number(rawRemaining);
    if (!isTargetDefinedFlag || !Number.isFinite(parsedTarget) || !Number.isFinite(parsedRemaining)) {
        return {
            isTargetDefined: false,
            targetAmount: Number.isFinite(parsedTarget) ? roundMoneyValue(parsedTarget) : null,
            achievementPercentage: rawAchievementPct ?? null,
            remainingAmount: null,
            status: "undefined",
            exceededByAmount: null
        };
    }
    const remainingAmount = roundMoneyValue(parsedRemaining);
    if (remainingAmount < 0) {
        return {
            isTargetDefined: true,
            targetAmount: roundMoneyValue(parsedTarget),
            achievementPercentage: rawAchievementPct ?? 0,
            remainingAmount,
            status: "achieved",
            exceededByAmount: roundMoneyValue(Math.abs(remainingAmount))
        };
    }
    return {
        isTargetDefined: true,
        targetAmount: roundMoneyValue(parsedTarget),
        achievementPercentage: rawAchievementPct ?? 0,
        remainingAmount,
        status: "remaining",
        exceededByAmount: null
    };
}
/** Extracts normalized target & remaining target metrics from the report summary DTO. */
export function extractRepSummaryRemainingTarget(summary) {
    return buildRemainingTargetMetrics(summary.isTargetDefined, summary.totalTargetAmount, summary.overallAchievementPercentage, summary.totalRemainingTargetAmount);
}
/** Extracts normalized target & remaining target metrics from a representative row DTO. */
export function extractRepRowRemainingTarget(row) {
    return buildRemainingTargetMetrics(row.isTargetDefined, row.targetAmount, row.achievementPercentage, row.remainingTargetAmount);
}
/** Formats representative compensation metrics using localized labels while keeping missing salary unavailable. */
export function formatRepCompensationDisplay(metrics, formatMoneyFn, dataUnavailableLabel) {
    return {
        salaryText: metrics.isSalaryAvailable && metrics.salaryCost != null
            ? formatMoneyFn(metrics.salaryCost)
            : dataUnavailableLabel,
        incentivesText: formatMoneyFn(metrics.incentivesAmount),
        totalCompensationText: metrics.isTotalCompensationAvailable && metrics.totalCompensation != null
            ? formatMoneyFn(metrics.totalCompensation)
            : dataUnavailableLabel
    };
}
/** Formats remaining target status, displaying Target Achieved + Exceeded by X when net sales exceed target. */
export function formatRepRemainingTargetDisplay(metrics, formatMoneyFn, labels) {
    if (!metrics.isTargetDefined || metrics.status === "undefined") {
        return { valueText: labels.noTargetDefined, isAchieved: false };
    }
    if (metrics.status === "achieved" && metrics.exceededByAmount != null) {
        return {
            valueText: labels.targetAchieved,
            subtext: `${labels.exceededBy} ${formatMoneyFn(metrics.exceededByAmount)}`,
            isAchieved: true
        };
    }
    return {
        valueText: formatMoneyFn(metrics.remainingAmount ?? 0),
        isAchieved: false
    };
}

using SalesSystem.Domain.Common;

namespace SalesSystem.Domain.Entities.SystemOperations;

public class FinancialPeriod : AuditableEntity
{
    public int Year { get; set; }
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public FinancialPeriodStatus Status { get; set; } = FinancialPeriodStatus.Open;

    public DateTimeOffset? ClosedAtUtc { get; set; }
    public string? ClosedBy { get; set; }
    public string? ClosingNotes { get; set; }

    // Closing Historical Financial Snapshots (mathematical summary at close, no artificial journals)
    public decimal TotalSalesRevenue { get; set; }
    public decimal TotalSalesReturns { get; set; }
    public decimal NetSalesRevenue { get; set; }
    public decimal TotalCostOfGoodsSold { get; set; }
    public decimal TotalGrossProfit { get; set; }
    public decimal TotalExpenses { get; set; }
    public decimal NetProfit { get; set; }

    public decimal EndingReceivablesBalance { get; set; }
    public decimal EndingPayablesBalance { get; set; }
    public decimal EndingStockValuation { get; set; }
    public decimal EndingTreasuryBalance { get; set; }
    public decimal EndingBankBalance { get; set; }

    public bool IsActive(DateOnly date) =>
        date >= StartDate && date <= EndDate && Status == FinancialPeriodStatus.Open;

    public bool Covers(DateOnly date) =>
        date >= StartDate && date <= EndDate;
}

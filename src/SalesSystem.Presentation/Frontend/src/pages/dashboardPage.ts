import { bridge, formatApiError } from "../bridge/apiClient";
import {
  renderDonutChart,
  renderGroupedBarChart,
  renderLineTrendChart,
  renderProgressBar
} from "../components/charts";
import { esc, showToast } from "../components/ui";
import { getLang, localizedName, t } from "../i18n/translations";
import { getFinancialYearRange, getRuntimeSettings } from "../state/runtimeSettings";
import { syncHub } from "../state/syncHub";
import { shouldShowCompanyWideExpensesNotice } from "../utils/expenseReportHelpers";
import { formatInventoryQuantity } from "../utils/quantityFormat";
import type {
  AnalyticsFilterRequest,
  DashboardAnalyticsDto,
  WarehouseDto
} from "../types";

type DashboardTab = "overview" | "sales-profit" | "reps-customers" | "inventory-risk";

function formatMoney(amount: number | null | undefined): string {
  const val = Number(amount ?? 0);
  return val.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 });
}

function formatQty(qty: number | null | undefined): string {
  return formatInventoryQuantity(qty);
}

export function renderDashboardPage(
  container: HTMLElement,
  onNavigate?: (section: string) => void
): void {
  let activeTab: DashboardTab = "overview";
  let analyticsData: DashboardAnalyticsDto | null = null;
  let warehouses: WarehouseDto[] = [];
  let isLoading = false;

  const runtime = getRuntimeSettings();
  const initialFy = getFinancialYearRange(runtime);
  const currentYear = initialFy.financialYear;

  const filter: AnalyticsFilterRequest = {
    financialYear: initialFy.financialYear,
    fromDate: initialFy.fromDate,
    toDate: initialFy.toDate,
    warehouseId: undefined
  };

  async function loadWarehouses(): Promise<void> {
    try {
      const res = await bridge.get<{ items: WarehouseDto[] }>("api/v1/warehouses?pageSize=100");
      warehouses = res.items ?? [];
    } catch {
      warehouses = [];
    }
  }

  function buildQuery(): string {
    const params = new URLSearchParams();
    if (filter.financialYear) params.append("financialYear", String(filter.financialYear));
    if (filter.fromDate) params.append("fromDate", filter.fromDate);
    if (filter.toDate) params.append("toDate", filter.toDate);
    if (filter.warehouseId) params.append("warehouseId", String(filter.warehouseId));
    return params.toString();
  }

  async function loadData(): Promise<void> {
    isLoading = true;
    render();
    try {
      const q = buildQuery();
      analyticsData = await bridge.get<DashboardAnalyticsDto>(`api/v1/analytics/dashboard?${q}`);
    } catch (err) {
      showToast(formatApiError(err), "error");
    } finally {
      isLoading = false;
      render();
    }
  }

  function render(): void {
    container.innerHTML = `
      <div class="space-y-6">
        <!-- Top Header & Filter Toolbar -->
        <div class="card p-5 space-y-4 bg-surface border border-border">
          <div class="flex flex-col lg:flex-row lg:items-center justify-between gap-4">
            <div>
              <div class="flex items-center gap-2">
                <h2 class="text-lg font-bold text-ink">${esc(t("dashboardTitle"))}</h2>
                <span class="inline-flex items-center px-2 py-0.5 rounded text-[11px] font-semibold bg-primary-soft text-primary">
                  ${esc(t("financialYear"))}: ${initialFy.mode === 2 ? `${initialFy.fromDate} → ${initialFy.toDate}` : (filter.financialYear ?? currentYear)}
                </span>
              </div>
              <p class="text-xs text-ink-muted mt-1">${esc(t("dashboardSubtitle"))}</p>
            </div>

            <!-- Export & Action Buttons -->
            <div class="flex flex-wrap items-center gap-2">
              <button type="button" data-export-excel class="btn-secondary py-1.5 px-3 text-xs font-semibold flex items-center gap-1.5">
                <span>📊</span> ${esc(t("exportExcel"))}
              </button>
              <button type="button" data-export-pdf class="btn-secondary py-1.5 px-3 text-xs font-semibold flex items-center gap-1.5">
                <span>📄</span> ${esc(t("exportPdf"))}
              </button>
              <button type="button" data-print-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold flex items-center gap-1.5">
                <span>🖨️</span> ${esc(t("printDashboard"))}
              </button>
            </div>
          </div>

          <!-- Filter Controls -->
          <div class="grid grid-cols-1 sm:grid-cols-2 md:grid-cols-4 gap-3 pt-3 border-t border-border">
            <div>
              <label class="block text-xs font-semibold text-ink-secondary mb-1">${esc(t("warehouse"))}</label>
              <select data-filter-warehouse class="input-control w-full text-xs">
                <option value="">${esc(t("allWarehouses"))}</option>
                ${warehouses
                  .map(
                    (w) => `
                  <option value="${w.id}" ${filter.warehouseId === w.id ? "selected" : ""}>
                    ${esc(localizedName(w.nameAr, w.nameEn))}
                  </option>`
                  )
                  .join("")}
              </select>
            </div>
            <div>
              <label class="block text-xs font-semibold text-ink-secondary mb-1">${esc(t("fromDate"))}</label>
              <input type="date" data-filter-from value="${filter.fromDate ?? ""}" class="input-control w-full text-xs" />
            </div>
            <div>
              <label class="block text-xs font-semibold text-ink-secondary mb-1">${esc(t("toDate"))}</label>
              <input type="date" data-filter-to value="${filter.toDate ?? ""}" class="input-control w-full text-xs" />
            </div>
            <div class="flex items-end gap-2">
              <button type="button" data-filter-apply class="btn-primary py-2 px-4 text-xs font-semibold flex-1">
                ${esc(t("applyFilter"))}
              </button>
              <button type="button" data-filter-reset class="btn-secondary py-2 px-3 text-xs font-semibold">
                ${esc(t("reset"))}
              </button>
            </div>
          </div>
        </div>

        ${isLoading ? renderLoadingSkeleton() : renderDashboardContent()}
      </div>
    `;

    bindEvents();
  }

  function renderLoadingSkeleton(): string {
    return `
      <div class="card p-12 text-center text-xs text-ink-muted bg-surface border border-border animate-pulse space-y-4">
        <div class="text-3xl animate-spin inline-block">⏳</div>
        <div class="font-semibold text-sm">${esc(t("loading"))}</div>
      </div>
    `;
  }

  function renderDashboardContent(): string {
    if (!analyticsData) {
      return `
        <div class="card p-12 text-center text-xs text-ink-muted bg-surface border border-border">
          <div class="text-2xl mb-2">📊</div>
          <div>No analytical data available.</div>
        </div>
      `;
    }

    const k = analyticsData.kpis;
    const isMixedWarehouseScope = shouldShowCompanyWideExpensesNotice(filter.warehouseId, k.areOperatingExpensesCompanyWide);

    return `
      ${isMixedWarehouseScope ? `
      <div data-warehouse-scope-notice class="rounded-card border border-amber-300 bg-amber-50 px-4 py-2.5 text-xs text-amber-900">
        <strong>ℹ️ ${esc(t("companyWideExpensesBadge"))}:</strong> ${esc(t("warehouseMixedScopeNotice"))}
      </div>` : ""}
      <!-- Executive KPI Cards Grid (8 Cards) -->
      <div class="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
        <!-- 1. Net Sales -->
        <div class="card p-4 bg-surface border border-border shadow-xs hover:border-primary/50 transition-colors flex flex-col justify-between">
          <div class="flex items-center justify-between text-xs font-semibold text-ink-secondary">
            <span>${esc(t("netSales"))}</span>
            <span class="p-1.5 rounded-control bg-teal-50 text-teal-600 text-sm">💵</span>
          </div>
          <div class="mt-2 text-2xl font-bold text-ink">${formatMoney(k.totalSales)}</div>
          <div class="mt-2 flex items-center justify-between text-[11px] pt-2 border-t border-border">
            <span class="text-ink-muted">${esc(t("grossSales"))}: ${formatMoney(k.grossSales)}</span>
            <button type="button" data-drill="sales" class="text-primary hover:underline font-medium">
              ${esc(t("drillDownTo"))} →
            </button>
          </div>
        </div>

        <!-- 2. Gross Profit -->
        <div class="card p-4 bg-surface border border-border shadow-xs hover:border-primary/50 transition-colors flex flex-col justify-between">
          <div class="flex items-center justify-between text-xs font-semibold text-ink-secondary">
            <span>${esc(t("grossProfit"))}</span>
            <span class="p-1.5 rounded-control bg-sky-50 text-sky-600 text-sm">📈</span>
          </div>
          <div class="mt-2 text-2xl font-bold text-sky-700">${formatMoney(k.grossProfit)}</div>
          <div class="mt-2 flex items-center justify-between text-[11px] pt-2 border-t border-border">
            <span class="text-ink-muted">${esc(t("grossMargin"))}: <b class="text-sky-700">${k.grossProfitMargin.toFixed(1)}%</b></span>
            <span class="text-ink-muted">${esc(t("cogs"))}: ${formatMoney(k.costOfGoodsSold)}</span>
          </div>
        </div>

        <!-- 3. Operating Expenses -->
        <div class="card p-4 bg-surface border border-border shadow-xs hover:border-primary/50 transition-colors flex flex-col justify-between">
          <div class="flex items-center justify-between text-xs font-semibold text-ink-secondary">
            <span>${esc(t("operatingExpenses"))}${isMixedWarehouseScope ? ` <span class="ms-1 rounded bg-amber-100 px-1.5 py-0.5 text-[10px] text-amber-800">${esc(t("companyWideExpensesBadge"))}</span>` : ""}</span>
            <span class="p-1.5 rounded-control bg-amber-50 text-amber-600 text-sm">📉</span>
          </div>
          <div class="mt-2 text-2xl font-bold text-amber-700">${formatMoney(k.operatingExpenses)}</div>
          <div class="mt-2 flex items-center justify-between text-[11px] pt-2 border-t border-border">
            <span class="text-ink-muted">${k.totalSales > 0 ? ((k.operatingExpenses / k.totalSales) * 100).toFixed(1) : "0"}% of Sales</span>
            <button type="button" data-drill="expenses" class="text-primary hover:underline font-medium">
              ${esc(t("drillDownTo"))} →
            </button>
          </div>
        </div>

        <!-- 4. Net Profit -->
        <div class="card p-4 bg-surface border border-border shadow-xs hover:border-primary/50 transition-colors flex flex-col justify-between">
          <div class="flex items-center justify-between text-xs font-semibold text-ink-secondary">
            <span>${esc(t("netProfit"))}${isMixedWarehouseScope ? ` <span class="ms-1 rounded bg-amber-100 px-1.5 py-0.5 text-[10px] text-amber-800">${esc(t("companyWideExpensesBadge"))}</span>` : ""}</span>
            <span class="p-1.5 rounded-control ${k.netProfit >= 0 ? "bg-emerald-50 text-emerald-600" : "bg-rose-50 text-rose-600"} text-sm">💰</span>
          </div>
          <div class="mt-2 text-2xl font-bold ${k.netProfit >= 0 ? "text-emerald-700" : "text-rose-700"}">${formatMoney(k.netProfit)}</div>
          <div class="mt-2 flex items-center justify-between text-[11px] pt-2 border-t border-border">
            <span class="text-ink-muted">${esc(t("netMargin"))}: <b class="${k.netProfit >= 0 ? "text-emerald-700" : "text-rose-700"}">${k.netProfitMargin.toFixed(1)}%</b></span>
            <span class="text-[10px] text-ink-muted">${k.invoicesCount} Invoices</span>
          </div>
        </div>

        <!-- 5. Customer Receivables -->
        <div class="card p-4 bg-surface border border-border shadow-xs hover:border-primary/50 transition-colors flex flex-col justify-between">
          <div class="flex items-center justify-between text-xs font-semibold text-ink-secondary">
            <span>${esc(t("customerReceivables"))}</span>
            <span class="p-1.5 rounded-control bg-slate-50 text-slate-600 text-sm">👥</span>
          </div>
          <div class="mt-2 text-2xl font-bold text-ink">${formatMoney(k.customerReceivables)}</div>
          <div class="mt-2 flex items-center justify-between text-[11px] pt-2 border-t border-border">
            <span class="text-ink-muted">${analyticsData.customerCreditRisk.overallCreditUtilizationPercentage.toFixed(0)}% Limit Utilized</span>
            <button type="button" data-drill="financial" class="text-primary hover:underline font-medium">
              ${esc(t("drillDownTo"))} →
            </button>
          </div>
        </div>

        <!-- 6. Supplier Payables -->
        <div class="card p-4 bg-surface border border-border shadow-xs hover:border-primary/50 transition-colors flex flex-col justify-between">
          <div class="flex items-center justify-between text-xs font-semibold text-ink-secondary">
            <span>${esc(t("supplierPayables"))}</span>
            <span class="p-1.5 rounded-control bg-slate-50 text-slate-600 text-sm">🏭</span>
          </div>
          <div class="mt-2 text-2xl font-bold text-ink">${formatMoney(k.supplierPayables)}</div>
          <div class="mt-2 flex items-center justify-between text-[11px] pt-2 border-t border-border">
            <span class="text-ink-muted">Commercial Payables</span>
            <button type="button" data-drill="purchasing" class="text-primary hover:underline font-medium">
              ${esc(t("drillDownTo"))} →
            </button>
          </div>
        </div>

        <!-- 7. Inventory Valuation -->
        <div class="card p-4 bg-surface border border-border shadow-xs hover:border-primary/50 transition-colors flex flex-col justify-between">
          <div class="flex items-center justify-between text-xs font-semibold text-ink-secondary">
            <span>${esc(t("inventoryValuation"))}</span>
            <span class="p-1.5 rounded-control bg-teal-50 text-teal-600 text-sm">📦</span>
          </div>
          <div class="mt-2 text-2xl font-bold text-teal-800">${formatMoney(k.inventoryValue)}</div>
          <div class="mt-2 flex items-center justify-between text-[11px] pt-2 border-t border-border">
            <span class="text-ink-muted">Turnover: <b class="text-teal-800">${analyticsData.inventoryAnalysis.stockTurnoverRatio.toFixed(2)}x</b></span>
            <button type="button" data-drill="inventory" class="text-primary hover:underline font-medium">
              ${esc(t("drillDownTo"))} →
            </button>
          </div>
        </div>

        <!-- 8. Liquid Funds -->
        <div class="card p-4 bg-surface border border-border shadow-xs hover:border-primary/50 transition-colors flex flex-col justify-between">
          <div class="flex items-center justify-between text-xs font-semibold text-ink-secondary">
            <span>${esc(t("liquidity"))}</span>
            <span class="p-1.5 rounded-control bg-blue-50 text-blue-600 text-sm">🏛️</span>
          </div>
          <div class="mt-2 text-2xl font-bold text-blue-800">${formatMoney(k.totalLiquidity)}</div>
          <div class="mt-2 flex items-center justify-between text-[11px] pt-2 border-t border-border">
            <span class="text-ink-muted">Cash: ${formatMoney(k.cashTreasuryBalance)}</span>
            <span class="text-ink-muted">Bank: ${formatMoney(k.bankBalances)}</span>
          </div>
        </div>
      </div>

      <!-- Tab Navigation -->
      <div class="flex border-b border-border gap-2 text-xs font-semibold text-ink-secondary overflow-x-auto">
        <button type="button" data-tab="overview" class="py-2.5 px-4 border-b-2 transition-colors ${
          activeTab === "overview" ? "border-primary text-primary" : "border-transparent hover:text-ink"
        }">
          ${esc(t("tabOverview"))}
        </button>
        <button type="button" data-tab="sales-profit" class="py-2.5 px-4 border-b-2 transition-colors ${
          activeTab === "sales-profit" ? "border-primary text-primary" : "border-transparent hover:text-ink"
        }">
          ${esc(t("tabSalesProfit"))}
        </button>
        <button type="button" data-tab="reps-customers" class="py-2.5 px-4 border-b-2 transition-colors ${
          activeTab === "reps-customers" ? "border-primary text-primary" : "border-transparent hover:text-ink"
        }">
          ${esc(t("tabRepsCustomers"))}
        </button>
        <button type="button" data-tab="inventory-risk" class="py-2.5 px-4 border-b-2 transition-colors ${
          activeTab === "inventory-risk" ? "border-primary text-primary" : "border-transparent hover:text-ink"
        }">
          ${esc(t("tabInventoryHealth"))}
        </button>
      </div>

      <!-- Tab Content Area -->
      <div data-tab-content class="space-y-6">
        ${renderActiveTabContent()}
      </div>
    `;
  }

  function renderActiveTabContent(): string {
    if (!analyticsData) return "";

    switch (activeTab) {
      case "overview":
        return renderOverviewTab(analyticsData);
      case "sales-profit":
        return renderSalesProfitTab(analyticsData);
      case "reps-customers":
        return renderRepsCustomersTab(analyticsData);
      case "inventory-risk":
        return renderInventoryRiskTab(analyticsData);
    }
  }

  // 1. Overview Tab
  function renderOverviewTab(data: DashboardAnalyticsDto): string {
    const isAr = getLang() === "ar";

    // Line Chart: Monthly Sales vs Net Profit
    const trendSeries = [
      { name: t("netSales"), color: "#0F766E", areaFill: true },
      { name: t("grossProfit"), color: "#0284C7" },
      { name: t("netProfit"), color: "#16A34A" }
    ];
    const trendPoints = data.monthlyTrends.map((m) => ({
      label: isAr ? m.monthNameAr : m.monthNameEn,
      values: [m.salesAmount, m.grossProfit, m.netProfit]
    }));

    // Grouped Bar Chart: Sales vs Purchases
    const barPoints = data.monthlyTrends.map((m) => ({
      label: isAr ? m.monthNameAr : m.monthNameEn,
      bars: [
        { name: t("sales"), value: m.salesAmount, color: "#0F766E" },
        { name: t("purchases"), value: m.purchasesAmount, color: "#F59E0B" }
      ]
    }));

    // Donut Chart: Operating Expenses by Category
    const expPalette = ["#D97706", "#2563EB", "#0D9488", "#DC2626", "#8B5CF6", "#64748B"];
    const expSlices = data.expenseBreakdown.map((e, idx) => ({
      label: isAr ? e.categoryNameAr : e.categoryNameEn,
      value: e.totalAmount,
      color: expPalette[idx % expPalette.length],
      percentage: e.contributionPercentage
    }));

    return `
      <div class="grid grid-cols-1 lg:grid-cols-2 gap-6">
        <!-- Monthly Financial Trend -->
        <div class="card p-5 bg-surface border border-border space-y-4">
          <div class="flex items-center justify-between border-b border-border pb-3">
            <div>
              <h3 class="text-sm font-bold text-ink">${esc(t("monthlyTrendsTitle"))}</h3>
              <p class="text-[11px] text-ink-muted">Sales, Gross Profit & Net Profit progression</p>
            </div>
            <span class="text-xs text-primary font-semibold">📈 12-Month</span>
          </div>
          ${renderLineTrendChart(trendSeries, trendPoints, 240)}
        </div>

        <!-- Sales vs Purchases -->
        <div class="card p-5 bg-surface border border-border space-y-4">
          <div class="flex items-center justify-between border-b border-border pb-3">
            <div>
              <h3 class="text-sm font-bold text-ink">${esc(t("salesVsPurchases"))}</h3>
              <p class="text-[11px] text-ink-muted">Inflow inventory procurement vs Outflow sales</p>
            </div>
            <span class="text-xs text-amber-600 font-semibold">📊 Inflow / Outflow</span>
          </div>
          ${renderGroupedBarChart(barPoints, 240)}
        </div>
      </div>

      <!-- Expense Distribution Card -->
      <div class="card p-5 bg-surface border border-border space-y-4">
        <div class="flex items-center justify-between border-b border-border pb-3">
          <div>
            <h3 class="text-sm font-bold text-ink">${esc(t("expensesByCategory"))}</h3>
            <p class="text-[11px] text-ink-muted">${shouldShowCompanyWideExpensesNotice(filter.warehouseId, data.kpis.areOperatingExpensesCompanyWide) ? esc(t("companyWideExpensesBadge")) + " — " : ""}Operating overhead breakdown without capitalized purchase costs</p>
          </div>
          <button type="button" data-drill="expenses" class="btn-secondary py-1 px-2.5 text-xs">
            ${esc(t("drillDownTo"))} ${esc(t("expenses"))} →
          </button>
        </div>
        ${renderDonutChart(expSlices, t("totalExpenses"), formatMoney(data.kpis.operatingExpenses), 220)}
      </div>
    `;
  }

  // 2. Sales & Profitability Tab
  function renderSalesProfitTab(data: DashboardAnalyticsDto): string {
    const isAr = getLang() === "ar";
    const catPalette = ["#0F766E", "#0284C7", "#6366F1", "#EC4899", "#F59E0B", "#10B981"];
    const catSlices = data.categorySales.map((c, idx) => ({
      label: isAr ? c.categoryNameAr : c.categoryNameEn,
      value: c.salesValue,
      color: catPalette[idx % catPalette.length],
      percentage: c.contributionPercentage
    }));

    return `
      <div class="grid grid-cols-1 lg:grid-cols-2 gap-6">
        <!-- Sales by Category Chart -->
        <div class="card p-5 bg-surface border border-border space-y-4">
          <div class="border-b border-border pb-3">
            <h3 class="text-sm font-bold text-ink">${esc(t("salesByCategory"))}</h3>
            <p class="text-[11px] text-ink-muted">Category contribution to overall sales volume</p>
          </div>
          ${renderDonutChart(catSlices, t("totalSales"), formatMoney(data.kpis.totalSales), 220)}
        </div>

        <!-- Category Profitability Table -->
        <div class="card p-5 bg-surface border border-border space-y-4">
          <div class="border-b border-border pb-3">
            <h3 class="text-sm font-bold text-ink">Category Margins & Profitability</h3>
            <p class="text-[11px] text-ink-muted">Gross profit generated per product family</p>
          </div>
          <div class="overflow-x-auto">
            <table class="w-full text-xs text-start">
              <thead class="bg-surface-muted text-ink-secondary">
                <tr>
                  <th class="py-2 px-3 text-start">${esc(t("category"))}</th>
                  <th class="py-2 px-3 text-end">${esc(t("sales"))}</th>
                  <th class="py-2 px-3 text-end">${esc(t("grossProfit"))}</th>
                  <th class="py-2 px-3 text-end">${esc(t("marginPercent"))}</th>
                </tr>
              </thead>
              <tbody class="divide-y divide-border">
                ${data.categorySales.map(
                  (c) => `
                  <tr class="hover:bg-surface-muted/50">
                    <td class="py-2 px-3 font-medium text-ink">${esc(isAr ? c.categoryNameAr : c.categoryNameEn)}</td>
                    <td class="py-2 px-3 text-end">${formatMoney(c.salesValue)}</td>
                    <td class="py-2 px-3 text-end font-semibold text-emerald-700">${formatMoney(c.grossProfit)}</td>
                    <td class="py-2 px-3 text-end">
                      <span class="inline-flex items-center px-1.5 py-0.5 rounded text-[10px] font-bold bg-sky-50 text-sky-700">
                        ${c.profitMarginPercentage.toFixed(1)}%
                      </span>
                    </td>
                  </tr>`
                ).join("")}
              </tbody>
            </table>
          </div>
        </div>
      </div>

      <!-- Top Best Selling Products -->
      <div class="card p-5 bg-surface border border-border space-y-4">
        <div class="flex items-center justify-between border-b border-border pb-3">
          <div>
            <h3 class="text-sm font-bold text-ink">${esc(t("topProducts"))}</h3>
            <p class="text-[11px] text-ink-muted">Highest gross profit and volume generating products</p>
          </div>
          <button type="button" data-drill="reports-prod" class="text-xs text-primary font-medium hover:underline">
            Full Product Report →
          </button>
        </div>
        <div class="overflow-x-auto">
          <table class="w-full text-xs text-start">
            <thead class="bg-surface-muted text-ink-secondary">
              <tr>
                <th class="py-2 px-3 text-center w-12">#</th>
                <th class="py-2 px-3 text-start">${esc(t("code"))}</th>
                <th class="py-2 px-3 text-start">${esc(t("product"))}</th>
                <th class="py-2 px-3 text-start">${esc(t("category"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("soldQty"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("sellingValue"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("cogs"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("grossProfit"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("marginPercent"))}</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-border">
              ${data.topProducts.map(
                (p) => `
                <tr class="hover:bg-surface-muted/50">
                  <td class="py-2 px-3 text-center font-bold text-primary">${p.ranking}</td>
                  <td class="py-2 px-3 font-mono text-[11px] text-ink-muted">${esc(p.productCode)}</td>
                  <td class="py-2 px-3 font-medium text-ink">${esc(isAr ? p.productNameAr : p.productNameEn)}</td>
                  <td class="py-2 px-3 text-ink-secondary">${esc(isAr ? p.categoryNameAr : p.categoryNameEn)}</td>
                  <td class="py-2 px-3 text-end">${formatQty(p.quantitySold)}</td>
                  <td class="py-2 px-3 text-end">${formatMoney(p.salesValue)}</td>
                  <td class="py-2 px-3 text-end text-ink-muted">${formatMoney(p.costOfGoodsSold)}</td>
                  <td class="py-2 px-3 text-end font-bold text-emerald-700">${formatMoney(p.grossProfit)}</td>
                  <td class="py-2 px-3 text-end">
                    <span class="inline-flex items-center px-1.5 py-0.5 rounded text-[10px] font-bold ${
                      p.profitMarginPercentage >= 20 ? "bg-emerald-50 text-emerald-700" : "bg-amber-50 text-amber-700"
                    }">
                      ${p.profitMarginPercentage.toFixed(1)}%
                    </span>
                  </td>
                </tr>`
              ).join("")}
            </tbody>
          </table>
        </div>
      </div>

      <!-- Low Performing / Slow Products -->
      ${
        data.lowPerformingProducts.length > 0
          ? `
        <div class="card p-5 bg-surface border border-border space-y-4">
          <div class="border-b border-border pb-3">
            <h3 class="text-sm font-bold text-amber-700">${esc(t("lowPerforming"))}</h3>
            <p class="text-[11px] text-ink-muted">Products with minimal turnover or low profit margins requiring attention</p>
          </div>
          <div class="overflow-x-auto">
            <table class="w-full text-xs text-start">
              <thead class="bg-surface-muted text-ink-secondary">
                <tr>
                  <th class="py-2 px-3 text-start">${esc(t("code"))}</th>
                  <th class="py-2 px-3 text-start">${esc(t("product"))}</th>
                  <th class="py-2 px-3 text-start">${esc(t("category"))}</th>
                  <th class="py-2 px-3 text-end">${esc(t("soldQty"))}</th>
                  <th class="py-2 px-3 text-end">${esc(t("sellingValue"))}</th>
                  <th class="py-2 px-3 text-end">${esc(t("grossProfit"))}</th>
                  <th class="py-2 px-3 text-end">${esc(t("marginPercent"))}</th>
                </tr>
              </thead>
              <tbody class="divide-y divide-border">
                ${data.lowPerformingProducts.map(
                  (p) => `
                  <tr class="hover:bg-surface-muted/50">
                    <td class="py-2 px-3 font-mono text-[11px] text-ink-muted">${esc(p.productCode)}</td>
                    <td class="py-2 px-3 font-medium text-ink">${esc(isAr ? p.productNameAr : p.productNameEn)}</td>
                    <td class="py-2 px-3 text-ink-secondary">${esc(isAr ? p.categoryNameAr : p.categoryNameEn)}</td>
                    <td class="py-2 px-3 text-end">${formatQty(p.quantitySold)}</td>
                    <td class="py-2 px-3 text-end">${formatMoney(p.salesValue)}</td>
                    <td class="py-2 px-3 text-end font-semibold">${formatMoney(p.grossProfit)}</td>
                    <td class="py-2 px-3 text-end">
                      <span class="inline-flex items-center px-1.5 py-0.5 rounded text-[10px] font-bold bg-amber-50 text-amber-700">
                        ${p.profitMarginPercentage.toFixed(1)}%
                      </span>
                    </td>
                  </tr>`
                ).join("")}
              </tbody>
            </table>
          </div>
        </div>`
          : ""
      }
    `;
  }

  // 3. Reps & Customers Tab
  function renderRepsCustomersTab(data: DashboardAnalyticsDto): string {
    const isAr = getLang() === "ar";
    const cr = data.customerCreditRisk;

    return `
      <!-- Credit Risk & Exposure Summary Banner -->
      <div class="card p-5 bg-surface border border-border space-y-4">
        <div class="flex items-center justify-between border-b border-border pb-3">
          <div>
            <h3 class="text-sm font-bold text-ink">${esc(t("creditRiskExposure"))}</h3>
            <p class="text-[11px] text-ink-muted">Overall customer credit limits versus active outstanding receivables</p>
          </div>
          <button type="button" data-drill="financial" class="btn-secondary py-1 px-2.5 text-xs">
            ${esc(t("drillDownTo"))} ${esc(t("customerReceivables"))} →
          </button>
        </div>
        <div class="grid grid-cols-1 md:grid-cols-4 gap-4">
          <div class="p-3 rounded-control bg-surface-muted/50 border border-border">
            <span class="text-[11px] text-ink-muted">${esc(t("creditLimitGranted"))}</span>
            <div class="text-lg font-bold text-ink mt-1">${formatMoney(cr.totalCreditLimitGranted)}</div>
          </div>
          <div class="p-3 rounded-control bg-surface-muted/50 border border-border">
            <span class="text-[11px] text-ink-muted">${esc(t("receivablesUtilized"))}</span>
            <div class="text-lg font-bold text-primary mt-1">${formatMoney(cr.totalReceivablesUtilized)}</div>
          </div>
          <div class="p-3 rounded-control bg-surface-muted/50 border border-border">
            <span class="text-[11px] text-ink-muted">${esc(t("availableCredit"))}</span>
            <div class="text-lg font-bold text-emerald-700 mt-1">${formatMoney(cr.totalAvailableCredit)}</div>
          </div>
          <div class="p-3 rounded-control bg-surface-muted/50 border border-border">
            <span class="text-[11px] text-ink-muted">${esc(t("overLimitCount"))}</span>
            <div class="text-lg font-bold ${cr.customersOverCreditLimitCount > 0 ? "text-rose-700" : "text-emerald-700"} mt-1">
              ${cr.customersOverCreditLimitCount} Accounts
            </div>
          </div>
        </div>
        ${renderProgressBar(
          cr.overallCreditUtilizationPercentage,
          "Total Credit Limit Utilization",
          `${cr.overallCreditUtilizationPercentage.toFixed(1)}% (${formatMoney(cr.totalReceivablesUtilized)} / ${formatMoney(cr.totalCreditLimitGranted)})`,
          cr.overallCreditUtilizationPercentage > 85 ? "bg-rose-600" : cr.overallCreditUtilizationPercentage > 70 ? "bg-amber-500" : "bg-primary"
        )}
      </div>

      <!-- Top Representatives -->
      <div class="card p-5 bg-surface border border-border space-y-4">
        <div class="flex items-center justify-between border-b border-border pb-3">
          <div>
            <h3 class="text-sm font-bold text-ink">${esc(t("topReps"))}</h3>
            <p class="text-[11px] text-ink-muted">Sales performance, collections, returns and assigned receivable balances</p>
          </div>
          <button type="button" data-drill="reports-rep" class="text-xs text-primary font-medium hover:underline">
            Full Representative Report →
          </button>
        </div>
        <div class="grid grid-cols-1 sm:grid-cols-3 gap-3">
          <div class="p-3 rounded-control bg-surface-muted/50 border border-border">
            <span class="text-[11px] text-ink-muted">${isAr ? "تحصيلات المناديب المعينين" : "Assigned Rep Collections"}</span>
            <div class="text-base font-bold text-emerald-700 mt-0.5">${formatMoney(data.kpis.assignedCollections ?? 0)}</div>
          </div>
          <div class="p-3 rounded-control bg-amber-50/50 dark:bg-amber-950/20 border border-amber-200/70">
            <span class="text-[11px] text-ink-muted">${isAr ? "تحصيلات غير محددة (غير منسوبة لمندوب)" : "Unassigned Collections"}</span>
            <div class="text-base font-bold text-amber-700 mt-0.5">${formatMoney(data.kpis.unassignedCollections ?? 0)}</div>
          </div>
          <div class="p-3 rounded-control bg-teal-50/50 dark:bg-teal-950/20 border border-teal-200/70">
            <span class="text-[11px] text-ink-muted">${isAr ? "إجمالي التحصيلات على مستوى الشركة" : "Company-Wide Total Collections"}</span>
            <div class="text-base font-bold text-teal-800 mt-0.5">${formatMoney(data.kpis.totalCollections ?? 0)}</div>
          </div>
        </div>
        <div class="overflow-x-auto">
          <table class="w-full text-xs text-start">
            <thead class="bg-surface-muted text-ink-secondary">
              <tr>
                <th class="py-2 px-3 text-start">${esc(t("code"))}</th>
                <th class="py-2 px-3 text-start">${esc(t("rep"))}</th>
                <th class="py-2 px-3 text-center">${esc(t("invoices"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("netSales"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("collections"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("returns"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("customerReceivables"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("sharePercent"))}</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-border">
              ${data.topRepresentatives.map(
                (r) => `
                <tr class="hover:bg-surface-muted/50">
                  <td class="py-2 px-3 font-mono text-[11px] text-ink-muted">${esc(r.representativeCode)}</td>
                  <td class="py-2 px-3 font-semibold text-ink">${esc(isAr ? r.representativeNameAr : r.representativeNameEn)}</td>
                  <td class="py-2 px-3 text-center">${r.invoicesCount}</td>
                  <td class="py-2 px-3 text-end font-bold text-teal-800">${formatMoney(r.salesAmount)}</td>
                  <td class="py-2 px-3 text-end text-emerald-700">${formatMoney(r.collectionsAmount)}</td>
                  <td class="py-2 px-3 text-end text-rose-700">${formatMoney(r.returnsAmount)}</td>
                  <td class="py-2 px-3 text-end">${formatMoney(r.customerReceivables)}</td>
                  <td class="py-2 px-3 text-end">
                    <span class="inline-flex items-center px-1.5 py-0.5 rounded text-[10px] font-bold bg-teal-50 text-teal-800">
                      ${r.contributionPercentage.toFixed(1)}%
                    </span>
                  </td>
                </tr>`
              ).join("")}
            </tbody>
          </table>
        </div>
      </div>

      <!-- Top Customers -->
      <div class="card p-5 bg-surface border border-border space-y-4">
        <div class="flex items-center justify-between border-b border-border pb-3">
          <div>
            <h3 class="text-sm font-bold text-ink">${esc(t("topCustomers"))}</h3>
            <p class="text-[11px] text-ink-muted">Purchases volume, average invoice ticket, credit limit and ABC segmentation</p>
          </div>
          <button type="button" data-drill="reports-cust" class="text-xs text-primary font-medium hover:underline">
            Full Customer Report →
          </button>
        </div>
        <div class="overflow-x-auto">
          <table class="w-full text-xs text-start">
            <thead class="bg-surface-muted text-ink-secondary">
              <tr>
                <th class="py-2 px-3 text-start">${esc(t("code"))}</th>
                <th class="py-2 px-3 text-start">${esc(t("customer"))}</th>
                <th class="py-2 px-3 text-center">${esc(t("invoices"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("sales"))}</th>
                <th class="py-2 px-3 text-end">Avg Ticket</th>
                <th class="py-2 px-3 text-end">${esc(t("currentBalance"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("creditLimit"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("utilization"))}</th>
                <th class="py-2 px-3 text-center">${esc(t("abcClass"))}</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-border">
              ${data.topCustomers.map(
                (c) => `
                <tr class="hover:bg-surface-muted/50">
                  <td class="py-2 px-3 font-mono text-[11px] text-ink-muted">${esc(c.customerCode)}</td>
                  <td class="py-2 px-3 font-semibold text-ink">${esc(isAr ? c.customerNameAr : c.customerNameEn)}</td>
                  <td class="py-2 px-3 text-center">${c.invoicesCount}</td>
                  <td class="py-2 px-3 text-end font-bold text-teal-800">${formatMoney(c.salesAmount)}</td>
                  <td class="py-2 px-3 text-end text-ink-muted">${formatMoney(c.averageInvoiceValue)}</td>
                  <td class="py-2 px-3 text-end ${c.currentReceivable > c.creditLimit && c.creditLimit > 0 ? "font-bold text-rose-700" : ""}">${formatMoney(c.currentReceivable)}</td>
                  <td class="py-2 px-3 text-end text-ink-muted">${formatMoney(c.creditLimit)}</td>
                  <td class="py-2 px-3 text-end">
                    <span class="inline-flex items-center px-1.5 py-0.5 rounded text-[10px] font-bold ${
                      c.creditUtilizationPercentage > 100
                        ? "bg-rose-50 text-rose-700"
                        : c.creditUtilizationPercentage > 80
                        ? "bg-amber-50 text-amber-700"
                        : "bg-surface-muted text-ink"
                    }">
                      ${c.creditUtilizationPercentage.toFixed(0)}%
                    </span>
                  </td>
                  <td class="py-2 px-3 text-center">
                    <span class="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-bold ${
                      c.abcClassification === "A"
                        ? "bg-emerald-50 text-emerald-800"
                        : c.abcClassification === "B"
                        ? "bg-sky-50 text-sky-800"
                        : "bg-slate-50 text-slate-700"
                    }">
                      Class ${c.abcClassification}
                    </span>
                  </td>
                </tr>`
              ).join("")}
            </tbody>
          </table>
        </div>
      </div>
    `;
  }

  // 4. Inventory & Risk Tab
  function renderInventoryRiskTab(data: DashboardAnalyticsDto): string {
    const isAr = getLang() === "ar";
    const inv = data.inventoryAnalysis;

    return `
      <!-- Inventory Operational KPI Cards -->
      <div class="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
        <div class="card p-4 bg-surface border border-border">
          <span class="text-xs font-semibold text-ink-secondary">${esc(t("availableStock"))}</span>
          <div class="text-xl font-bold text-emerald-700 mt-1">${formatMoney(inv.totalInventoryValue)}</div>
          <span class="text-[11px] text-ink-muted">${formatQty(inv.availableQuantity)} Units on hand</span>
        </div>
        <div class="card p-4 bg-surface border border-border">
          <span class="text-xs font-semibold text-amber-600">${esc(t("stockTurnover"))}</span>
          <div class="text-xl font-bold text-amber-700 mt-1">${inv.stockTurnoverRatio.toFixed(2)}x</div>
          <span class="text-[11px] text-ink-muted">${inv.daysSalesOfInventory.toFixed(0)} Days Sales in Inventory</span>
        </div>
        <div class="card p-4 bg-surface border border-border">
          <span class="text-xs font-semibold text-rose-600">${esc(t("damagedStock"))}</span>
          <div class="text-xl font-bold text-rose-700 mt-1">${formatMoney(inv.damagedValue)}</div>
          <span class="text-[11px] text-ink-muted">${formatQty(inv.damagedQuantity)} Units</span>
        </div>
        <div class="card p-4 bg-surface border border-border">
          <span class="text-xs font-semibold text-purple-600">${esc(t("nearExpiryStock"))}</span>
          <div class="text-xl font-bold text-purple-700 mt-1">${formatMoney(inv.nearExpiryValue)}</div>
          <span class="text-[11px] text-ink-muted">${formatQty(inv.nearExpiryQuantity)} Units expiring ≤ 30 days</span>
        </div>
      </div>

      <!-- Slow Moving Stock Table -->
      <div class="card p-5 bg-surface border border-border space-y-4">
        <div class="flex items-center justify-between border-b border-border pb-3">
          <div>
            <h3 class="text-sm font-bold text-amber-700">${esc(t("slowMovingStock"))}</h3>
            <p class="text-[11px] text-ink-muted">On-hand inventory tying up working capital with low sales turnover</p>
          </div>
          <span class="text-xs font-semibold text-amber-700">Total: ${formatMoney(inv.slowMovingStockValue)}</span>
        </div>
        <div class="overflow-x-auto">
          <table class="w-full text-xs text-start">
            <thead class="bg-surface-muted text-ink-secondary">
              <tr>
                <th class="py-2 px-3 text-start">${esc(t("code"))}</th>
                <th class="py-2 px-3 text-start">${esc(t("product"))}</th>
                <th class="py-2 px-3 text-start">${esc(t("category"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("onHandQty"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("costPrice"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("inventoryValuation"))}</th>
                <th class="py-2 px-3 text-center">${esc(t("daysWithoutSale"))}</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-border">
              ${inv.slowMovingProducts.map(
                (p) => `
                <tr class="hover:bg-surface-muted/50">
                  <td class="py-2 px-3 font-mono text-[11px] text-ink-muted">${esc(p.productCode)}</td>
                  <td class="py-2 px-3 font-medium text-ink">${esc(isAr ? p.productNameAr : p.productNameEn)}</td>
                  <td class="py-2 px-3 text-ink-secondary">${esc(isAr ? p.categoryNameAr : p.categoryNameEn)}</td>
                  <td class="py-2 px-3 text-end">${formatQty(p.quantityOnHand)}</td>
                  <td class="py-2 px-3 text-end">${formatMoney(p.averageCost)}</td>
                  <td class="py-2 px-3 text-end font-bold text-amber-700">${formatMoney(p.stockValue)}</td>
                  <td class="py-2 px-3 text-center">
                    <span class="inline-flex items-center px-1.5 py-0.5 rounded text-[10px] font-bold bg-amber-50 text-amber-700">
                      ≥ ${p.daysWithoutSale} days
                    </span>
                  </td>
                </tr>`
              ).join("")}
            </tbody>
          </table>
        </div>
      </div>

      <!-- Near Expiry Batches Table -->
      <div class="card p-5 bg-surface border border-border space-y-4">
        <div class="flex items-center justify-between border-b border-border pb-3">
          <div>
            <h3 class="text-sm font-bold text-rose-700">${esc(t("nearExpiryStock"))}</h3>
            <p class="text-[11px] text-ink-muted">Batches approaching expiration date within the configured reminder threshold</p>
          </div>
          <span class="text-xs font-semibold text-rose-700">Total: ${formatMoney(inv.nearExpiryValue)}</span>
        </div>
        <div class="overflow-x-auto">
          <table class="w-full text-xs text-start">
            <thead class="bg-surface-muted text-ink-secondary">
              <tr>
                <th class="py-2 px-3 text-start">${esc(t("product"))}</th>
                <th class="py-2 px-3 text-start">${esc(t("batchNumber"))}</th>
                <th class="py-2 px-3 text-start">${esc(t("warehouse"))}</th>
                <th class="py-2 px-3 text-center">${esc(t("expiryDate"))}</th>
                <th class="py-2 px-3 text-center">${esc(t("daysUntilExpiry"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("quantity"))}</th>
                <th class="py-2 px-3 text-end">${esc(t("inventoryValuation"))}</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-border">
              ${inv.nearExpiryBatches.map(
                (b) => `
                <tr class="hover:bg-surface-muted/50">
                  <td class="py-2 px-3 font-medium text-ink">${esc(isAr ? b.productNameAr : b.productNameEn)}</td>
                  <td class="py-2 px-3 font-mono text-[11px] text-ink-muted">${esc(b.batchNumber)}</td>
                  <td class="py-2 px-3 text-ink-secondary">${esc(isAr ? b.warehouseNameAr : b.warehouseNameEn)}</td>
                  <td class="py-2 px-3 text-center font-mono text-[11px]">${b.expirationDate ?? "-"}</td>
                  <td class="py-2 px-3 text-center">
                    <span class="inline-flex items-center px-1.5 py-0.5 rounded text-[10px] font-bold ${
                      b.daysUntilExpiry <= 10 ? "bg-rose-50 text-rose-700" : "bg-amber-50 text-amber-700"
                    }">
                      ${b.daysUntilExpiry} days
                    </span>
                  </td>
                  <td class="py-2 px-3 text-end">${formatQty(b.quantityOnHand)}</td>
                  <td class="py-2 px-3 text-end font-semibold text-rose-700">${formatMoney(b.stockValue)}</td>
                </tr>`
              ).join("")}
            </tbody>
          </table>
        </div>
      </div>
    `;
  }

  function bindEvents(): void {
    // Tabs switching
    container.querySelectorAll<HTMLButtonElement>("[data-tab]").forEach((btn) => {
      btn.addEventListener("click", () => {
        activeTab = btn.dataset.tab as DashboardTab;
        render();
      });
    });

    // Drill down buttons
    container.querySelectorAll<HTMLButtonElement>("[data-drill]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const target = btn.dataset.drill;
        if (!target) return;
        if (target.startsWith("reports-")) {
          onNavigate?.("reports");
        } else {
          onNavigate?.(target);
        }
      });
    });

    // Filters
    const whSelect = container.querySelector<HTMLSelectElement>("[data-filter-warehouse]");
    const fromInput = container.querySelector<HTMLInputElement>("[data-filter-from]");
    const toInput = container.querySelector<HTMLInputElement>("[data-filter-to]");

    container.querySelector("[data-filter-apply]")?.addEventListener("click", () => {
      filter.warehouseId = whSelect?.value ? parseInt(whSelect.value, 10) : undefined;
      filter.fromDate = fromInput?.value || undefined;
      filter.toDate = toInput?.value || undefined;
      void loadData();
    });

    container.querySelector("[data-filter-reset]")?.addEventListener("click", () => {
      const fy = getFinancialYearRange(getRuntimeSettings());
      filter.warehouseId = undefined;
      filter.fromDate = fy.fromDate;
      filter.toDate = fy.toDate;
      filter.financialYear = fy.financialYear;
      void loadData();
    });

    // Exports
    container.querySelector("[data-export-excel]")?.addEventListener("click", async () => {
      try {
        await bridge.exportFile(`api/v1/analytics/export/excel?${buildQuery()}`);
        showToast(t("exportedSuccess"));
      } catch (err) {
        showToast(formatApiError(err), "error");
      }
    });

    container.querySelector("[data-export-pdf]")?.addEventListener("click", async () => {
      try {
        await bridge.exportFile(`api/v1/analytics/export/pdf?${buildQuery()}&lang=${getLang()}`);
        showToast(t("exportedSuccess"));
      } catch (err) {
        showToast(formatApiError(err), "error");
      }
    });

    container.querySelector("[data-print-btn]")?.addEventListener("click", () => {
      window.print();
    });
  }

  void loadWarehouses().then(() => loadData());

  syncHub.subscribe("dashboard:changed", () => {
    void loadData();
  });
}

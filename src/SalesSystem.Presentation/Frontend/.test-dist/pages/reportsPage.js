import { bridge, formatApiError } from "../bridge/apiClient";
import { esc, openModal, printHtml, showToast } from "../components/ui";
import { getLang, localizedName, t } from "../i18n/translations";
import { getFinancialYearRange, getRuntimeSettings } from "../state/runtimeSettings";
import { extractExpensesReportKpis, formatExpensePaymentMethod, getExpenseSourceMeta, isApprovedExpenseRow } from "../utils/expenseReportHelpers";
import { formatInventoryQuantity } from "../utils/quantityFormat";
import { extractRepRowCompensation, extractRepRowRemainingTarget, extractRepSummaryCompensation, extractRepSummaryRemainingTarget, formatRepCompensationDisplay, formatRepRemainingTargetDisplay } from "../utils/repPerformanceHelpers";
import { MasterDataSummaryType, PartyType } from "../types";
function formatMoney(amount) {
    const val = Number(amount ?? 0);
    return val.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 });
}
function formatQty(qty) {
    return formatInventoryQuantity(qty);
}
function formatVehicleMetric(val) {
    const num = Number(val ?? 0);
    return num.toLocaleString(undefined, { minimumFractionDigits: 0, maximumFractionDigits: 2 });
}
function formatDate(dateStr) {
    if (!dateStr)
        return "-";
    return dateStr.substring(0, 10);
}
function bindFinancialYearReset(host, onReset) {
    host.querySelector("[data-reset-btn]")?.addEventListener("click", () => {
        const fy = getFinancialYearRange(getRuntimeSettings());
        const fromInput = host.querySelector("[data-from]");
        const toInput = host.querySelector("[data-to]");
        if (fromInput)
            fromInput.value = fy.fromDate;
        if (toInput)
            toInput.value = fy.toDate;
        onReset();
    });
}
function renderKpiCard(title, value, icon = "📊", subtext) {
    return `
    <div class="card p-4 flex flex-col justify-between bg-surface border border-border shadow-xs">
      <div class="flex items-center justify-between text-xs font-semibold text-ink-secondary">
        <span>${esc(title)}</span>
        <span class="text-base">${icon}</span>
      </div>
      <div class="mt-2 text-xl font-bold text-ink tracking-tight">${esc(value)}</div>
      ${subtext ? `<div class="mt-1 text-[11px] text-ink-muted">${esc(subtext)}</div>` : ""}
    </div>
  `;
}
function renderRepCompensationKpiCard(compDisplay) {
    return `
    <div class="card p-4 flex flex-col justify-between bg-surface border border-border shadow-xs">
      <div class="flex items-center justify-between text-xs font-semibold text-ink-secondary">
        <span>${esc(t("totalCompensation"))}</span>
        <span class="text-base">🧾</span>
      </div>
      <div class="mt-2 text-xl font-bold text-ink tracking-tight">${esc(compDisplay.totalCompensationText)}</div>
      <div class="mt-1.5 space-y-0.5 text-[11px] text-ink-muted">
        <div class="flex items-center justify-between gap-2">
          <span>${esc(t("salaryCost"))}</span>
          <span class="font-medium text-ink-secondary">${esc(compDisplay.salaryText)}</span>
        </div>
        <div class="flex items-center justify-between gap-2">
          <span>${esc(t("incentivesAmount"))}</span>
          <span class="font-medium text-ink-secondary">${esc(compDisplay.incentivesText)}</span>
        </div>
      </div>
    </div>
  `;
}
export function renderReportsPage(container) {
    let activeTab = "rep-performance";
    // Shared lookups cache
    let reps = [];
    let customers = [];
    let suppliers = [];
    let products = [];
    let categories = [];
    let warehouses = [];
    let vehicles = [];
    let lookupsLoaded = false;
    async function loadLookups() {
        if (lookupsLoaded)
            return;
        try {
            const [rRes, cRes, sRes, pRes, catRes, wRes, vRes] = await Promise.all([
                bridge.get("api/v1/sales-representatives?pageSize=100&isActive=true").catch(() => ({ items: [] })),
                bridge.get("api/v1/customers?pageSize=100&isActive=true").catch(() => ({ items: [] })),
                bridge.get("api/v1/suppliers?pageSize=100&isActive=true").catch(() => ({ items: [] })),
                bridge.get("api/v1/products?pageSize=100&isActive=true").catch(() => ({ items: [] })),
                bridge.get("api/v1/categories?pageSize=100&isActive=true").catch(() => ({ items: [] })),
                bridge.get("api/v1/warehouses?pageSize=100&isActive=true").catch(() => ({ items: [] })),
                bridge.get("api/v1/vehicles?pageSize=200&isActive=true").catch(() => ({ items: [] }))
            ]);
            reps = rRes.items ?? [];
            customers = cRes.items ?? [];
            suppliers = sRes.items ?? [];
            products = pRes.items ?? [];
            categories = catRes.items ?? [];
            warehouses = wRes.items ?? [];
            vehicles = vRes.items ?? [];
            lookupsLoaded = true;
        }
        catch {
            // Ignore lookup load failure
        }
    }
    function renderLayout() {
        const tabs = [
            { key: "rep-performance", label: t("tabRepPerformance") },
            { key: "cust-performance", label: t("tabCustPerformance") },
            { key: "customers-without-collections", label: t("tabCustomersWithoutCollections") },
            { key: "inactive-customers", label: t("tabInactiveCustomers") },
            { key: "new-customers-by-rep", label: t("tabNewCustomersByRep") },
            { key: "prod-performance", label: t("tabProdPerformance") },
            { key: "non-selling-products", label: t("tabNonSellingProducts") },
            { key: "vehicle-performance", label: t("tabVehiclePerformance") },
            { key: "sales", label: t("tabSalesReport") },
            { key: "purchases", label: t("tabPurchasesReport") },
            { key: "inventory", label: t("tabInventoryReport") },
            { key: "party-balances", label: t("tabPartyBalances") },
            { key: "cash-bank", label: t("tabCashBank") },
            { key: "expenses", label: t("tabExpenses") },
            { key: "master-data", label: t("tabMasterDataSummary") }
        ];
        container.innerHTML = `
      <div class="space-y-5">
        <div class="flex flex-wrap items-center justify-between gap-3 border-b border-border pb-4">
          <div>
            <h1 class="text-xl font-bold text-ink">${esc(t("reportsTitle"))}</h1>
            <p class="text-xs text-ink-muted mt-1">${esc(localizedName("تحليلات شاملة للمبيعات والمشتريات والمخزون والحسابات", "Comprehensive reports and business intelligence"))}</p>
          </div>
        </div>

        <!-- Tabs -->
        <div class="flex flex-wrap items-center gap-1.5 border-b border-border pb-2">
          ${tabs
            .map((tb) => `
              <button type="button" data-report-tab="${tb.key}"
                class="rounded-control px-3.5 py-2 text-xs font-semibold transition-colors ${activeTab === tb.key
            ? "bg-primary text-white shadow-xs"
            : "bg-surface text-ink-secondary hover:bg-surface-muted hover:text-ink border border-border"}">
                ${esc(tb.label)}
              </button>`)
            .join("")}
        </div>

        <!-- Active Report Content Host -->
        <div data-report-host class="space-y-4"></div>
      </div>
    `;
        container.querySelectorAll("[data-report-tab]").forEach((btn) => {
            btn.addEventListener("click", () => {
                activeTab = btn.dataset.reportTab;
                renderLayout();
                loadActiveReport();
            });
        });
        loadActiveReport();
    }
    function loadActiveReport() {
        const host = container.querySelector("[data-report-host]");
        if (!host)
            return;
        switch (activeTab) {
            case "rep-performance":
                renderRepPerformance(host);
                break;
            case "cust-performance":
                renderCustPerformance(host);
                break;
            case "customers-without-collections":
                renderCustomersWithoutCollections(host);
                break;
            case "inactive-customers":
                renderInactiveCustomers(host);
                break;
            case "new-customers-by-rep":
                renderNewCustomersByRep(host);
                break;
            case "prod-performance":
                renderProdPerformance(host);
                break;
            case "non-selling-products":
                renderNonSellingProducts(host);
                break;
            case "vehicle-performance":
                renderVehiclePerformance(host);
                break;
            case "sales":
                renderSales(host);
                break;
            case "purchases":
                renderPurchases(host);
                break;
            case "inventory":
                renderInventory(host);
                break;
            case "party-balances":
                renderPartyBalances(host);
                break;
            case "cash-bank":
                renderCashBank(host);
                break;
            case "expenses":
                renderExpenses(host);
                break;
            case "master-data":
                renderMasterData(host);
                break;
        }
    }
    // ==========================================
    // 1. Representative Performance
    // ==========================================
    function renderRepPerformance(host) {
        let page = 1;
        let pageSize = 20;
        const initialFy = getFinancialYearRange(getRuntimeSettings());
        host.innerHTML = `
      <div class="card p-4 space-y-4 bg-surface">
        <!-- Filter Bar -->
        <div class="flex flex-wrap items-center gap-3">
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("fromDate"))}</label>
            <input type="date" data-from value="${esc(initialFy.fromDate)}" class="input-field py-1 text-xs" />
          </div>
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("toDate"))}</label>
            <input type="date" data-to value="${esc(initialFy.toDate)}" class="input-field py-1 text-xs" />
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[160px]">
            <label class="text-ink-secondary font-medium">${esc(t("rep"))}</label>
            <select data-rep class="input-field py-1 text-xs">
              <option value="">${esc(t("allReps"))}</option>
              ${reps.map((r) => `<option value="${r.id}">${esc(localizedName(r.nameAr, r.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[160px]">
            <label class="text-ink-secondary font-medium">${esc(t("warehouse"))}</label>
            <select data-wh class="input-field py-1 text-xs">
              <option value="">${esc(t("allWarehouses"))}</option>
              ${warehouses.map((w) => `<option value="${w.id}">${esc(localizedName(w.nameAr, w.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex items-end gap-2 mt-auto">
            <button type="button" data-filter-btn class="btn-primary py-1.5 px-3 text-xs font-semibold">${esc(t("filterBtn"))}</button>
            <button type="button" data-reset-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("reset"))}</button>
            <button type="button" data-excel-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportExcel"))}</button>
            <button type="button" data-pdf-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportPdf"))}</button>
          </div>
        </div>

        <!-- KPI Cards -->
        <div data-kpi-area class="grid grid-cols-2 md:grid-cols-5 gap-3"></div>

        <!-- Selected Representative Detail Card (Visible when filtered or clicked) -->
        <div data-rep-detail-area class="hidden"></div>

        <!-- Table Area -->
        <div data-table-area class="overflow-x-auto"></div>

        <!-- Pagination -->
        <div data-page-bar class="flex items-center justify-between border-t border-border pt-3 text-xs text-ink-secondary"></div>
      </div>
    `;
        const fromInput = host.querySelector("[data-from]");
        const toInput = host.querySelector("[data-to]");
        const repSelect = host.querySelector("[data-rep]");
        const whSelect = host.querySelector("[data-wh]");
        const kpiArea = host.querySelector("[data-kpi-area]");
        const tableArea = host.querySelector("[data-table-area]");
        const pageBar = host.querySelector("[data-page-bar]");
        const repDetailArea = host.querySelector("[data-rep-detail-area]");
        function buildQuery() {
            const q = new URLSearchParams();
            q.set("pageNumber", String(page));
            q.set("pageSize", String(pageSize));
            if (fromInput.value)
                q.set("fromDate", fromInput.value);
            if (toInput.value)
                q.set("toDate", toInput.value);
            if (repSelect.value)
                q.set("representativeId", repSelect.value);
            if (whSelect.value)
                q.set("warehouseId", whSelect.value);
            return q.toString();
        }
        function renderRepDetail(row) {
            const rowComp = extractRepRowCompensation(row);
            const rowCompDisplay = formatRepCompensationDisplay(rowComp, formatMoney, t("dataUnavailable"));
            const rowRemTarget = extractRepRowRemainingTarget(row);
            const rowRemTargetDisplay = formatRepRemainingTargetDisplay(rowRemTarget, formatMoney, {
                noTargetDefined: t("noTargetDefined"),
                targetAchieved: t("targetAchieved"),
                exceededBy: t("exceededBy")
            });
            repDetailArea.className = "card p-4 space-y-4 bg-surface-muted/30 border border-primary/30 rounded-xl";
            repDetailArea.innerHTML = `
        <div class="flex flex-wrap items-center justify-between gap-3 border-b border-border pb-3">
          <div class="flex items-center gap-2">
            <span class="text-base font-bold text-ink">${esc(t("repDetailsTitle"))}:</span>
            <span class="font-semibold text-primary">${esc(localizedName(row.representativeNameAr, row.representativeNameEn))} (${esc(row.representativeCode)})</span>
          </div>
          <button type="button" data-close-rep-detail class="btn-secondary py-0.5 px-2 text-xs">✕</button>
        </div>

        <div class="grid grid-cols-2 sm:grid-cols-4 gap-3">
          <!-- Customers -->
          <div class="p-3 rounded-lg border border-border bg-surface space-y-1">
            <span class="text-[11px] font-medium text-ink-secondary">${esc(t("cardCustomers"))}</span>
            <div class="text-sm font-bold text-ink">${row.totalCustomersCount ?? 0}</div>
            <div class="text-[10px] text-ink-muted">${row.activeCustomersCount ?? 0} ${esc(t("activeCustomersCount"))} | ${row.inactiveCustomersCount ?? 0} ${esc(t("inactiveCustomersCount"))}</div>
          </div>

          <!-- Target, Achievement & Remaining Target -->
          <div class="p-3 rounded-lg border border-border bg-surface space-y-1">
            <span class="text-[11px] font-medium text-ink-secondary">${esc(t("target"))}</span>
            <div class="text-sm font-bold text-ink">${rowRemTarget.isTargetDefined ? formatMoney(rowRemTarget.targetAmount) : esc(rowRemTargetDisplay.valueText)}</div>
            <div class="text-[10px] ${rowRemTarget.isTargetDefined ? "text-primary font-semibold" : "text-ink-muted"}">${rowRemTarget.isTargetDefined ? `${rowRemTarget.achievementPercentage ?? 0}% ${esc(t("achievementPct"))}` : "-"}</div>
            ${rowRemTarget.isTargetDefined ? `
              <div class="text-[10px] ${rowRemTargetDisplay.isAchieved ? "text-success font-semibold" : "text-ink-secondary"}">
                ${rowRemTargetDisplay.isAchieved
                ? `${esc(rowRemTargetDisplay.valueText)}${rowRemTargetDisplay.subtext ? ` (${esc(rowRemTargetDisplay.subtext)})` : ""}`
                : `${esc(t("remainingTarget"))}: ${esc(rowRemTargetDisplay.valueText)}`}
              </div>
            ` : ""}
          </div>

          <!-- Gross Profit -->
          <div class="p-3 rounded-lg border border-border bg-surface space-y-1">
            <span class="text-[11px] font-medium text-ink-secondary">${esc(t("grossProfit"))}</span>
            <div class="text-sm font-bold text-ink">${formatMoney(row.grossProfit)}</div>
            <div class="text-[10px] text-ink-muted">${esc(t("netSales"))} - COGS</div>
          </div>

          <!-- Vehicle Expenses -->
          <div class="p-3 rounded-lg border border-border bg-surface space-y-1">
            <span class="text-[11px] font-medium text-ink-secondary">${esc(t("vehicleExpenses"))}</span>
            <div class="text-sm font-bold text-danger">${formatMoney(row.approvedVehicleExpenses)}</div>
            <div class="text-[10px] text-ink-muted">${esc(t("approved"))}</div>
          </div>

          <!-- Salary Cost -->
          <div class="p-3 rounded-lg border border-border bg-surface space-y-1">
            <span class="text-[11px] font-medium text-ink-secondary">${esc(t("salaryCost"))}</span>
            <div class="text-sm font-bold text-ink">${rowComp.isSalaryAvailable ? esc(rowCompDisplay.salaryText) : `<span class="text-xs text-ink-muted">${esc(rowCompDisplay.salaryText)}</span>`}</div>
            <div class="text-[10px] text-ink-muted">${rowComp.isSalaryAvailable ? esc(t("salaryRecordsTitle")) : "-"}</div>
          </div>

          <!-- Incentives Amount -->
          <div class="p-3 rounded-lg border border-border bg-surface space-y-1">
            <span class="text-[11px] font-medium text-ink-secondary">${esc(t("incentivesAmount"))}</span>
            <div class="text-sm font-bold text-ink">${esc(rowCompDisplay.incentivesText)}</div>
            <div class="text-[10px] text-ink-muted">${esc(t("incentivesRecordsTitle"))}</div>
          </div>

          <!-- Total Compensation -->
          <div class="p-3 rounded-lg border border-border bg-surface space-y-1">
            <span class="text-[11px] font-medium text-ink-secondary">${esc(t("totalCompensation"))}</span>
            <div class="text-sm font-bold text-ink">${rowComp.isTotalCompensationAvailable ? esc(rowCompDisplay.totalCompensationText) : `<span class="text-xs text-ink-muted">${esc(rowCompDisplay.totalCompensationText)}</span>`}</div>
            <div class="text-[10px] text-ink-muted">${rowComp.isTotalCompensationAvailable ? `${esc(t("salaryCost"))} + ${esc(t("incentivesAmount"))}` : "-"}</div>
          </div>

          <!-- Net Contribution -->
          <div class="p-3 rounded-lg border border-border bg-surface space-y-1">
            <span class="text-[11px] font-medium text-ink-secondary">${esc(t("netContribution"))}</span>
            <div class="text-sm font-bold ${row.netContribution != null && row.netContribution >= 0 ? "text-success" : "text-danger"}">${row.netContribution != null ? formatMoney(row.netContribution) : `<span class="text-xs text-ink-muted">${esc(t("dataUnavailable"))}</span>`}</div>
            <div class="text-[10px] text-ink-muted">${row.netContribution != null ? "GP - Sal - Inc - Veh" : "-"}</div>
          </div>
        </div>

        <!-- Product Performance Indicator for this Rep -->
        <div class="grid grid-cols-1 sm:grid-cols-2 gap-3 pt-1">
          <div class="p-3 rounded-lg border border-border bg-surface flex items-center justify-between text-xs">
            <div>
              <span class="text-ink-secondary font-medium block">${esc(t("topSellingProduct"))}</span>
              <span class="font-bold text-ink text-sm">${row.topSellingProductCode ? `${esc(localizedName(row.topSellingProductNameAr ?? "-", row.topSellingProductNameEn ?? "-"))} (${esc(row.topSellingProductCode)})` : "-"}</span>
            </div>
            <div class="text-end">
              <span class="text-ink-secondary text-[11px] block">${esc(t("netQty"))}</span>
              <span class="font-bold text-primary">${(row.topSellingProductNetQuantity ?? 0) > 0 ? formatQty(row.topSellingProductNetQuantity) : "-"}</span>
            </div>
          </div>

          <div class="p-3 rounded-lg border border-border bg-surface flex items-center justify-between text-xs">
            <div>
              <span class="text-ink-secondary font-medium block">${esc(t("leastSellingProduct"))}</span>
              <span class="font-bold text-ink text-sm">${row.leastSellingProductCode ? `${esc(localizedName(row.leastSellingProductNameAr ?? "-", row.leastSellingProductNameEn ?? "-"))} (${esc(row.leastSellingProductCode)})` : "-"}</span>
            </div>
            <div class="text-end">
              <span class="text-ink-secondary text-[11px] block">${esc(t("netQty"))}</span>
              <span class="font-bold text-danger">${(row.leastSellingProductNetQuantity ?? 0) > 0 ? formatQty(row.leastSellingProductNetQuantity) : "-"}</span>
            </div>
          </div>
        </div>
      `;
            repDetailArea.querySelector("[data-close-rep-detail]")?.addEventListener("click", () => {
                repDetailArea.className = "hidden";
                repDetailArea.innerHTML = "";
            });
        }
        async function loadData() {
            tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
            try {
                const res = await bridge.get(`api/v1/reports/representative-performance?${buildQuery()}`);
                const { summary, pagedRows } = res;
                // KPI Cards: existing 11 + Remaining Target + Combined Salary & Incentives Compensation
                const unassignedAmt = summary.unassignedCollectionsAmount ?? 0;
                const assignedAmt = summary.assignedCollectionsAmount ?? summary.totalCollectionsAmount;
                const collectionsSub = unassignedAmt !== 0
                    ? `${getLang() === "ar" ? "مناديب" : "Assigned"}: ${formatMoney(assignedAmt)} | ${getLang() === "ar" ? "غير محدد" : "Unassigned"}: ${formatMoney(unassignedAmt)}`
                    : undefined;
                const summaryComp = extractRepSummaryCompensation(summary);
                const summaryCompDisplay = formatRepCompensationDisplay(summaryComp, formatMoney, t("dataUnavailable"));
                const summaryRemTarget = extractRepSummaryRemainingTarget(summary);
                const summaryRemTargetDisplay = formatRepRemainingTargetDisplay(summaryRemTarget, formatMoney, {
                    noTargetDefined: t("noTargetDefined"),
                    targetAchieved: t("targetAchieved"),
                    exceededBy: t("exceededBy")
                });
                kpiArea.innerHTML = `
          ${renderKpiCard(t("kpiTotalSales"), formatMoney(summary.totalNetSales), "💰", `${summary.totalInvoicesCount} ${t("invoicesCount")}`)}
          ${renderKpiCard(t("grossSales"), formatMoney(summary.totalGrossSales), "📊")}
          ${renderKpiCard(t("discounts"), formatMoney(summary.totalDiscountsAmount), "🏷️")}
          ${renderKpiCard(t("returns"), formatMoney(summary.totalReturnsAmount), "↩️")}
          ${renderKpiCard(t("collections"), formatMoney(summary.totalCollectionsAmount), "💵", collectionsSub)}
          ${renderKpiCard(t("currentOutstandingBalance"), formatMoney(summary.totalOutstandingCustomerBalances), "⚖️", t("currentOutstandingBalanceNote"))}
          ${renderKpiCard(t("cardCustomers"), String(summary.totalCustomersCount ?? 0), "👥", `${summary.totalActiveCustomersCount ?? 0} ${t("activeCustomersCount")} | ${summary.totalInactiveCustomersCount ?? 0} ${t("inactiveCustomersCount")}`)}
          ${renderKpiCard(t("target"), summaryRemTarget.isTargetDefined ? formatMoney(summaryRemTarget.targetAmount) : t("noTargetDefined"), "🎯", summaryRemTarget.isTargetDefined && summaryRemTarget.achievementPercentage != null ? `${summaryRemTarget.achievementPercentage}% ${t("achievementPct")}` : undefined)}
          ${renderKpiCard(t("remainingTarget"), summaryRemTargetDisplay.valueText, "🏁", summaryRemTargetDisplay.subtext)}
          ${renderKpiCard(t("grossProfit"), formatMoney(summary.totalGrossProfit), "📈")}
          ${renderKpiCard(t("vehicleExpenses"), formatMoney(summary.totalApprovedVehicleExpenses), "🚗")}
          ${renderRepCompensationKpiCard(summaryCompDisplay)}
          ${renderKpiCard(t("netContribution"), summary.totalNetRepresentativeContribution != null ? formatMoney(summary.totalNetRepresentativeContribution) : t("dataUnavailable"), "💼")}
        `;
                if (pagedRows.items.length === 0) {
                    tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("empty"))}</div>`;
                    repDetailArea.className = "hidden";
                    repDetailArea.innerHTML = "";
                }
                else {
                    // If a single representative was selected via the filter dropdown, auto-show their detail panel
                    if (repSelect.value && pagedRows.items.length === 1) {
                        renderRepDetail(pagedRows.items[0]);
                    }
                    else {
                        repDetailArea.className = "hidden";
                        repDetailArea.innerHTML = "";
                    }
                    tableArea.innerHTML = `
            <table class="w-full text-start border-collapse text-xs">
              <thead>
                <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold uppercase">
                  <th class="p-2.5 text-start">${esc(t("code"))}</th>
                  <th class="p-2.5 text-start">${esc(t("rep"))}</th>
                  <th class="p-2.5 text-start">${esc(t("warehouse"))}</th>
                  <th class="p-2.5 text-end">${esc(t("invoicesCount"))}</th>
                  <th class="p-2.5 text-end">${esc(t("grossSales"))}</th>
                  <th class="p-2.5 text-end text-amber-600">${esc(t("discounts"))}</th>
                  <th class="p-2.5 text-end text-danger">${esc(t("returns"))}</th>
                  <th class="p-2.5 text-end font-bold text-primary">${esc(t("netSales"))}</th>
                  <th class="p-2.5 text-end text-success">${esc(t("collections"))}</th>
                  <th class="p-2.5 text-end text-danger" title="${esc(t("currentOutstandingBalanceNote"))}">${esc(t("currentOutstandingBalance"))}</th>
                </tr>
              </thead>
              <tbody class="divide-y divide-border">
                ${pagedRows.items
                        .map((row) => `
                    <tr class="${row.representativeId === 0 ? "bg-amber-50/40 dark:bg-amber-950/10" : ""} hover:bg-surface-muted/40 cursor-pointer" data-rep-row="${row.representativeId}">
                      <td class="p-2.5 font-medium">${esc(row.representativeCode)}</td>
                      <td class="p-2.5 font-semibold ${row.representativeId === 0 ? "text-amber-700" : "text-primary"} hover:underline">${esc(localizedName(row.representativeNameAr, row.representativeNameEn))}</td>
                      <td class="p-2.5 text-ink-muted">${esc(localizedName(row.assignedWarehouseNameAr ?? "-", row.assignedWarehouseNameEn ?? "-"))}</td>
                      <td class="p-2.5 text-end">${row.invoicesCount}</td>
                      <td class="p-2.5 text-end">${formatMoney(row.grossSales)}</td>
                      <td class="p-2.5 text-end text-amber-600">${formatMoney(row.discountsAmount)}</td>
                      <td class="p-2.5 text-end text-danger">${formatMoney(row.returnsAmount)}</td>
                      <td class="p-2.5 text-end font-bold text-primary">${formatMoney(row.netSales)}</td>
                      <td class="p-2.5 text-end text-success font-medium">${formatMoney(row.collectionsAmount)}</td>
                      <td class="p-2.5 text-end text-danger font-medium">${formatMoney(row.outstandingCustomerBalance)}</td>
                    </tr>`)
                        .join("")}
              </tbody>
            </table>
          `;
                    tableArea.querySelectorAll("[data-rep-row]").forEach((tr) => {
                        tr.addEventListener("click", () => {
                            const repId = Number(tr.dataset.repRow);
                            const found = pagedRows.items.find(r => r.representativeId === repId);
                            if (found) {
                                renderRepDetail(found);
                                repDetailArea.scrollIntoView({ behavior: "smooth", block: "nearest" });
                            }
                        });
                    });
                }
                pageBar.innerHTML = `
          <div>${pagedRows.totalCount} ${t("totalRows")} | ${t("pageOf", { page: pagedRows.pageNumber, total: Math.max(pagedRows.totalPages, 1), count: pagedRows.totalCount })}</div>
          <div class="flex items-center gap-2">
            <button type="button" data-prev class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasPreviousPage ? "disabled" : ""}>${esc(t("previous"))}</button>
            <button type="button" data-next class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasNextPage ? "disabled" : ""}>${esc(t("next"))}</button>
          </div>
        `;
                pageBar.querySelector("[data-prev]")?.addEventListener("click", () => {
                    if (pagedRows.hasPreviousPage) {
                        page--;
                        void loadData();
                    }
                });
                pageBar.querySelector("[data-next]")?.addEventListener("click", () => {
                    if (pagedRows.hasNextPage) {
                        page++;
                        void loadData();
                    }
                });
            }
            catch (err) {
                tableArea.innerHTML = `<div class="p-8 text-center text-xs text-danger">${esc(formatApiError(err))}</div>`;
            }
        }
        host.querySelector("[data-filter-btn]")?.addEventListener("click", () => {
            page = 1;
            void loadData();
        });
        bindFinancialYearReset(host, () => {
            page = 1;
            void loadData();
        });
        host.querySelector("[data-excel-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/representative-performance/export/excel?${buildQuery()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-pdf-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/representative-performance/export/pdf?${buildQuery()}&lang=${getLang()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        void loadData();
    }
    // ==========================================
    // 2. Customer Performance
    // ==========================================
    function renderCustPerformance(host) {
        let page = 1;
        let pageSize = 20;
        host.innerHTML = `
      <div class="card p-4 space-y-4 bg-surface">
        <div class="flex flex-wrap items-center gap-3">
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("fromDate"))}</label>
            <input type="date" data-from value="${esc(getFinancialYearRange(getRuntimeSettings()).fromDate)}" class="input-field py-1 text-xs" />
          </div>
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("toDate"))}</label>
            <input type="date" data-to value="${esc(getFinancialYearRange(getRuntimeSettings()).toDate)}" class="input-field py-1 text-xs" />
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[160px]">
            <label class="text-ink-secondary font-medium">${esc(t("customer"))}</label>
            <select data-cust class="input-field py-1 text-xs">
              <option value="">${esc(t("allCustomers"))}</option>
              ${customers.map((c) => `<option value="${c.id}">${esc(localizedName(c.nameAr, c.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex items-end gap-2 mt-auto">
            <button type="button" data-filter-btn class="btn-primary py-1.5 px-3 text-xs font-semibold">${esc(t("filterBtn"))}</button>
            <button type="button" data-reset-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("reset"))}</button>
            <button type="button" data-excel-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportExcel"))}</button>
            <button type="button" data-pdf-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportPdf"))}</button>
          </div>
        </div>

        <div data-kpi-area class="grid grid-cols-2 md:grid-cols-4 gap-3"></div>
        <div data-table-area class="overflow-x-auto"></div>
        <div data-page-bar class="flex items-center justify-between border-t border-border pt-3 text-xs text-ink-secondary"></div>
      </div>
    `;
        const fromInput = host.querySelector("[data-from]");
        const toInput = host.querySelector("[data-to]");
        const custSelect = host.querySelector("[data-cust]");
        const kpiArea = host.querySelector("[data-kpi-area]");
        const tableArea = host.querySelector("[data-table-area]");
        const pageBar = host.querySelector("[data-page-bar]");
        function buildQuery() {
            const q = new URLSearchParams();
            q.set("pageNumber", String(page));
            q.set("pageSize", String(pageSize));
            if (fromInput.value)
                q.set("fromDate", fromInput.value);
            if (toInput.value)
                q.set("toDate", toInput.value);
            if (custSelect.value)
                q.set("customerId", custSelect.value);
            return q.toString();
        }
        async function loadData() {
            tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
            try {
                const res = await bridge.get(`api/v1/reports/customer-performance?${buildQuery()}`);
                const { summary, pagedRows } = res;
                kpiArea.innerHTML = `
          ${renderKpiCard(t("kpiTotalPurchases"), formatMoney(summary.totalNetPurchases), "🛍️", `${summary.totalInvoicesCount} ${t("invoicesCount")}`)}
          ${renderKpiCard(t("totalPurchases"), formatMoney(summary.totalPurchases), "📈")}
          ${renderKpiCard(t("discounts"), formatMoney(summary.totalDiscountsAmount), "🏷️")}
          ${renderKpiCard(t("returns"), formatMoney(summary.totalReturnsAmount), "↩️")}
          ${renderKpiCard(t("collections"), formatMoney(summary.totalCollectionsAmount), "💵")}
          ${renderKpiCard(t("outstandingBalance"), formatMoney(summary.totalOutstandingBalance), "⚖️")}
        `;
                if (pagedRows.items.length === 0) {
                    tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("empty"))}</div>`;
                }
                else {
                    tableArea.innerHTML = `
            <table class="w-full text-start border-collapse text-xs">
              <thead>
                <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold uppercase">
                  <th class="p-2.5 text-start">${esc(t("code"))}</th>
                  <th class="p-2.5 text-start">${esc(t("customer"))}</th>
                  <th class="p-2.5 text-end">${esc(t("invoicesCount"))}</th>
                  <th class="p-2.5 text-end">${esc(t("totalPurchases"))}</th>
                  <th class="p-2.5 text-end text-amber-600">${esc(t("discounts"))}</th>
                  <th class="p-2.5 text-end text-danger">${esc(t("returns"))}</th>
                  <th class="p-2.5 text-end font-bold text-primary">${esc(t("netPurchases"))}</th>
                  <th class="p-2.5 text-end text-success">${esc(t("collections"))}</th>
                  <th class="p-2.5 text-end text-danger">${esc(t("outstandingBalance"))}</th>
                  <th class="p-2.5 text-center">${esc(t("lastPurchaseDate"))}</th>
                </tr>
              </thead>
              <tbody class="divide-y border-border">
                ${pagedRows.items
                        .map((row) => `
                    <tr class="hover:bg-surface-muted/40">
                      <td class="p-2.5 font-medium">${esc(row.customerCode)}</td>
                      <td class="p-2.5">${esc(localizedName(row.customerNameAr, row.customerNameEn))}</td>
                      <td class="p-2.5 text-end">${row.invoicesCount}</td>
                      <td class="p-2.5 text-end">${formatMoney(row.totalPurchases)}</td>
                      <td class="p-2.5 text-end text-amber-600">${formatMoney(row.discountsAmount)}</td>
                      <td class="p-2.5 text-end text-danger">${formatMoney(row.returnsAmount)}</td>
                      <td class="p-2.5 text-end font-bold text-primary">${formatMoney(row.netPurchases)}</td>
                      <td class="p-2.5 text-end text-success font-medium">${formatMoney(row.collectionsAmount)}</td>
                      <td class="p-2.5 text-end text-danger font-medium">${formatMoney(row.outstandingBalance)}</td>
                      <td class="p-2.5 text-center text-ink-muted">${formatDate(row.lastPurchaseDate)}</td>
                    </tr>`)
                        .join("")}
              </tbody>
            </table>
          `;
                }
                pageBar.innerHTML = `
          <div>${pagedRows.totalCount} ${t("totalRows")} | ${t("pageOf", { page: pagedRows.pageNumber, total: Math.max(pagedRows.totalPages, 1), count: pagedRows.totalCount })}</div>
          <div class="flex items-center gap-2">
            <button type="button" data-prev class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasPreviousPage ? "disabled" : ""}>${esc(t("previous"))}</button>
            <button type="button" data-next class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasNextPage ? "disabled" : ""}>${esc(t("next"))}</button>
          </div>
        `;
                pageBar.querySelector("[data-prev]")?.addEventListener("click", () => {
                    if (pagedRows.hasPreviousPage) {
                        page--;
                        void loadData();
                    }
                });
                pageBar.querySelector("[data-next]")?.addEventListener("click", () => {
                    if (pagedRows.hasNextPage) {
                        page++;
                        void loadData();
                    }
                });
            }
            catch (err) {
                tableArea.innerHTML = `<div class="p-8 text-center text-xs text-danger">${esc(formatApiError(err))}</div>`;
            }
        }
        host.querySelector("[data-filter-btn]")?.addEventListener("click", () => {
            page = 1;
            void loadData();
        });
        bindFinancialYearReset(host, () => {
            page = 1;
            void loadData();
        });
        host.querySelector("[data-excel-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/customer-performance/export/excel?${buildQuery()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-pdf-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/customer-performance/export/pdf?${buildQuery()}&lang=${getLang()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        void loadData();
    }
    // ==========================================
    // 3. Product Performance
    // ==========================================
    function renderProdPerformance(host) {
        let page = 1;
        let pageSize = 20;
        host.innerHTML = `
      <div class="card p-4 space-y-4 bg-surface">
        <div class="flex flex-wrap items-center gap-3">
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("fromDate"))}</label>
            <input type="date" data-from value="${esc(getFinancialYearRange(getRuntimeSettings()).fromDate)}" class="input-field py-1 text-xs" />
          </div>
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("toDate"))}</label>
            <input type="date" data-to value="${esc(getFinancialYearRange(getRuntimeSettings()).toDate)}" class="input-field py-1 text-xs" />
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[150px]">
            <label class="text-ink-secondary font-medium">${esc(t("category"))}</label>
            <select data-cat class="input-field py-1 text-xs">
              <option value="">${esc(t("allCategories"))}</option>
              ${categories.map((c) => `<option value="${c.id}">${esc(localizedName(c.nameAr, c.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[150px]">
            <label class="text-ink-secondary font-medium">${esc(t("product"))}</label>
            <select data-prod class="input-field py-1 text-xs">
              <option value="">${esc(t("allProducts"))}</option>
              ${products.map((p) => `<option value="${p.id}">${esc(localizedName(p.nameAr, p.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[150px]">
            <label class="text-ink-secondary font-medium">${esc(t("warehouse"))}</label>
            <select data-wh class="input-field py-1 text-xs">
              <option value="">${esc(t("allWarehouses"))}</option>
              ${warehouses.map((w) => `<option value="${w.id}">${esc(localizedName(w.nameAr, w.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex items-end gap-2 mt-auto">
            <button type="button" data-filter-btn class="btn-primary py-1.5 px-3 text-xs font-semibold">${esc(t("filterBtn"))}</button>
            <button type="button" data-reset-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("reset"))}</button>
            <button type="button" data-excel-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportExcel"))}</button>
            <button type="button" data-pdf-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportPdf"))}</button>
            <button type="button" data-print-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">🖨️ ${esc(t("printReport"))}</button>
          </div>
        </div>

        <div data-kpi-area class="grid grid-cols-2 md:grid-cols-5 gap-3"></div>
        <div data-table-area class="overflow-x-auto"></div>
        <div data-page-bar class="flex items-center justify-between border-t border-border pt-3 text-xs text-ink-secondary"></div>
      </div>
    `;
        const fromInput = host.querySelector("[data-from]");
        const toInput = host.querySelector("[data-to]");
        const catSelect = host.querySelector("[data-cat]");
        const prodSelect = host.querySelector("[data-prod]");
        const whSelect = host.querySelector("[data-wh]");
        const kpiArea = host.querySelector("[data-kpi-area]");
        const tableArea = host.querySelector("[data-table-area]");
        const pageBar = host.querySelector("[data-page-bar]");
        function buildQuery() {
            const q = new URLSearchParams();
            q.set("pageNumber", String(page));
            q.set("pageSize", String(pageSize));
            if (fromInput.value)
                q.set("fromDate", fromInput.value);
            if (toInput.value)
                q.set("toDate", toInput.value);
            if (catSelect.value)
                q.set("categoryId", catSelect.value);
            if (prodSelect.value)
                q.set("productId", prodSelect.value);
            if (whSelect.value)
                q.set("warehouseId", whSelect.value);
            return q.toString();
        }
        async function openRepBreakdown(productId, prodName) {
            const q = new URLSearchParams();
            if (fromInput.value)
                q.set("fromDate", fromInput.value);
            if (toInput.value)
                q.set("toDate", toInput.value);
            if (whSelect.value)
                q.set("warehouseId", whSelect.value);
            openModal({
                title: `${t("repBreakdownTitle")} - ${prodName}`,
                maxWidthClass: "max-w-4xl",
                bodyHtml: `
          <div data-modal-loading class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>
          <div data-modal-content class="hidden overflow-x-auto"></div>
        `,
                footerHtml: `
          <button type="button" data-modal-print class="btn-secondary py-1 px-3 text-xs">🖨️ ${esc(t("printReport"))}</button>
          <button type="button" data-modal-close-btn class="btn-primary py-1 px-3 text-xs">${esc(t("cancel"))}</button>
        `,
                onMount: (modalEl, close) => {
                    modalEl.querySelector("[data-modal-close-btn]")?.addEventListener("click", close);
                    const loadingEl = modalEl.querySelector("[data-modal-loading]");
                    const contentEl = modalEl.querySelector("[data-modal-content]");
                    const printBtn = modalEl.querySelector("[data-modal-print]");
                    let breakdownItems = [];
                    bridge.get(`api/v1/reports/product-performance/${productId}/reps?${q.toString()}`)
                        .then((items) => {
                        breakdownItems = items;
                        loadingEl.classList.add("hidden");
                        contentEl.classList.remove("hidden");
                        if (items.length === 0) {
                            contentEl.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("empty"))}</div>`;
                            return;
                        }
                        contentEl.innerHTML = `
                <table class="w-full text-start border-collapse text-xs">
                  <thead>
                    <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold uppercase">
                      <th class="p-2.5 text-start">${esc(t("rep"))}</th>
                      <th class="p-2.5 text-end">${esc(t("grossSoldQty"))}</th>
                      <th class="p-2.5 text-end text-danger">${esc(t("returnedQty"))}</th>
                      <th class="p-2.5 text-end font-bold">${esc(t("netSoldQty"))}</th>
                      <th class="p-2.5 text-end font-medium">${esc(t("grossSalesAmount"))}</th>
                      <th class="p-2.5 text-end text-danger">${esc(t("returnedAmount"))}</th>
                      <th class="p-2.5 text-end font-bold text-success">${esc(t("netSalesAmount"))}</th>
                      <th class="p-2.5 text-center">${esc(t("invoicesCount"))}</th>
                      <th class="p-2.5 text-end font-semibold text-primary">${esc(t("salesPercentage"))}</th>
                    </tr>
                  </thead>
                  <tbody class="divide-y border-border">
                    ${items
                            .map((item) => `
                        <tr class="hover:bg-surface-muted/40">
                          <td class="p-2.5 font-medium">
                            ${item.salesRepresentativeId ? `<span class="text-ink-muted me-1 font-mono">${esc(item.salesRepresentativeCode ?? "")}</span>` : ""}
                            <span>${esc(localizedName(item.salesRepresentativeNameAr, item.salesRepresentativeNameEn))}</span>
                          </td>
                          <td class="p-2.5 text-end">${formatQty(item.grossSoldQuantity)}</td>
                          <td class="p-2.5 text-end text-danger">${formatQty(item.returnedQuantity)}</td>
                          <td class="p-2.5 text-end font-bold text-ink">${formatQty(item.netSoldQuantity)}</td>
                          <td class="p-2.5 text-end font-medium">${formatMoney(item.grossSalesAmount)}</td>
                          <td class="p-2.5 text-end text-danger">${formatMoney(item.returnedAmount)}</td>
                          <td class="p-2.5 text-end font-bold text-success">${formatMoney(item.netSalesAmount)}</td>
                          <td class="p-2.5 text-center font-mono">${item.invoiceCount}</td>
                          <td class="p-2.5 text-end">
                            <span class="inline-flex items-center px-2 py-0.5 rounded-full text-xs font-semibold ${item.salesPercentage > 0 ? "bg-primary/10 text-primary" : "bg-surface-muted text-ink-muted"}">
                              ${item.salesPercentage.toFixed(1)}%
                            </span>
                          </td>
                        </tr>`)
                            .join("")}
                  </tbody>
                  <tfoot>
                    <tr class="border-t-2 border-border font-bold bg-surface-muted/50 text-ink">
                      <td class="p-2.5">${esc(t("total") || "Total")}</td>
                      <td class="p-2.5 text-end">${formatQty(items.reduce((s, x) => s + x.grossSoldQuantity, 0))}</td>
                      <td class="p-2.5 text-end text-danger">${formatQty(items.reduce((s, x) => s + x.returnedQuantity, 0))}</td>
                      <td class="p-2.5 text-end">${formatQty(items.reduce((s, x) => s + x.netSoldQuantity, 0))}</td>
                      <td class="p-2.5 text-end">${formatMoney(items.reduce((s, x) => s + x.grossSalesAmount, 0))}</td>
                      <td class="p-2.5 text-end text-danger">${formatMoney(items.reduce((s, x) => s + x.returnedAmount, 0))}</td>
                      <td class="p-2.5 text-end text-success">${formatMoney(items.reduce((s, x) => s + x.netSalesAmount, 0))}</td>
                      <td class="p-2.5 text-center">${items.reduce((s, x) => s + x.invoiceCount, 0)}</td>
                      <td class="p-2.5 text-end font-semibold text-primary">100%</td>
                    </tr>
                  </tfoot>
                </table>
              `;
                    })
                        .catch((err) => {
                        loadingEl.classList.add("hidden");
                        contentEl.classList.remove("hidden");
                        contentEl.innerHTML = `<div class="p-8 text-center text-xs text-danger">${esc(formatApiError(err))}</div>`;
                    });
                    printBtn.addEventListener("click", () => {
                        if (breakdownItems.length === 0)
                            return;
                        const isRtl = getLang() === "ar";
                        const dateStr = new Date().toLocaleDateString(isRtl ? "ar-EG" : "en-US");
                        const printHtmlStr = `
              <div dir="${isRtl ? "rtl" : "ltr"}" style="font-family: system-ui, sans-serif; padding: 20px; color: #1e293b;">
                <div style="border-bottom: 2px solid #e2e8f0; padding-bottom: 12px; margin-bottom: 16px;">
                  <h2 style="margin: 0; font-size: 18px;">${esc(t("repBreakdownTitle"))}</h2>
                  <div style="font-size: 14px; font-weight: 600; color: #475569; margin-top: 4px;">${esc(prodName)}</div>
                  <div style="font-size: 11px; color: #64748b; margin-top: 4px;">${dateStr}</div>
                </div>
                <table style="width: 100%; border-collapse: collapse; font-size: 11px; text-align: ${isRtl ? "right" : "left"};">
                  <thead>
                    <tr style="background-color: #f1f5f9; border-bottom: 2px solid #cbd5e1;">
                      <th style="padding: 8px;">${esc(t("rep"))}</th>
                      <th style="padding: 8px; text-align: right;">${esc(t("grossSoldQty"))}</th>
                      <th style="padding: 8px; text-align: right;">${esc(t("returnedQty"))}</th>
                      <th style="padding: 8px; text-align: right;">${esc(t("netSoldQty"))}</th>
                      <th style="padding: 8px; text-align: right;">${esc(t("grossSalesAmount"))}</th>
                      <th style="padding: 8px; text-align: right;">${esc(t("returnedAmount"))}</th>
                      <th style="padding: 8px; text-align: right;">${esc(t("netSalesAmount"))}</th>
                      <th style="padding: 8px; text-align: center;">${esc(t("invoicesCount"))}</th>
                      <th style="padding: 8px; text-align: right;">${esc(t("salesPercentage"))}</th>
                    </tr>
                  </thead>
                  <tbody>
                    ${breakdownItems.map((item) => `
                      <tr style="border-bottom: 1px solid #e2e8f0;">
                        <td style="padding: 8px;">${esc(localizedName(item.salesRepresentativeNameAr, item.salesRepresentativeNameEn))}</td>
                        <td style="padding: 8px; text-align: right;">${formatQty(item.grossSoldQuantity)}</td>
                        <td style="padding: 8px; text-align: right;">${formatQty(item.returnedQuantity)}</td>
                        <td style="padding: 8px; text-align: right; font-weight: bold;">${formatQty(item.netSoldQuantity)}</td>
                        <td style="padding: 8px; text-align: right;">${formatMoney(item.grossSalesAmount)}</td>
                        <td style="padding: 8px; text-align: right;">${formatMoney(item.returnedAmount)}</td>
                        <td style="padding: 8px; text-align: right; font-weight: bold;">${formatMoney(item.netSalesAmount)}</td>
                        <td style="padding: 8px; text-align: center;">${item.invoiceCount}</td>
                        <td style="padding: 8px; text-align: right; font-weight: bold;">${item.salesPercentage.toFixed(1)}%</td>
                      </tr>
                    `).join("")}
                  </tbody>
                </table>
              </div>
            `;
                        printHtml(printHtmlStr, `${prodName} - Representative Breakdown`);
                    });
                }
            });
        }
        async function loadData() {
            tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
            try {
                const res = await bridge.get(`api/v1/reports/product-performance?${buildQuery()}`);
                const { summary, pagedRows } = res;
                kpiArea.innerHTML = `
          ${renderKpiCard(t("qtySold"), formatQty(summary.totalQuantitySold), "📦")}
          ${renderKpiCard(t("salesValue"), formatMoney(summary.totalSalesValue), "💵")}
          ${renderKpiCard(t("cogs"), formatMoney(summary.totalCostOfGoodsSold), "🏷️")}
          ${renderKpiCard(t("grossProfit"), formatMoney(summary.totalGrossProfit), "📈")}
          ${renderKpiCard(t("marginPct"), `${summary.overallProfitMarginPercentage.toFixed(1)}%`, "🎯")}
        `;
                if (pagedRows.items.length === 0) {
                    tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("empty"))}</div>`;
                }
                else {
                    tableArea.innerHTML = `
            <table class="w-full text-start border-collapse text-xs">
              <thead>
                <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold uppercase">
                  <th class="p-2.5 text-center">${esc(t("rank"))}</th>
                  <th class="p-2.5 text-start">${esc(t("code"))}</th>
                  <th class="p-2.5 text-start">${esc(t("product"))}</th>
                  <th class="p-2.5 text-start">${esc(t("category"))}</th>
                  <th class="p-2.5 text-start">${esc(t("topSalesRepresentative"))}</th>
                  <th class="p-2.5 text-end">${esc(t("representativeSoldQuantity"))}</th>
                  <th class="p-2.5 text-end">${esc(t("qtySold"))}</th>
                  <th class="p-2.5 text-end font-medium">${esc(t("salesValue"))}</th>
                  <th class="p-2.5 text-end text-ink-muted">${esc(t("cogs"))}</th>
                  <th class="p-2.5 text-end font-bold text-success">${esc(t("grossProfit"))}</th>
                  <th class="p-2.5 text-end font-semibold text-primary">${esc(t("marginPct"))}</th>
                  <th class="p-2.5 text-center">${esc(t("actions") || "Actions")}</th>
                </tr>
              </thead>
              <tbody class="divide-y border-border">
                ${pagedRows.items
                        .map((row) => {
                        const topRepName = row.topSalesRepresentativeNameAr || row.topSalesRepresentativeNameEn
                            ? localizedName(row.topSalesRepresentativeNameAr ?? "", row.topSalesRepresentativeNameEn ?? "")
                            : "-";
                        const repQty = row.topRepresentativeSoldQuantity ?? 0;
                        const topRepQty = repQty > 0 ? formatQty(repQty) : "-";
                        const prodName = localizedName(row.productNameAr, row.productNameEn);
                        return `
                      <tr class="hover:bg-surface-muted/40">
                        <td class="p-2.5 text-center font-bold text-ink-muted">#${row.profitabilityRank}</td>
                        <td class="p-2.5 font-medium">${esc(row.productCode)}</td>
                        <td class="p-2.5">
                          <button type="button" data-rep-details="${row.productId}" data-prod-name="${esc(prodName)}" class="text-primary hover:underline font-medium text-start">
                            ${esc(prodName)}
                          </button>
                        </td>
                        <td class="p-2.5 text-ink-muted">${esc(localizedName(row.categoryNameAr ?? "-", row.categoryNameEn ?? "-"))}</td>
                        <td class="p-2.5 font-medium text-ink-secondary">
                          ${row.topSalesRepresentativeCode ? `<span class="font-mono text-ink-muted me-1">${esc(row.topSalesRepresentativeCode)}</span>` : ""}
                          <span>${esc(topRepName)}</span>
                        </td>
                        <td class="p-2.5 text-end font-semibold ${repQty > 0 ? "text-primary" : "text-ink-muted"}">${topRepQty}</td>
                        <td class="p-2.5 text-end">${formatQty(row.quantitySold)}</td>
                        <td class="p-2.5 text-end font-medium">${formatMoney(row.salesValue)}</td>
                        <td class="p-2.5 text-end text-ink-muted">${formatMoney(row.costOfGoodsSold)}</td>
                        <td class="p-2.5 text-end font-bold text-success">${formatMoney(row.grossProfit)}</td>
                        <td class="p-2.5 text-end font-semibold text-primary">${row.profitMarginPercentage.toFixed(1)}%</td>
                        <td class="p-2.5 text-center">
                          <button type="button" data-rep-details="${row.productId}" data-prod-name="${esc(prodName)}" class="btn-secondary py-1 px-2 text-[11px] whitespace-nowrap" title="${esc(t("viewReps"))}">
                            👥 ${esc(t("viewReps"))}
                          </button>
                        </td>
                      </tr>`;
                    })
                        .join("")}
              </tbody>
            </table>
          `;
                    tableArea.querySelectorAll("[data-rep-details]").forEach((btn) => {
                        btn.addEventListener("click", () => {
                            const pid = Number(btn.dataset.repDetails);
                            const pname = btn.dataset.prodName || "";
                            void openRepBreakdown(pid, pname);
                        });
                    });
                }
                pageBar.innerHTML = `
          <div>${pagedRows.totalCount} ${t("totalRows")} | ${t("pageOf", { page: pagedRows.pageNumber, total: Math.max(pagedRows.totalPages, 1), count: pagedRows.totalCount })}</div>
          <div class="flex items-center gap-2">
            <button type="button" data-prev class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasPreviousPage ? "disabled" : ""}>${esc(t("previous"))}</button>
            <button type="button" data-next class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasNextPage ? "disabled" : ""}>${esc(t("next"))}</button>
          </div>
        `;
                pageBar.querySelector("[data-prev]")?.addEventListener("click", () => {
                    if (pagedRows.hasPreviousPage) {
                        page--;
                        void loadData();
                    }
                });
                pageBar.querySelector("[data-next]")?.addEventListener("click", () => {
                    if (pagedRows.hasNextPage) {
                        page++;
                        void loadData();
                    }
                });
            }
            catch (err) {
                tableArea.innerHTML = `<div class="p-8 text-center text-xs text-danger">${esc(formatApiError(err))}</div>`;
            }
        }
        host.querySelector("[data-filter-btn]")?.addEventListener("click", () => {
            page = 1;
            void loadData();
        });
        bindFinancialYearReset(host, () => {
            page = 1;
            void loadData();
        });
        host.querySelector("[data-excel-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/product-performance/export/excel?${buildQuery()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-pdf-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/product-performance/export/pdf?${buildQuery()}&lang=${getLang()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-print-btn]")?.addEventListener("click", async () => {
            try {
                const res = await bridge.get(`api/v1/reports/product-performance?${buildQuery()}&pageSize=10000`);
                const isRtl = getLang() === "ar";
                const dateStr = new Date().toLocaleDateString(isRtl ? "ar-EG" : "en-US");
                const rows = res.pagedRows.items;
                const printHtmlStr = `
          <div dir="${isRtl ? "rtl" : "ltr"}" style="font-family: system-ui, sans-serif; padding: 20px; color: #1e293b;">
            <div style="border-bottom: 2px solid #e2e8f0; padding-bottom: 12px; margin-bottom: 16px;">
              <h2 style="margin: 0; font-size: 18px;">${esc(t("tabProdPerformance"))}</h2>
              <div style="font-size: 11px; color: #64748b; margin-top: 4px;">${dateStr}</div>
              <div style="display: flex; gap: 20px; margin-top: 10px; font-size: 12px;">
                <div><strong>${esc(t("qtySold"))}:</strong> ${formatQty(res.summary.totalQuantitySold)}</div>
                <div><strong>${esc(t("salesValue"))}:</strong> ${formatMoney(res.summary.totalSalesValue)}</div>
                <div><strong>${esc(t("grossProfit"))}:</strong> ${formatMoney(res.summary.totalGrossProfit)}</div>
                <div><strong>${esc(t("marginPct"))}:</strong> ${res.summary.overallProfitMarginPercentage.toFixed(1)}%</div>
              </div>
            </div>
            <table style="width: 100%; border-collapse: collapse; font-size: 10px; text-align: ${isRtl ? "right" : "left"};">
              <thead>
                <tr style="background-color: #f1f5f9; border-bottom: 2px solid #cbd5e1;">
                  <th style="padding: 6px; text-align: center;">${esc(t("rank"))}</th>
                  <th style="padding: 6px;">${esc(t("code"))}</th>
                  <th style="padding: 6px;">${esc(t("product"))}</th>
                  <th style="padding: 6px;">${esc(t("category"))}</th>
                  <th style="padding: 6px;">${esc(t("topSalesRepresentative"))}</th>
                  <th style="padding: 6px; text-align: right;">${esc(t("representativeSoldQuantity"))}</th>
                  <th style="padding: 6px; text-align: right;">${esc(t("qtySold"))}</th>
                  <th style="padding: 6px; text-align: right;">${esc(t("salesValue"))}</th>
                  <th style="padding: 6px; text-align: right;">${esc(t("cogs"))}</th>
                  <th style="padding: 6px; text-align: right;">${esc(t("grossProfit"))}</th>
                  <th style="padding: 6px; text-align: right;">${esc(t("marginPct"))}</th>
                </tr>
              </thead>
              <tbody>
                ${rows.map((row) => `
                  <tr style="border-bottom: 1px solid #e2e8f0;">
                    <td style="padding: 6px; text-align: center;">#${row.profitabilityRank}</td>
                    <td style="padding: 6px;">${esc(row.productCode)}</td>
                    <td style="padding: 6px;">${esc(localizedName(row.productNameAr, row.productNameEn))}</td>
                    <td style="padding: 6px;">${esc(localizedName(row.categoryNameAr ?? "-", row.categoryNameEn ?? "-"))}</td>
                    <td style="padding: 6px;">${esc(row.topSalesRepresentativeNameAr || row.topSalesRepresentativeNameEn ? localizedName(row.topSalesRepresentativeNameAr ?? "", row.topSalesRepresentativeNameEn ?? "") : "-")}</td>
                    <td style="padding: 6px; text-align: right;">${(row.topRepresentativeSoldQuantity ?? 0) > 0 ? formatQty(row.topRepresentativeSoldQuantity ?? 0) : "-"}</td>
                    <td style="padding: 6px; text-align: right;">${formatQty(row.quantitySold)}</td>
                    <td style="padding: 6px; text-align: right;">${formatMoney(row.salesValue)}</td>
                    <td style="padding: 6px; text-align: right;">${formatMoney(row.costOfGoodsSold)}</td>
                    <td style="padding: 6px; text-align: right; font-weight: bold;">${formatMoney(row.grossProfit)}</td>
                    <td style="padding: 6px; text-align: right;">${row.profitMarginPercentage.toFixed(1)}%</td>
                  </tr>
                `).join("")}
              </tbody>
            </table>
          </div>
        `;
                printHtml(printHtmlStr, "Product Performance Report");
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        void loadData();
    }
    // ==========================================
    // 3b. Non-Selling Products Report
    // ==========================================
    function renderNonSellingProducts(host) {
        let page = 1;
        let pageSize = 20;
        host.innerHTML = `
      <div class="card p-4 space-y-4 bg-surface">
        <div class="flex flex-wrap items-center gap-3">
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("reportType"))}</label>
            <select data-type class="input-field py-1 text-xs font-semibold">
              <option value="1">${esc(t("notSoldDuringPeriod"))}</option>
              <option value="2">${esc(t("neverSold"))}</option>
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs" data-date-range-container>
            <div class="flex items-center gap-2">
              <div class="flex flex-col gap-1 text-xs">
                <label class="text-ink-secondary font-medium">${esc(t("fromDate"))}</label>
                <input type="date" data-from value="${esc(getFinancialYearRange(getRuntimeSettings()).fromDate)}" class="input-field py-1 text-xs" />
              </div>
              <div class="flex flex-col gap-1 text-xs">
                <label class="text-ink-secondary font-medium">${esc(t("toDate"))}</label>
                <input type="date" data-to value="${esc(getFinancialYearRange(getRuntimeSettings()).toDate)}" class="input-field py-1 text-xs" />
              </div>
            </div>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[150px]">
            <label class="text-ink-secondary font-medium">${esc(t("category"))}</label>
            <select data-cat class="input-field py-1 text-xs">
              <option value="">${esc(t("allCategories"))}</option>
              ${categories.map((c) => `<option value="${c.id}">${esc(localizedName(c.nameAr, c.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[150px]">
            <label class="text-ink-secondary font-medium">${esc(t("warehouse"))}</label>
            <select data-wh class="input-field py-1 text-xs">
              <option value="">${esc(t("allWarehouses"))}</option>
              ${warehouses.map((w) => `<option value="${w.id}">${esc(localizedName(w.nameAr, w.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[120px]">
            <label class="text-ink-secondary font-medium">${esc(t("productStatus"))}</label>
            <select data-status class="input-field py-1 text-xs">
              <option value="">${esc(t("allStatuses"))}</option>
              <option value="true">${esc(t("active") || "Active")}</option>
              <option value="false">${esc(t("inactive") || "Inactive")}</option>
            </select>
          </div>
          <div class="flex items-end gap-2 mt-auto">
            <button type="button" data-filter-btn class="btn-primary py-1.5 px-3 text-xs font-semibold">${esc(t("filterBtn"))}</button>
            <button type="button" data-reset-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("reset"))}</button>
            <button type="button" data-excel-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportExcel"))}</button>
            <button type="button" data-pdf-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportPdf"))}</button>
            <button type="button" data-print-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">🖨️ ${esc(t("printReport"))}</button>
          </div>
        </div>

        <div data-kpi-area class="grid grid-cols-2 md:grid-cols-4 gap-3"></div>
        <div data-table-area class="overflow-x-auto"></div>
        <div data-page-bar class="flex items-center justify-between border-t border-border pt-3 text-xs text-ink-secondary"></div>
      </div>
    `;
        const typeSelect = host.querySelector("[data-type]");
        const fromInput = host.querySelector("[data-from]");
        const toInput = host.querySelector("[data-to]");
        const catSelect = host.querySelector("[data-cat]");
        const whSelect = host.querySelector("[data-wh]");
        const statusSelect = host.querySelector("[data-status]");
        const kpiArea = host.querySelector("[data-kpi-area]");
        const tableArea = host.querySelector("[data-table-area]");
        const pageBar = host.querySelector("[data-page-bar]");
        function buildQuery() {
            const q = new URLSearchParams();
            q.set("pageNumber", String(page));
            q.set("pageSize", String(pageSize));
            q.set("reportType", typeSelect.value);
            if (fromInput.value)
                q.set("fromDate", fromInput.value);
            if (toInput.value)
                q.set("toDate", toInput.value);
            if (catSelect.value)
                q.set("categoryId", catSelect.value);
            if (whSelect.value)
                q.set("warehouseId", whSelect.value);
            if (statusSelect.value)
                q.set("isActive", statusSelect.value);
            return q.toString();
        }
        async function loadData() {
            tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
            try {
                const res = await bridge.get(`api/v1/reports/non-selling-products?${buildQuery()}`);
                const { summary, pagedRows } = res;
                kpiArea.innerHTML = `
          ${renderKpiCard(t("totalNonSellingProducts"), String(summary.totalNonSellingProducts), "🛑")}
          ${renderKpiCard(t("totalStagnantStock"), formatQty(summary.totalCurrentStock), "📦")}
        `;
                if (pagedRows.items.length === 0) {
                    tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("empty"))}</div>`;
                }
                else {
                    tableArea.innerHTML = `
            <table class="w-full text-start border-collapse text-xs">
              <thead>
                <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold uppercase">
                  <th class="p-2.5 text-start">${esc(t("code"))}</th>
                  <th class="p-2.5 text-start">${esc(t("product"))}</th>
                  <th class="p-2.5 text-start">${esc(t("category"))}</th>
                  <th class="p-2.5 text-start">${esc(t("unit") || "Unit")}</th>
                  <th class="p-2.5 text-end font-bold">${esc(t("currentStock"))}</th>
                  <th class="p-2.5 text-center">${esc(t("lastSaleDate"))}</th>
                  <th class="p-2.5 text-end font-medium">${esc(t("lastSalePrice"))}</th>
                </tr>
              </thead>
              <tbody class="divide-y border-border">
                ${pagedRows.items
                        .map((row) => `
                    <tr class="hover:bg-surface-muted/40">
                      <td class="p-2.5 font-medium font-mono">${esc(row.productCode)}</td>
                      <td class="p-2.5 font-semibold text-ink">${esc(localizedName(row.productNameAr, row.productNameEn))}</td>
                      <td class="p-2.5 text-ink-muted">${esc(localizedName(row.categoryNameAr ?? "-", row.categoryNameEn ?? "-"))}</td>
                      <td class="p-2.5 text-ink-muted">${esc(localizedName(row.baseUnitNameAr ?? "-", row.baseUnitNameEn ?? "-"))}</td>
                      <td class="p-2.5 text-end font-bold ${row.currentStock > 0 ? "text-primary" : "text-ink-muted"}">${formatQty(row.currentStock)}</td>
                      <td class="p-2.5 text-center">
                        ${row.lastSaleDate ? formatDate(row.lastSaleDate) : `<span class="inline-flex items-center px-2 py-0.5 rounded-full text-[10px] font-semibold bg-amber-500/10 text-amber-600">${esc(t("neverSoldBadge"))}</span>`}
                      </td>
                      <td class="p-2.5 text-end font-medium">${row.lastSalePrice != null ? formatMoney(row.lastSalePrice) : "-"}</td>
                    </tr>`)
                        .join("")}
              </tbody>
            </table>
          `;
                }
                pageBar.innerHTML = `
          <div>${pagedRows.totalCount} ${t("totalRows")} | ${t("pageOf", { page: pagedRows.pageNumber, total: Math.max(pagedRows.totalPages, 1), count: pagedRows.totalCount })}</div>
          <div class="flex items-center gap-2">
            <button type="button" data-prev class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasPreviousPage ? "disabled" : ""}>${esc(t("previous"))}</button>
            <button type="button" data-next class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasNextPage ? "disabled" : ""}>${esc(t("next"))}</button>
          </div>
        `;
                pageBar.querySelector("[data-prev]")?.addEventListener("click", () => {
                    if (pagedRows.hasPreviousPage) {
                        page--;
                        void loadData();
                    }
                });
                pageBar.querySelector("[data-next]")?.addEventListener("click", () => {
                    if (pagedRows.hasNextPage) {
                        page++;
                        void loadData();
                    }
                });
            }
            catch (err) {
                tableArea.innerHTML = `<div class="p-8 text-center text-xs text-danger">${esc(formatApiError(err))}</div>`;
            }
        }
        host.querySelector("[data-filter-btn]")?.addEventListener("click", () => {
            page = 1;
            void loadData();
        });
        bindFinancialYearReset(host, () => {
            page = 1;
            void loadData();
        });
        typeSelect.addEventListener("change", () => {
            page = 1;
            void loadData();
        });
        host.querySelector("[data-excel-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/non-selling-products/export/excel?${buildQuery()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-pdf-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/non-selling-products/export/pdf?${buildQuery()}&lang=${getLang()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-print-btn]")?.addEventListener("click", async () => {
            try {
                const res = await bridge.get(`api/v1/reports/non-selling-products?${buildQuery()}&pageSize=10000`);
                const isRtl = getLang() === "ar";
                const dateStr = new Date().toLocaleDateString(isRtl ? "ar-EG" : "en-US");
                const rows = res.pagedRows.items;
                const reportModeText = typeSelect.value === "2" ? t("neverSold") : t("notSoldDuringPeriod");
                const printHtmlStr = `
          <div dir="${isRtl ? "rtl" : "ltr"}" style="font-family: system-ui, sans-serif; padding: 20px; color: #1e293b;">
            <div style="border-bottom: 2px solid #e2e8f0; padding-bottom: 12px; margin-bottom: 16px;">
              <h2 style="margin: 0; font-size: 18px;">${esc(t("tabNonSellingProducts"))} - ${esc(reportModeText)}</h2>
              <div style="font-size: 11px; color: #64748b; margin-top: 4px;">${dateStr}</div>
              <div style="display: flex; gap: 20px; margin-top: 10px; font-size: 12px;">
                <div><strong>${esc(t("totalNonSellingProducts"))}:</strong> ${res.summary.totalNonSellingProducts}</div>
                <div><strong>${esc(t("totalStagnantStock"))}:</strong> ${formatQty(res.summary.totalCurrentStock)}</div>
              </div>
            </div>
            <table style="width: 100%; border-collapse: collapse; font-size: 10px; text-align: ${isRtl ? "right" : "left"};">
              <thead>
                <tr style="background-color: #f1f5f9; border-bottom: 2px solid #cbd5e1;">
                  <th style="padding: 6px;">${esc(t("code"))}</th>
                  <th style="padding: 6px;">${esc(t("product"))}</th>
                  <th style="padding: 6px;">${esc(t("category"))}</th>
                  <th style="padding: 6px;">${esc(t("unit") || "Unit")}</th>
                  <th style="padding: 6px; text-align: right;">${esc(t("currentStock"))}</th>
                  <th style="padding: 6px; text-align: center;">${esc(t("lastSaleDate"))}</th>
                  <th style="padding: 6px; text-align: right;">${esc(t("lastSalePrice"))}</th>
                </tr>
              </thead>
              <tbody>
                ${rows.map((row) => `
                  <tr style="border-bottom: 1px solid #e2e8f0;">
                    <td style="padding: 6px; font-family: monospace;">${esc(row.productCode)}</td>
                    <td style="padding: 6px;">${esc(localizedName(row.productNameAr, row.productNameEn))}</td>
                    <td style="padding: 6px;">${esc(localizedName(row.categoryNameAr ?? "-", row.categoryNameEn ?? "-"))}</td>
                    <td style="padding: 6px;">${esc(localizedName(row.baseUnitNameAr ?? "-", row.baseUnitNameEn ?? "-"))}</td>
                    <td style="padding: 6px; text-align: right; font-weight: bold;">${formatQty(row.currentStock)}</td>
                    <td style="padding: 6px; text-align: center;">${row.lastSaleDate ? formatDate(row.lastSaleDate) : esc(t("neverSoldBadge"))}</td>
                    <td style="padding: 6px; text-align: right;">${row.lastSalePrice != null ? formatMoney(row.lastSalePrice) : "-"}</td>
                  </tr>
                `).join("")}
              </tbody>
            </table>
          </div>
        `;
                printHtml(printHtmlStr, "Non-Selling Products Report");
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        void loadData();
    }
    function renderPaymentTypeBadge(pt) {
        const label = pt === 1 ? t("cashPayment") : pt === 2 ? t("creditPayment") : pt === 3 ? t("partialPayment") : String(pt);
        const cls = pt === 1 ? "bg-emerald-100 text-emerald-800" : pt === 2 ? "bg-blue-100 text-blue-800" : "bg-amber-100 text-amber-800";
        return `<span class="inline-flex rounded-full px-2 py-0.5 text-[10px] font-semibold ${cls}">${esc(label)}</span>`;
    }
    function renderPaymentStatusBadge(status) {
        const label = status === "Paid" ? t("paid") : status === "PartiallyPaid" ? t("partiallyPaid") : t("unpaid");
        const cls = status === "Paid" ? "bg-success-soft text-success" : status === "PartiallyPaid" ? "bg-amber-100 text-amber-800" : "bg-red-100 text-danger";
        return `<span class="inline-flex rounded-full px-2 py-0.5 text-[10px] font-semibold ${cls}">${esc(label)}</span>`;
    }
    // ==========================================
    // 4. Sales Report
    // ==========================================
    function renderSales(host) {
        let page = 1;
        let pageSize = 20;
        host.innerHTML = `
      <div class="card p-4 space-y-4 bg-surface">
        <div class="flex flex-wrap items-center gap-3">
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("fromDate"))}</label>
            <input type="date" data-from value="${esc(getFinancialYearRange(getRuntimeSettings()).fromDate)}" class="input-field py-1 text-xs" />
          </div>
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("toDate"))}</label>
            <input type="date" data-to value="${esc(getFinancialYearRange(getRuntimeSettings()).toDate)}" class="input-field py-1 text-xs" />
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[140px]">
            <label class="text-ink-secondary font-medium">${esc(t("customer"))}</label>
            <select data-cust class="input-field py-1 text-xs">
              <option value="">${esc(t("allCustomers"))}</option>
              ${customers.map((c) => `<option value="${c.id}">${esc(localizedName(c.nameAr, c.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[140px]">
            <label class="text-ink-secondary font-medium">${esc(t("rep"))}</label>
            <select data-rep class="input-field py-1 text-xs">
              <option value="">${esc(t("allReps"))}</option>
              ${reps.map((r) => `<option value="${r.id}">${esc(localizedName(r.nameAr, r.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[140px]">
            <label class="text-ink-secondary font-medium">${esc(t("warehouse"))}</label>
            <select data-wh class="input-field py-1 text-xs">
              <option value="">${esc(t("allWarehouses"))}</option>
              ${warehouses.map((w) => `<option value="${w.id}">${esc(localizedName(w.nameAr, w.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[130px]">
            <label class="text-ink-secondary font-medium">${esc(t("paymentType"))}</label>
            <select data-payment-type class="input-field py-1 text-xs">
              <option value="">${esc(t("allPaymentTypes"))}</option>
              <option value="1">${esc(t("cashPayment"))}</option>
              <option value="2">${esc(t("creditPayment"))}</option>
              <option value="3">${esc(t("partialPayment"))}</option>
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[120px]">
            <label class="text-ink-secondary font-medium">${esc(t("status"))}</label>
            <select data-status class="input-field py-1 text-xs">
              <option value="">${esc(t("approved"))}</option>
              <option value="1">${esc(t("draft"))}</option>
              <option value="3">${esc(t("cancelled"))}</option>
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[140px]">
            <label class="text-ink-secondary font-medium">${esc(t("search"))}</label>
            <input type="text" data-search class="input-field py-1 text-xs" placeholder="${esc(t("searchPlaceholder"))}" />
          </div>
          <div class="flex items-end gap-2 mt-auto">
            <button type="button" data-filter-btn class="btn-primary py-1.5 px-3 text-xs font-semibold">${esc(t("filterBtn"))}</button>
            <button type="button" data-reset-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("reset"))}</button>
            <button type="button" data-excel-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportExcel"))}</button>
            <button type="button" data-pdf-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportPdf"))}</button>
          </div>
        </div>

        <div data-kpi-area class="grid grid-cols-2 md:grid-cols-5 gap-3"></div>
        <div data-table-area class="overflow-x-auto"></div>
        <div data-page-bar class="flex items-center justify-between border-t border-border pt-3 text-xs text-ink-secondary"></div>
      </div>
    `;
        const fromInput = host.querySelector("[data-from]");
        const toInput = host.querySelector("[data-to]");
        const custSelect = host.querySelector("[data-cust]");
        const repSelect = host.querySelector("[data-rep]");
        const whSelect = host.querySelector("[data-wh]");
        const paymentTypeSelect = host.querySelector("[data-payment-type]");
        const statusSelect = host.querySelector("[data-status]");
        const searchInput = host.querySelector("[data-search]");
        const kpiArea = host.querySelector("[data-kpi-area]");
        const tableArea = host.querySelector("[data-table-area]");
        const pageBar = host.querySelector("[data-page-bar]");
        function buildQuery() {
            const q = new URLSearchParams();
            q.set("pageNumber", String(page));
            q.set("pageSize", String(pageSize));
            if (fromInput.value)
                q.set("fromDate", fromInput.value);
            if (toInput.value)
                q.set("toDate", toInput.value);
            if (custSelect.value)
                q.set("customerId", custSelect.value);
            if (repSelect.value)
                q.set("representativeId", repSelect.value);
            if (whSelect.value)
                q.set("warehouseId", whSelect.value);
            if (paymentTypeSelect.value)
                q.set("paymentType", paymentTypeSelect.value);
            if (statusSelect.value)
                q.set("status", statusSelect.value);
            if (searchInput.value.trim())
                q.set("search", searchInput.value.trim());
            return q.toString();
        }
        async function loadData() {
            tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
            try {
                const res = await bridge.get(`api/v1/reports/sales?${buildQuery()}`);
                const { summary, pagedRows } = res;
                kpiArea.innerHTML = `
          ${renderKpiCard(t("kpiTotalSales"), formatMoney(summary.totalGrandTotal), "🧾", `${summary.totalInvoicesCount} ${t("invoicesCount")}`)}
          ${renderKpiCard(t("paid"), formatMoney(summary.totalPaidAmount), "✅")}
          ${renderKpiCard(t("outstandingBalance"), formatMoney(summary.totalRemainingAmount), "⏳")}
          ${renderKpiCard(t("returns"), formatMoney(summary.totalReturnsAmount), "↩️")}
          ${renderKpiCard(t("netSales"), formatMoney(summary.netSalesRevenue), "💰")}
        `;
                if (pagedRows.items.length === 0) {
                    tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("empty"))}</div>`;
                }
                else {
                    tableArea.innerHTML = `
            <table class="w-full text-start border-collapse text-xs">
              <thead>
                <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold uppercase">
                  <th class="p-2.5 text-start">${esc(t("invoiceNumber"))}</th>
                  <th class="p-2.5 text-center">${esc(t("docDate"))}</th>
                  <th class="p-2.5 text-start">${esc(t("customer"))}</th>
                  <th class="p-2.5 text-start">${esc(t("rep"))}</th>
                  <th class="p-2.5 text-start">${esc(t("warehouse"))}</th>
                  <th class="p-2.5 text-center">${esc(t("paymentType"))}</th>
                  <th class="p-2.5 text-end font-bold text-primary">${esc(t("total"))}</th>
                  <th class="p-2.5 text-end text-success">${esc(t("paid"))}</th>
                  <th class="p-2.5 text-end text-danger">${esc(t("remainingAmount"))}</th>
                  <th class="p-2.5 text-center">${esc(t("paymentStatus"))}</th>
                </tr>
              </thead>
              <tbody class="divide-y border-border">
                ${pagedRows.items
                        .map((row) => {
                        const repDisplay = row.representativeId != null
                            ? localizedName(row.representativeNameAr ?? "-", row.representativeNameEn ?? "-")
                            : t("unassigned");
                        return `
                      <tr class="hover:bg-surface-muted/40">
                        <td class="p-2.5 font-medium">${esc(row.invoiceNumber)}</td>
                        <td class="p-2.5 text-center text-ink-muted">${formatDate(row.invoiceDate)}</td>
                        <td class="p-2.5">${esc(localizedName(row.customerNameAr, row.customerNameEn))}</td>
                        <td class="p-2.5 ${row.representativeId == null ? "text-amber-700 font-medium" : "text-ink-muted"}">${esc(repDisplay)}</td>
                        <td class="p-2.5 text-ink-muted">${esc(localizedName(row.warehouseNameAr, row.warehouseNameEn))}</td>
                        <td class="p-2.5 text-center">${renderPaymentTypeBadge(row.paymentType)}</td>
                        <td class="p-2.5 text-end font-bold text-primary">${formatMoney(row.grandTotal)}</td>
                        <td class="p-2.5 text-end text-success font-medium">${formatMoney(row.paidAmount)}</td>
                        <td class="p-2.5 text-end text-danger font-medium">${formatMoney(row.remainingAmount)}</td>
                        <td class="p-2.5 text-center">${renderPaymentStatusBadge(row.paymentStatus)}</td>
                      </tr>`;
                    })
                        .join("")}
              </tbody>
            </table>
          `;
                }
                pageBar.innerHTML = `
          <div>${pagedRows.totalCount} ${t("totalRows")} | ${t("pageOf", { page: pagedRows.pageNumber, total: Math.max(pagedRows.totalPages, 1), count: pagedRows.totalCount })}</div>
          <div class="flex items-center gap-2">
            <button type="button" data-prev class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasPreviousPage ? "disabled" : ""}>${esc(t("previous"))}</button>
            <button type="button" data-next class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasNextPage ? "disabled" : ""}>${esc(t("next"))}</button>
          </div>
        `;
                pageBar.querySelector("[data-prev]")?.addEventListener("click", () => {
                    if (pagedRows.hasPreviousPage) {
                        page--;
                        void loadData();
                    }
                });
                pageBar.querySelector("[data-next]")?.addEventListener("click", () => {
                    if (pagedRows.hasNextPage) {
                        page++;
                        void loadData();
                    }
                });
            }
            catch (err) {
                tableArea.innerHTML = `<div class="p-8 text-center text-xs text-danger">${esc(formatApiError(err))}</div>`;
            }
        }
        host.querySelector("[data-filter-btn]")?.addEventListener("click", () => {
            page = 1;
            void loadData();
        });
        bindFinancialYearReset(host, () => {
            page = 1;
            void loadData();
        });
        host.querySelector("[data-excel-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/sales/export/excel?${buildQuery()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-pdf-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/sales/export/pdf?${buildQuery()}&lang=${getLang()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        void loadData();
    }
    // ==========================================
    // 5. Purchases Report
    // ==========================================
    function renderPurchases(host) {
        let page = 1;
        let pageSize = 20;
        host.innerHTML = `
      <div class="card p-4 space-y-4 bg-surface">
        <div class="flex flex-wrap items-center gap-3">
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("fromDate"))}</label>
            <input type="date" data-from value="${esc(getFinancialYearRange(getRuntimeSettings()).fromDate)}" class="input-field py-1 text-xs" />
          </div>
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("toDate"))}</label>
            <input type="date" data-to value="${esc(getFinancialYearRange(getRuntimeSettings()).toDate)}" class="input-field py-1 text-xs" />
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[150px]">
            <label class="text-ink-secondary font-medium">${esc(t("supplier"))}</label>
            <select data-sup class="input-field py-1 text-xs">
              <option value="">${esc(t("allSuppliers"))}</option>
              ${suppliers.map((s) => `<option value="${s.id}">${esc(localizedName(s.nameAr, s.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[150px]">
            <label class="text-ink-secondary font-medium">${esc(t("warehouse"))}</label>
            <select data-wh class="input-field py-1 text-xs">
              <option value="">${esc(t("allWarehouses"))}</option>
              ${warehouses.map((w) => `<option value="${w.id}">${esc(localizedName(w.nameAr, w.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[130px]">
            <label class="text-ink-secondary font-medium">${esc(t("paymentType"))}</label>
            <select data-payment-type class="input-field py-1 text-xs">
              <option value="">${esc(t("allPaymentTypes"))}</option>
              <option value="1">${esc(t("cashPayment"))}</option>
              <option value="2">${esc(t("creditPayment"))}</option>
              <option value="3">${esc(t("partialPayment"))}</option>
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[120px]">
            <label class="text-ink-secondary font-medium">${esc(t("status"))}</label>
            <select data-status class="input-field py-1 text-xs">
              <option value="">${esc(t("approved"))}</option>
              <option value="1">${esc(t("draft"))}</option>
              <option value="3">${esc(t("cancelled"))}</option>
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[140px]">
            <label class="text-ink-secondary font-medium">${esc(t("search"))}</label>
            <input type="text" data-search class="input-field py-1 text-xs" placeholder="${esc(t("searchPlaceholder"))}" />
          </div>
          <div class="flex items-end gap-2 mt-auto">
            <button type="button" data-filter-btn class="btn-primary py-1.5 px-3 text-xs font-semibold">${esc(t("filterBtn"))}</button>
            <button type="button" data-reset-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("reset"))}</button>
            <button type="button" data-excel-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportExcel"))}</button>
            <button type="button" data-pdf-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportPdf"))}</button>
          </div>
        </div>

        <div data-kpi-area class="grid grid-cols-2 md:grid-cols-5 gap-3"></div>
        <div data-table-area class="overflow-x-auto"></div>
        <div data-page-bar class="flex items-center justify-between border-t border-border pt-3 text-xs text-ink-secondary"></div>
      </div>
    `;
        const fromInput = host.querySelector("[data-from]");
        const toInput = host.querySelector("[data-to]");
        const supSelect = host.querySelector("[data-sup]");
        const whSelect = host.querySelector("[data-wh]");
        const paymentTypeSelect = host.querySelector("[data-payment-type]");
        const statusSelect = host.querySelector("[data-status]");
        const searchInput = host.querySelector("[data-search]");
        const kpiArea = host.querySelector("[data-kpi-area]");
        const tableArea = host.querySelector("[data-table-area]");
        const pageBar = host.querySelector("[data-page-bar]");
        function buildQuery() {
            const q = new URLSearchParams();
            q.set("pageNumber", String(page));
            q.set("pageSize", String(pageSize));
            if (fromInput.value)
                q.set("fromDate", fromInput.value);
            if (toInput.value)
                q.set("toDate", toInput.value);
            if (supSelect.value)
                q.set("supplierId", supSelect.value);
            if (whSelect.value)
                q.set("warehouseId", whSelect.value);
            if (paymentTypeSelect.value)
                q.set("paymentType", paymentTypeSelect.value);
            if (statusSelect.value)
                q.set("status", statusSelect.value);
            if (searchInput.value.trim())
                q.set("search", searchInput.value.trim());
            return q.toString();
        }
        async function loadData() {
            tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
            try {
                const res = await bridge.get(`api/v1/reports/purchases?${buildQuery()}`);
                const { summary, pagedRows } = res;
                kpiArea.innerHTML = `
          ${renderKpiCard(t("kpiTotalPurchases"), formatMoney(summary.totalGrandTotal), "🛒", `${summary.totalInvoicesCount} ${t("invoicesCount")}`)}
          ${renderKpiCard(t("paid"), formatMoney(summary.totalPaidAmount), "✅")}
          ${renderKpiCard(t("outstandingBalance"), formatMoney(summary.totalRemainingAmount), "⏳")}
          ${renderKpiCard(t("returns"), formatMoney(summary.totalReturnsAmount), "↩️")}
          ${renderKpiCard(t("netPurchases"), formatMoney(summary.netPurchasesTotal), "💰")}
        `;
                if (pagedRows.items.length === 0) {
                    tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("empty"))}</div>`;
                }
                else {
                    tableArea.innerHTML = `
            <table class="w-full text-start border-collapse text-xs">
              <thead>
                <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold uppercase">
                  <th class="p-2.5 text-start">${esc(t("invoiceNumber"))}</th>
                  <th class="p-2.5 text-center">${esc(t("docDate"))}</th>
                  <th class="p-2.5 text-start">${esc(t("supplier"))}</th>
                  <th class="p-2.5 text-start">${esc(t("warehouse"))}</th>
                  <th class="p-2.5 text-center">${esc(t("paymentType"))}</th>
                  <th class="p-2.5 text-end font-bold text-primary">${esc(t("total"))}</th>
                  <th class="p-2.5 text-end text-success">${esc(t("paid"))}</th>
                  <th class="p-2.5 text-end text-danger">${esc(t("remainingAmount"))}</th>
                  <th class="p-2.5 text-center">${esc(t("paymentStatus"))}</th>
                </tr>
              </thead>
              <tbody class="divide-y border-border">
                ${pagedRows.items
                        .map((row) => `
                    <tr class="hover:bg-surface-muted/40">
                      <td class="p-2.5 font-medium">${esc(row.invoiceNumber)}</td>
                      <td class="p-2.5 text-center text-ink-muted">${formatDate(row.invoiceDate)}</td>
                      <td class="p-2.5">${esc(localizedName(row.supplierNameAr, row.supplierNameEn))}</td>
                      <td class="p-2.5 text-ink-muted">${esc(localizedName(row.warehouseNameAr, row.warehouseNameEn))}</td>
                      <td class="p-2.5 text-center">${renderPaymentTypeBadge(row.paymentType)}</td>
                      <td class="p-2.5 text-end font-bold text-primary">${formatMoney(row.grandTotal)}</td>
                      <td class="p-2.5 text-end text-success font-medium">${formatMoney(row.paidAmount)}</td>
                      <td class="p-2.5 text-end text-danger font-medium">${formatMoney(row.remainingAmount)}</td>
                      <td class="p-2.5 text-center">${renderPaymentStatusBadge(row.paymentStatus)}</td>
                    </tr>`)
                        .join("")}
              </tbody>
            </table>
          `;
                }
                pageBar.innerHTML = `
          <div>${pagedRows.totalCount} ${t("totalRows")} | ${t("pageOf", { page: pagedRows.pageNumber, total: Math.max(pagedRows.totalPages, 1), count: pagedRows.totalCount })}</div>
          <div class="flex items-center gap-2">
            <button type="button" data-prev class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasPreviousPage ? "disabled" : ""}>${esc(t("previous"))}</button>
            <button type="button" data-next class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasNextPage ? "disabled" : ""}>${esc(t("next"))}</button>
          </div>
        `;
                pageBar.querySelector("[data-prev]")?.addEventListener("click", () => {
                    if (pagedRows.hasPreviousPage) {
                        page--;
                        void loadData();
                    }
                });
                pageBar.querySelector("[data-next]")?.addEventListener("click", () => {
                    if (pagedRows.hasNextPage) {
                        page++;
                        void loadData();
                    }
                });
            }
            catch (err) {
                tableArea.innerHTML = `<div class="p-8 text-center text-xs text-danger">${esc(formatApiError(err))}</div>`;
            }
        }
        host.querySelector("[data-filter-btn]")?.addEventListener("click", () => {
            page = 1;
            void loadData();
        });
        bindFinancialYearReset(host, () => {
            page = 1;
            void loadData();
        });
        host.querySelector("[data-excel-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/purchases/export/excel?${buildQuery()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-pdf-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/purchases/export/pdf?${buildQuery()}&lang=${getLang()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        void loadData();
    }
    // ==========================================
    // 6. Inventory Report
    // ==========================================
    function renderInventory(host) {
        let page = 1;
        let pageSize = 20;
        host.innerHTML = `
      <div class="card p-4 space-y-4 bg-surface">
        <div class="flex flex-wrap items-center gap-3">
          <div class="flex flex-col gap-1 text-xs min-w-[150px]">
            <label class="text-ink-secondary font-medium">${esc(t("warehouse"))}</label>
            <select data-wh class="input-field py-1 text-xs">
              <option value="">${esc(t("allWarehouses"))}</option>
              ${warehouses.map((w) => `<option value="${w.id}">${esc(localizedName(w.nameAr, w.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[150px]">
            <label class="text-ink-secondary font-medium">${esc(t("category"))}</label>
            <select data-cat class="input-field py-1 text-xs">
              <option value="">${esc(t("allCategories"))}</option>
              ${categories.map((c) => `<option value="${c.id}">${esc(localizedName(c.nameAr, c.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[150px]">
            <label class="text-ink-secondary font-medium">${esc(t("product"))}</label>
            <select data-prod class="input-field py-1 text-xs">
              <option value="">${esc(t("allProducts"))}</option>
              ${products.map((p) => `<option value="${p.id}">${esc(localizedName(p.nameAr, p.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex items-end gap-2 mt-auto">
            <button type="button" data-filter-btn class="btn-primary py-1.5 px-3 text-xs font-semibold">${esc(t("filterBtn"))}</button>
            <button type="button" data-excel-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportExcel"))}</button>
            <button type="button" data-pdf-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportPdf"))}</button>
          </div>
        </div>

        <div data-kpi-area class="grid grid-cols-2 md:grid-cols-5 gap-3"></div>
        <div data-table-area class="overflow-x-auto"></div>
        <div data-page-bar class="flex items-center justify-between border-t border-border pt-3 text-xs text-ink-secondary"></div>
      </div>
    `;
        const whSelect = host.querySelector("[data-wh]");
        const catSelect = host.querySelector("[data-cat]");
        const prodSelect = host.querySelector("[data-prod]");
        const kpiArea = host.querySelector("[data-kpi-area]");
        const tableArea = host.querySelector("[data-table-area]");
        const pageBar = host.querySelector("[data-page-bar]");
        function buildQuery() {
            const q = new URLSearchParams();
            q.set("pageNumber", String(page));
            q.set("pageSize", String(pageSize));
            if (whSelect.value)
                q.set("warehouseId", whSelect.value);
            if (catSelect.value)
                q.set("categoryId", catSelect.value);
            if (prodSelect.value)
                q.set("productId", prodSelect.value);
            return q.toString();
        }
        async function loadData() {
            tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
            try {
                const res = await bridge.get(`api/v1/reports/inventory?${buildQuery()}`);
                const { summary, pagedRows } = res;
                kpiArea.innerHTML = `
          ${renderKpiCard(t("availableQty"), formatQty(summary.totalAvailableQuantity), "📦")}
          ${renderKpiCard(t("damagedQty"), formatQty(summary.totalDamagedQuantity), "⚠️")}
          ${renderKpiCard(t("expiredQty"), formatQty(summary.totalExpiredQuantity), "⏳")}
          ${renderKpiCard(t("totalQty"), formatQty(summary.totalQuantity), "🔢")}
          ${renderKpiCard(t("kpiTotalStockValue"), formatMoney(summary.totalStockValue), "💎")}
        `;
                if (pagedRows.items.length === 0) {
                    tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("empty"))}</div>`;
                }
                else {
                    tableArea.innerHTML = `
            <table class="w-full text-start border-collapse text-xs">
              <thead>
                <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold uppercase">
                  <th class="p-2.5 text-start">${esc(t("warehouse"))}</th>
                  <th class="p-2.5 text-start">${esc(t("code"))}</th>
                  <th class="p-2.5 text-start">${esc(t("product"))}</th>
                  <th class="p-2.5 text-start">${esc(t("category"))}</th>
                  <th class="p-2.5 text-end text-success font-semibold">${esc(t("availableQty"))}</th>
                  <th class="p-2.5 text-end text-amber-600">${esc(t("damagedQty"))}</th>
                  <th class="p-2.5 text-end text-danger">${esc(t("expiredQty"))}</th>
                  <th class="p-2.5 text-end font-bold">${esc(t("totalQty"))}</th>
                  <th class="p-2.5 text-end text-ink-muted">${esc(t("avgCost"))}</th>
                  <th class="p-2.5 text-end font-bold text-primary">${esc(t("stockValue"))}</th>
                </tr>
              </thead>
              <tbody class="divide-y border-border">
                ${pagedRows.items
                        .map((row) => `
                    <tr class="hover:bg-surface-muted/40">
                      <td class="p-2.5 font-medium">${esc(localizedName(row.warehouseNameAr, row.warehouseNameEn))}</td>
                      <td class="p-2.5">${esc(row.productCode)}</td>
                      <td class="p-2.5 font-medium">${esc(localizedName(row.productNameAr, row.productNameEn))}</td>
                      <td class="p-2.5 text-ink-muted">${esc(localizedName(row.categoryNameAr ?? "-", row.categoryNameEn ?? "-"))}</td>
                      <td class="p-2.5 text-end text-success font-semibold">${formatQty(row.availableQuantity)}</td>
                      <td class="p-2.5 text-end text-amber-600">${formatQty(row.damagedQuantity)}</td>
                      <td class="p-2.5 text-end text-danger">${formatQty(row.expiredQuantity)}</td>
                      <td class="p-2.5 text-end font-bold">${formatQty(row.totalQuantity)}</td>
                      <td class="p-2.5 text-end text-ink-muted">${formatMoney(row.averageCost)}</td>
                      <td class="p-2.5 text-end font-bold text-primary">${formatMoney(row.totalStockValue)}</td>
                    </tr>`)
                        .join("")}
              </tbody>
            </table>
          `;
                }
                pageBar.innerHTML = `
          <div>${pagedRows.totalCount} ${t("totalRows")} | ${t("pageOf", { page: pagedRows.pageNumber, total: Math.max(pagedRows.totalPages, 1), count: pagedRows.totalCount })}</div>
          <div class="flex items-center gap-2">
            <button type="button" data-prev class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasPreviousPage ? "disabled" : ""}>${esc(t("previous"))}</button>
            <button type="button" data-next class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasNextPage ? "disabled" : ""}>${esc(t("next"))}</button>
          </div>
        `;
                pageBar.querySelector("[data-prev]")?.addEventListener("click", () => {
                    if (pagedRows.hasPreviousPage) {
                        page--;
                        void loadData();
                    }
                });
                pageBar.querySelector("[data-next]")?.addEventListener("click", () => {
                    if (pagedRows.hasNextPage) {
                        page++;
                        void loadData();
                    }
                });
            }
            catch (err) {
                tableArea.innerHTML = `<div class="p-8 text-center text-xs text-danger">${esc(formatApiError(err))}</div>`;
            }
        }
        host.querySelector("[data-filter-btn]")?.addEventListener("click", () => {
            page = 1;
            void loadData();
        });
        host.querySelector("[data-excel-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/inventory/export/excel?${buildQuery()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-pdf-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/inventory/export/pdf?${buildQuery()}&lang=${getLang()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        void loadData();
    }
    // ==========================================
    // 7. Party Balances (Customers & Suppliers)
    // ==========================================
    function renderPartyBalances(host) {
        let page = 1;
        let pageSize = 20;
        host.innerHTML = `
      <div class="card p-4 space-y-4 bg-surface">
        <div class="flex flex-wrap items-center gap-3">
          <div class="flex flex-col gap-1 text-xs min-w-[150px]">
            <label class="text-ink-secondary font-medium">${esc(t("partyType"))}</label>
            <select data-type class="input-field py-1 text-xs">
              <option value="${PartyType.Customer}" selected>${esc(t("customersOnly"))}</option>
              <option value="${PartyType.Supplier}">${esc(t("suppliersOnly"))}</option>
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("fromDate"))}</label>
            <input type="date" data-from value="${esc(getFinancialYearRange(getRuntimeSettings()).fromDate)}" class="input-field py-1 text-xs" />
          </div>
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("toDate"))}</label>
            <input type="date" data-to value="${esc(getFinancialYearRange(getRuntimeSettings()).toDate)}" class="input-field py-1 text-xs" />
          </div>
          <div class="flex items-end gap-2 mt-auto">
            <button type="button" data-filter-btn class="btn-primary py-1.5 px-3 text-xs font-semibold">${esc(t("filterBtn"))}</button>
            <button type="button" data-reset-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("reset"))}</button>
            <button type="button" data-excel-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportExcel"))}</button>
            <button type="button" data-pdf-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportPdf"))}</button>
          </div>
        </div>

        <div data-kpi-area class="grid grid-cols-2 md:grid-cols-5 gap-3"></div>
        <div data-table-area class="overflow-x-auto"></div>
        <div data-page-bar class="flex items-center justify-between border-t border-border pt-3 text-xs text-ink-secondary"></div>
      </div>
    `;
        const typeSelect = host.querySelector("[data-type]");
        const fromInput = host.querySelector("[data-from]");
        const toInput = host.querySelector("[data-to]");
        const kpiArea = host.querySelector("[data-kpi-area]");
        const tableArea = host.querySelector("[data-table-area]");
        const pageBar = host.querySelector("[data-page-bar]");
        function selectedPartyType() {
            return Number(typeSelect.value) === PartyType.Supplier ? PartyType.Supplier : PartyType.Customer;
        }
        function buildQuery() {
            const q = new URLSearchParams();
            q.set("partyType", String(selectedPartyType()));
            q.set("pageNumber", String(page));
            q.set("pageSize", String(pageSize));
            if (fromInput.value)
                q.set("fromDate", fromInput.value);
            if (toInput.value)
                q.set("toDate", toInput.value);
            return q.toString();
        }
        async function loadData() {
            tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
            try {
                const activePartyType = selectedPartyType();
                const res = await bridge.get(`api/v1/reports/party-balances?${buildQuery()}`);
                const { summary, pagedRows } = res;
                const isAr = getLang() === "ar";
                const isCustomer = activePartyType === PartyType.Customer;
                kpiArea.innerHTML = `
          ${renderKpiCard(isAr ? "عدد الجهات" : "Total Parties", String(summary.totalParties), "👥")}
          ${renderKpiCard(t("openingBalance"), formatMoney(summary.totalOpeningBalance), "💼")}
          ${renderKpiCard(isAr ? "حركات المدين" : "Period Debits", formatMoney(summary.totalPeriodDebits), "📥")}
          ${renderKpiCard(isAr ? "حركات الدائن" : "Period Credits", formatMoney(summary.totalPeriodCredits), "📤")}
          ${renderKpiCard(t("closingBalance"), formatMoney(summary.totalClosingBalance), isCustomer ? "🟢" : "🔴")}
        `;
                if (pagedRows.items.length === 0) {
                    tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("empty"))}</div>`;
                }
                else {
                    tableArea.innerHTML = `
            <table class="w-full text-start border-collapse text-xs">
              <thead>
                <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold uppercase">
                  <th class="p-2.5 text-start">${esc(t("partyType"))}</th>
                  <th class="p-2.5 text-start">${esc(t("code"))}</th>
                  <th class="p-2.5 text-start">${esc(t("partyName"))}</th>
                  <th class="p-2.5 text-start">${esc(isAr ? "الهاتف" : "Phone")}</th>
                  <th class="p-2.5 text-start">${esc(isAr ? "المنطقة" : "Area")}</th>
                  <th class="p-2.5 text-end">${esc(t("openingBalance"))}</th>
                  <th class="p-2.5 text-end text-success">${esc(isAr ? "مدين" : "Debits")}</th>
                  <th class="p-2.5 text-end text-danger">${esc(isAr ? "دائن" : "Credits")}</th>
                  <th class="p-2.5 text-end">${esc(isAr ? "صافي الفترة" : "Net Change")}</th>
                  <th class="p-2.5 text-end font-bold text-primary">${esc(t("closingBalance"))}</th>
                </tr>
              </thead>
              <tbody class="divide-y divide-border">
                ${pagedRows.items
                        .map((row) => `
                    <tr class="hover:bg-surface-muted/40">
                      <td class="p-2.5">
                        <span class="inline-flex rounded-full px-2 py-0.5 text-[10px] font-semibold ${isCustomer ? "bg-blue-100 text-blue-800" : "bg-purple-100 text-purple-800"}">
                          ${esc(isCustomer ? t("customer") : t("supplier"))}
                        </span>
                      </td>
                      <td class="p-2.5 font-medium">${esc(row.partyCode)}</td>
                      <td class="p-2.5">${esc(localizedName(row.partyNameAr, row.partyNameEn))}</td>
                      <td class="p-2.5 text-ink-muted">${esc(row.phone || "-")}</td>
                      <td class="p-2.5 text-ink-muted">${esc(row.areaNameAr || row.areaNameEn ? localizedName(row.areaNameAr ?? "-", row.areaNameEn ?? "-") : "-")}</td>
                      <td class="p-2.5 text-end text-ink-muted">${formatMoney(isCustomer && (row.openingBalance == null || !Number.isFinite(Number(row.openingBalance))) ? 0 : row.openingBalance)}</td>
                      <td class="p-2.5 text-end text-success font-medium">${formatMoney(row.periodDebits)}</td>
                      <td class="p-2.5 text-end text-danger font-medium">${formatMoney(row.periodCredits)}</td>
                      <td class="p-2.5 text-end">${formatMoney(row.periodNetChange)}</td>
                      <td class="p-2.5 text-end font-bold ${row.closingBalance >= 0 ? "text-primary" : "text-danger"}">${formatMoney(row.closingBalance)}</td>
                    </tr>`)
                        .join("")}
              </tbody>
            </table>
          `;
                }
                pageBar.innerHTML = `
          <div>${pagedRows.totalCount} ${t("totalRows")} | ${t("pageOf", { page: pagedRows.pageNumber, total: Math.max(pagedRows.totalPages, 1), count: pagedRows.totalCount })}</div>
          <div class="flex items-center gap-2">
            <button type="button" data-prev class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasPreviousPage ? "disabled" : ""}>${esc(t("previous"))}</button>
            <button type="button" data-next class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasNextPage ? "disabled" : ""}>${esc(t("next"))}</button>
          </div>
        `;
                pageBar.querySelector("[data-prev]")?.addEventListener("click", () => {
                    if (pagedRows.hasPreviousPage) {
                        page--;
                        void loadData();
                    }
                });
                pageBar.querySelector("[data-next]")?.addEventListener("click", () => {
                    if (pagedRows.hasNextPage) {
                        page++;
                        void loadData();
                    }
                });
            }
            catch (err) {
                kpiArea.innerHTML = "";
                pageBar.innerHTML = "";
                tableArea.innerHTML = `<div class="p-8 text-center text-xs text-danger">${esc(formatApiError(err))}</div>`;
            }
        }
        typeSelect.addEventListener("change", () => {
            page = 1;
            void loadData();
        });
        host.querySelector("[data-filter-btn]")?.addEventListener("click", () => {
            page = 1;
            void loadData();
        });
        bindFinancialYearReset(host, () => {
            page = 1;
            void loadData();
        });
        host.querySelector("[data-excel-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/party-balances/export/excel?${buildQuery()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-pdf-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/party-balances/export/pdf?${buildQuery()}&lang=${getLang()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        void loadData();
    }
    // ==========================================
    // 8. Cash & Bank Report
    // ==========================================
    function renderCashBank(host) {
        let page = 1;
        let pageSize = 20;
        host.innerHTML = `
      <div class="card p-4 space-y-4 bg-surface">
        <div class="flex flex-wrap items-center gap-3">
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("fromDate"))}</label>
            <input type="date" data-from value="${esc(getFinancialYearRange(getRuntimeSettings()).fromDate)}" class="input-field py-1 text-xs" />
          </div>
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("toDate"))}</label>
            <input type="date" data-to value="${esc(getFinancialYearRange(getRuntimeSettings()).toDate)}" class="input-field py-1 text-xs" />
          </div>
          <div class="flex items-end gap-2 mt-auto">
            <button type="button" data-filter-btn class="btn-primary py-1.5 px-3 text-xs font-semibold">${esc(t("filterBtn"))}</button>
            <button type="button" data-reset-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("reset"))}</button>
            <button type="button" data-excel-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportExcel"))}</button>
            <button type="button" data-pdf-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportPdf"))}</button>
          </div>
        </div>

        <div data-kpi-area class="grid grid-cols-2 md:grid-cols-5 gap-3"></div>
        <div data-accounts-area class="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3"></div>
        <div data-table-area class="overflow-x-auto"></div>
        <div data-page-bar class="flex items-center justify-between border-t border-border pt-3 text-xs text-ink-secondary"></div>
      </div>
    `;
        const fromInput = host.querySelector("[data-from]");
        const toInput = host.querySelector("[data-to]");
        const kpiArea = host.querySelector("[data-kpi-area]");
        const accountsArea = host.querySelector("[data-accounts-area]");
        const tableArea = host.querySelector("[data-table-area]");
        const pageBar = host.querySelector("[data-page-bar]");
        function formatCashTxnType(type) {
            const isAr = getLang() === "ar";
            switch (type) {
                case 1: return isAr ? "مبيعات نقدية" : "Cash Sale";
                case 2: return isAr ? "مرتجع مبيعات" : "Sales Return";
                case 3: return isAr ? "مشتريات نقدية" : "Cash Purchase";
                case 4: return isAr ? "مرتجع مشتريات" : "Purchase Return";
                case 5: return isAr ? "تحصيل عميل" : "Customer Collection";
                case 6: return isAr ? "سداد مورد" : "Supplier Payment";
                case 7: return isAr ? "مصروف" : "Expense";
                case 8: return isAr ? "رصيد افتتاحي" : "Opening Balance";
                case 9: return isAr ? "تحويل داخلي" : "Internal Transfer";
                case 10: return isAr ? "عهدة سيارة" : "Vehicle Custody";
                case 11: return isAr ? "سند مالي" : "Financial Voucher";
                default: return String(type);
            }
        }
        function formatCashDirection(direction) {
            const isAr = getLang() === "ar";
            return direction === 1
                ? (isAr ? "وارد" : "Inflow")
                : (isAr ? "منصرف" : "Outflow");
        }
        function buildQuery() {
            const q = new URLSearchParams();
            q.set("pageNumber", String(page));
            q.set("pageSize", String(pageSize));
            if (fromInput.value)
                q.set("fromDate", fromInput.value);
            if (toInput.value)
                q.set("toDate", toInput.value);
            return q.toString();
        }
        async function loadData() {
            tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
            try {
                const res = await bridge.get(`api/v1/reports/cash-bank?${buildQuery()}`);
                const { summary, pagedTransactions } = res;
                const isAr = getLang() === "ar";
                kpiArea.innerHTML = `
          ${renderKpiCard(t("openingBalance"), formatMoney(summary.totalOpeningBalance), "💼")}
          ${renderKpiCard(isAr ? "إجمالي الواردات" : "Total Inflows", formatMoney(summary.totalInflows), "📥")}
          ${renderKpiCard(isAr ? "إجمالي المنصرفات" : "Total Outflows", formatMoney(summary.totalOutflows), "📤")}
          ${renderKpiCard(isAr ? "صافي الحركة" : "Net Movement", formatMoney(summary.netMovement), "⚖️")}
          ${renderKpiCard(t("closingBalance"), formatMoney(summary.totalClosingBalance), "💰")}
        `;
                if (summary.accountBalances.length > 0) {
                    accountsArea.innerHTML = summary.accountBalances
                        .map((acc) => `
              <div class="card p-3 border border-border bg-surface-muted/20 flex items-center justify-between gap-2 text-xs">
                <div class="min-w-0">
                  <div class="font-semibold text-ink truncate">${esc(localizedName(acc.accountNameAr, acc.accountNameEn))}</div>
                  <div class="flex items-center gap-1.5 mt-1">
                    <span class="inline-flex rounded-full px-2 py-0.5 text-[10px] font-semibold ${acc.accountType === 1 ? "bg-amber-100 text-amber-800" : "bg-blue-100 text-blue-800"}">
                      ${esc(acc.accountType === 1 ? t("cashTreasury") : t("bankAccount"))}
                    </span>
                    ${acc.bankAccountId != null ? `<span class="text-[10px] text-ink-muted">#${acc.bankAccountId}</span>` : ""}
                  </div>
                </div>
                <div class="text-end font-bold text-primary whitespace-nowrap">${formatMoney(acc.currentBalance)}</div>
              </div>`)
                        .join("");
                }
                else {
                    accountsArea.innerHTML = "";
                }
                if (pagedTransactions.items.length === 0) {
                    tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("empty"))}</div>`;
                }
                else {
                    tableArea.innerHTML = `
            <table class="w-full text-start border-collapse text-xs">
              <thead>
                <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold uppercase">
                  <th class="p-2.5 text-start">${esc(isAr ? "التاريخ" : "Date")}</th>
                  <th class="p-2.5 text-start">${esc(t("accountName"))}</th>
                  <th class="p-2.5 text-start">${esc(t("type"))}</th>
                  <th class="p-2.5 text-start">${esc(isAr ? "الاتجاه" : "Direction")}</th>
                  <th class="p-2.5 text-end">${esc(t("amount"))}</th>
                  <th class="p-2.5 text-end">${esc(isAr ? "المبلغ المؤثر" : "Signed Amount")}</th>
                  <th class="p-2.5 text-end">${esc(isAr ? "الرصيد بعد" : "Balance After")}</th>
                  <th class="p-2.5 text-start">${esc(t("reference"))}</th>
                  <th class="p-2.5 text-start">${esc(isAr ? "الطرف المرتبط" : "Related Party")}</th>
                  <th class="p-2.5 text-start">${esc(t("notes"))}</th>
                </tr>
              </thead>
              <tbody class="divide-y divide-border">
                ${pagedTransactions.items
                        .map((row) => `
                    <tr class="hover:bg-surface-muted/40">
                      <td class="p-2.5 whitespace-nowrap">${esc(formatDate(row.transactionDate))}</td>
                      <td class="p-2.5 font-medium">${esc(localizedName(row.accountNameAr, row.accountNameEn))}</td>
                      <td class="p-2.5">${esc(formatCashTxnType(row.transactionType))}</td>
                      <td class="p-2.5">
                        <span class="inline-flex rounded-full px-2 py-0.5 text-[10px] font-semibold ${row.direction === 1 ? "bg-emerald-100 text-emerald-800" : "bg-rose-100 text-rose-800"}">
                          ${esc(formatCashDirection(row.direction))}
                        </span>
                      </td>
                      <td class="p-2.5 text-end">${formatMoney(row.amount)}</td>
                      <td class="p-2.5 text-end font-medium ${row.signedAmount >= 0 ? "text-success" : "text-danger"}">${formatMoney(row.signedAmount)}</td>
                      <td class="p-2.5 text-end font-bold text-primary">${formatMoney(row.balanceAfter)}</td>
                      <td class="p-2.5 text-ink-muted whitespace-nowrap">${esc(row.referenceNumber || "-")}</td>
                      <td class="p-2.5 text-ink-muted">${esc(row.relatedPartyNameAr || row.relatedPartyNameEn ? localizedName(row.relatedPartyNameAr ?? "-", row.relatedPartyNameEn ?? "-") : "-")}</td>
                      <td class="p-2.5 text-ink-muted">${esc(row.notes || "-")}</td>
                    </tr>`)
                        .join("")}
              </tbody>
            </table>
          `;
                }
                pageBar.innerHTML = `
          <div>${pagedTransactions.totalCount} ${t("totalRows")} | ${t("pageOf", { page: pagedTransactions.pageNumber, total: Math.max(pagedTransactions.totalPages, 1), count: pagedTransactions.totalCount })}</div>
          <div class="flex items-center gap-2">
            <button type="button" data-prev class="btn-secondary py-1 px-2.5 text-xs" ${!pagedTransactions.hasPreviousPage ? "disabled" : ""}>${esc(t("previous"))}</button>
            <button type="button" data-next class="btn-secondary py-1 px-2.5 text-xs" ${!pagedTransactions.hasNextPage ? "disabled" : ""}>${esc(t("next"))}</button>
          </div>
        `;
                pageBar.querySelector("[data-prev]")?.addEventListener("click", () => {
                    if (pagedTransactions.hasPreviousPage) {
                        page--;
                        void loadData();
                    }
                });
                pageBar.querySelector("[data-next]")?.addEventListener("click", () => {
                    if (pagedTransactions.hasNextPage) {
                        page++;
                        void loadData();
                    }
                });
            }
            catch (err) {
                kpiArea.innerHTML = "";
                accountsArea.innerHTML = "";
                pageBar.innerHTML = "";
                tableArea.innerHTML = `<div class="p-8 text-center text-xs text-danger">${esc(formatApiError(err))}</div>`;
            }
        }
        host.querySelector("[data-filter-btn]")?.addEventListener("click", () => {
            page = 1;
            void loadData();
        });
        bindFinancialYearReset(host, () => {
            page = 1;
            void loadData();
        });
        host.querySelector("[data-excel-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/cash-bank/export/excel?${buildQuery()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-pdf-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/cash-bank/export/pdf?${buildQuery()}&lang=${getLang()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        void loadData();
    }
    // ==========================================
    // 9. Expenses Report
    // ==========================================
    function renderExpenses(host) {
        let page = 1;
        let pageSize = 20;
        host.innerHTML = `
      <div class="card p-4 space-y-4 bg-surface">
        <div class="flex flex-wrap items-center gap-3">
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("fromDate"))}</label>
            <input type="date" data-from value="${esc(getFinancialYearRange(getRuntimeSettings()).fromDate)}" class="input-field py-1 text-xs" />
          </div>
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("toDate"))}</label>
            <input type="date" data-to value="${esc(getFinancialYearRange(getRuntimeSettings()).toDate)}" class="input-field py-1 text-xs" />
          </div>
          <div class="flex flex-col gap-1 text-xs">
            <label class="text-ink-secondary font-medium">${esc(t("expenseSourceType"))}</label>
            <select data-source-type class="input-field py-1 text-xs">
              <option value="">${esc(t("allSources"))}</option>
              <option value="1">${esc(t("srcOperatingExpense"))}</option>
              <option value="2">${esc(t("srcExpenseVoucher"))}</option>
              <option value="3">${esc(t("srcVehicleExpense"))}</option>
            </select>
          </div>
          <div class="flex items-end gap-2 mt-auto">
            <button type="button" data-filter-btn class="btn-primary py-1.5 px-3 text-xs font-semibold">${esc(t("filterBtn"))}</button>
            <button type="button" data-reset-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("reset"))}</button>
            <button type="button" data-excel-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportExcel"))}</button>
            <button type="button" data-pdf-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportPdf"))}</button>
          </div>
        </div>
        <p class="text-[11px] text-ink-muted">${esc(t("nonDuplicationNote"))}</p>

        <div data-kpi-area class="grid grid-cols-2 md:grid-cols-4 gap-3"></div>
        <div data-breakdown-area class="overflow-x-auto"></div>
        <div data-table-area class="overflow-x-auto"></div>
        <div data-page-bar class="flex items-center justify-between border-t border-border pt-3 text-xs text-ink-secondary"></div>
      </div>
    `;
        const fromInput = host.querySelector("[data-from]");
        const toInput = host.querySelector("[data-to]");
        const sourceSelect = host.querySelector("[data-source-type]");
        const kpiArea = host.querySelector("[data-kpi-area]");
        const breakdownArea = host.querySelector("[data-breakdown-area]");
        const tableArea = host.querySelector("[data-table-area]");
        const pageBar = host.querySelector("[data-page-bar]");
        const pmLabels = {
            cash: t("methodCash"),
            bank: t("methodBankTransfer"),
            cheque: t("methodCheque"),
            card: t("methodCard"),
            unavailable: "-"
        };
        const srcLabels = {
            exp: t("srcOperatingExpense"),
            voucher: t("srcExpenseVoucher"),
            vehicle: t("srcVehicleExpense")
        };
        function buildQuery() {
            const q = new URLSearchParams();
            q.set("pageNumber", String(page));
            q.set("pageSize", String(pageSize));
            if (fromInput.value)
                q.set("fromDate", fromInput.value);
            if (toInput.value)
                q.set("toDate", toInput.value);
            if (sourceSelect.value)
                q.set("sourceType", sourceSelect.value);
            return q.toString();
        }
        async function loadData() {
            tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
            try {
                const res = await bridge.get(`api/v1/reports/expenses?${buildQuery()}`);
                const { summary, pagedRows } = res;
                const k = extractExpensesReportKpis(summary);
                kpiArea.innerHTML = `
          ${renderKpiCard(t("kpiTotalExpenses"), formatMoney(k.totalOperating), "💸", `${k.totalCount} ${t("transactions")}`)}
          ${renderKpiCard(t("cashTreasury"), formatMoney(k.cashAmount), "💵", `${t("bankAccount")}: ${formatMoney(k.bankAmount)}`)}
          ${renderKpiCard(t("vehicleCustodySource"), formatMoney(k.otherSourceAmount), "🚚", `${summary.vehicleExpensesCount ?? 0} ${t("transactions")}`)}
          ${renderKpiCard(t("purchaseInventoryExpenses"), formatMoney(k.purchaseInventory), "📦", `${t("combinedExpensesTotal")}: ${formatMoney(k.combinedTotal)}`)}
        `;
                if (summary.categoryBreakdown && summary.categoryBreakdown.length > 0) {
                    breakdownArea.innerHTML = `
            <div class="rounded border border-border bg-surface-muted/30 p-3">
              <div class="text-xs font-semibold text-ink-secondary mb-2">${esc(t("categoryBreakdown"))}</div>
              <div class="flex flex-wrap gap-2">
                ${summary.categoryBreakdown
                        .map((b) => {
                        const src = getExpenseSourceMeta(b.sourceType, srcLabels);
                        return `<div class="inline-flex items-center gap-1.5 rounded border border-border bg-surface px-2.5 py-1 text-[11px]">
                      <span class="rounded px-1.5 py-0.5 text-[10px] font-semibold ${src.badgeClass}">${esc(src.label)}</span>
                      <span class="font-medium text-ink">${esc(localizedName(b.categoryNameAr, b.categoryNameEn))}</span>
                      <span class="font-bold text-danger">${formatMoney(b.totalAmount)}</span>
                      <span class="text-ink-muted">(${b.percentageOfTotal.toFixed(1)}%)</span>
                    </div>`;
                    })
                        .join("")}
              </div>
            </div>
          `;
                }
                else {
                    breakdownArea.innerHTML = "";
                }
                if (pagedRows.items.length === 0) {
                    tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("empty"))}</div>`;
                }
                else {
                    tableArea.innerHTML = `
            <table class="w-full text-start border-collapse text-xs">
              <thead>
                <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold uppercase">
                  <th class="p-2.5 text-start">${esc(t("expenseSourceType"))}</th>
                  <th class="p-2.5 text-start">${esc(t("docNumber"))}</th>
                  <th class="p-2.5 text-center">${esc(t("docDate"))}</th>
                  <th class="p-2.5 text-start">${esc(t("category"))}</th>
                  <th class="p-2.5 text-start">${esc(t("accountName"))}</th>
                  <th class="p-2.5 text-start">${esc(t("beneficiary"))}</th>
                  <th class="p-2.5 text-center">${esc(t("paymentMethod"))}</th>
                  <th class="p-2.5 text-end font-bold text-danger">${esc(t("amount"))}</th>
                  <th class="p-2.5 text-center">${esc(t("status"))}</th>
                </tr>
              </thead>
              <tbody class="divide-y border-border">
                ${pagedRows.items
                        .map((row) => {
                        const src = getExpenseSourceMeta(row.sourceType, srcLabels);
                        const approved = isApprovedExpenseRow(row);
                        return `
                    <tr class="hover:bg-surface-muted/40">
                      <td class="p-2.5"><span class="inline-flex rounded px-2 py-0.5 text-[10px] font-semibold ${src.badgeClass}">${esc(src.label)}</span></td>
                      <td class="p-2.5 font-medium font-mono">${esc(row.expenseNumber)}</td>
                      <td class="p-2.5 text-center text-ink-muted">${formatDate(row.expenseDate)}</td>
                      <td class="p-2.5">${esc(localizedName(row.categoryNameAr, row.categoryNameEn))}</td>
                      <td class="p-2.5 text-ink-muted">${esc(localizedName(row.accountNameAr || "-", row.accountNameEn || "-"))}</td>
                      <td class="p-2.5">${esc(row.beneficiary || "-")}</td>
                      <td class="p-2.5 text-center text-ink-muted">${esc(formatExpensePaymentMethod(row.paymentMethod, pmLabels))}</td>
                      <td class="p-2.5 text-end font-bold text-danger">${formatMoney(row.amount)}</td>
                      <td class="p-2.5 text-center">
                        <span class="inline-flex rounded-full px-2 py-0.5 text-[10px] font-semibold ${approved ? "bg-success-soft text-success" : "bg-amber-100 text-amber-800"}">
                          ${approved ? t("approved") : t("statusPending")}
                        </span>
                      </td>
                    </tr>`;
                    })
                        .join("")}
              </tbody>
            </table>
          `;
                }
                pageBar.innerHTML = `
          <div>${pagedRows.totalCount} ${t("totalRows")} | ${t("pageOf", { page: pagedRows.pageNumber, total: Math.max(pagedRows.totalPages, 1), count: pagedRows.totalCount })}</div>
          <div class="flex items-center gap-2">
            <button type="button" data-prev class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasPreviousPage ? "disabled" : ""}>${esc(t("previous"))}</button>
            <button type="button" data-next class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasNextPage ? "disabled" : ""}>${esc(t("next"))}</button>
          </div>
        `;
                pageBar.querySelector("[data-prev]")?.addEventListener("click", () => {
                    if (pagedRows.hasPreviousPage) {
                        page--;
                        void loadData();
                    }
                });
                pageBar.querySelector("[data-next]")?.addEventListener("click", () => {
                    if (pagedRows.hasNextPage) {
                        page++;
                        void loadData();
                    }
                });
            }
            catch (err) {
                tableArea.innerHTML = `<div class="p-8 text-center text-xs text-danger">${esc(formatApiError(err))}</div>`;
            }
        }
        host.querySelector("[data-filter-btn]")?.addEventListener("click", () => {
            page = 1;
            void loadData();
        });
        bindFinancialYearReset(host, () => {
            page = 1;
            void loadData();
        });
        host.querySelector("[data-excel-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/expenses/export/excel?${buildQuery()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-pdf-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/expenses/export/pdf?${buildQuery()}&lang=${getLang()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        void loadData();
    }
    // ==========================================
    // 10. Master Data Summaries
    // ==========================================
    function renderMasterData(host) {
        let summaryType = MasterDataSummaryType.Customer;
        let page = 1;
        const pageSize = 20;
        const summaryTypeOptions = [
            { value: MasterDataSummaryType.Customer, labelAr: "العملاء", labelEn: "Customers" },
            { value: MasterDataSummaryType.Supplier, labelAr: "الموردون", labelEn: "Suppliers" },
            { value: MasterDataSummaryType.Representative, labelAr: "المناديب", labelEn: "Sales Representatives" },
            { value: MasterDataSummaryType.Product, labelAr: "المنتجات", labelEn: "Products" },
            { value: MasterDataSummaryType.Warehouse, labelAr: "المستودعات", labelEn: "Warehouses" }
        ];
        host.innerHTML = `
      <div class="card p-5 space-y-5 bg-surface">
        <div class="flex flex-wrap items-center justify-between gap-3 border-b border-border pb-3">
          <div class="flex flex-wrap items-center gap-3">
            <h2 class="text-sm font-bold text-ink">${esc(t("tabMasterDataSummary"))}</h2>
            <select data-summary-type class="input-field py-1.5 text-xs">
              ${summaryTypeOptions
            .map((opt) => `<option value="${opt.value}" ${opt.value === summaryType ? "selected" : ""}>${esc(localizedName(opt.labelAr, opt.labelEn))}</option>`)
            .join("")}
            </select>
          </div>
          <div class="flex items-center gap-2">
            <button type="button" data-excel-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportExcel"))}</button>
            <button type="button" data-pdf-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportPdf"))}</button>
          </div>
        </div>

        <div data-cards-host class="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3"></div>
        <div data-table-area class="overflow-x-auto">
          <div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>
        </div>
        <div data-page-bar class="flex items-center justify-between border-t border-border pt-3 text-xs text-ink-secondary"></div>
      </div>
    `;
        const typeSelect = host.querySelector("[data-summary-type]");
        const cardsHost = host.querySelector("[data-cards-host]");
        const tableArea = host.querySelector("[data-table-area]");
        const pageBar = host.querySelector("[data-page-bar]");
        function buildQuery() {
            const q = new URLSearchParams();
            q.set("summaryType", String(summaryType));
            q.set("pageNumber", String(page));
            q.set("pageSize", String(pageSize));
            return q.toString();
        }
        async function loadData() {
            tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
            try {
                const res = await bridge.get(`api/v1/reports/master-data-summary?${buildQuery()}`);
                const { metricCards, pagedRows } = res;
                const isAr = getLang() === "ar";
                cardsHost.innerHTML = metricCards
                    .map((card) => renderKpiCard(localizedName(card.labelAr, card.labelEn), card.value, "📊", card.subtextAr || card.subtextEn
                    ? localizedName(card.subtextAr ?? "", card.subtextEn ?? "")
                    : undefined))
                    .join("");
                if (pagedRows.items.length === 0) {
                    tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("empty"))}</div>`;
                }
                else {
                    tableArea.innerHTML = `
            <table class="w-full text-start border-collapse text-xs">
              <thead>
                <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold uppercase">
                  <th class="p-2.5 text-start">${esc(t("code"))}</th>
                  <th class="p-2.5 text-start">${esc(isAr ? "الاسم" : "Name")}</th>
                  <th class="p-2.5 text-start">${esc(isAr ? "تفاصيل 1" : "Detail 1")}</th>
                  <th class="p-2.5 text-start">${esc(isAr ? "تفاصيل 2" : "Detail 2")}</th>
                  <th class="p-2.5 text-start">${esc(isAr ? "تفاصيل 3" : "Detail 3")}</th>
                  <th class="p-2.5 text-end">${esc(isAr ? "قيمة 1" : "Metric 1")}</th>
                  <th class="p-2.5 text-end">${esc(isAr ? "قيمة 2" : "Metric 2")}</th>
                  <th class="p-2.5 text-center">${esc(t("status"))}</th>
                </tr>
              </thead>
              <tbody class="divide-y divide-border">
                ${pagedRows.items
                        .map((row) => `
                    <tr class="hover:bg-surface-muted/40">
                      <td class="p-2.5 font-medium whitespace-nowrap">${esc(row.code)}</td>
                      <td class="p-2.5 font-semibold text-ink">${esc(localizedName(row.nameAr, row.nameEn))}</td>
                      <td class="p-2.5 text-ink-muted">${esc(row.detail1 || "-")}</td>
                      <td class="p-2.5 text-ink-muted">${esc(row.detail2 || "-")}</td>
                      <td class="p-2.5 text-ink-muted">${esc(row.detail3 || "-")}</td>
                      <td class="p-2.5 text-end font-medium">${formatMoney(row.metricValue1)}</td>
                      <td class="p-2.5 text-end font-medium">${formatMoney(row.metricValue2)}</td>
                      <td class="p-2.5 text-center">
                        <span class="inline-flex rounded-full px-2 py-0.5 text-[10px] font-semibold ${row.isActive ? "bg-emerald-100 text-emerald-800" : "bg-slate-200 text-slate-700"}">
                          ${esc(row.isActive ? t("active") : t("inactive"))}
                        </span>
                      </td>
                    </tr>`)
                        .join("")}
              </tbody>
            </table>
          `;
                }
                pageBar.innerHTML = `
          <div>${pagedRows.totalCount} ${t("totalRows")} | ${t("pageOf", { page: pagedRows.pageNumber, total: Math.max(pagedRows.totalPages, 1), count: pagedRows.totalCount })}</div>
          <div class="flex items-center gap-2">
            <button type="button" data-prev class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasPreviousPage ? "disabled" : ""}>${esc(t("previous"))}</button>
            <button type="button" data-next class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasNextPage ? "disabled" : ""}>${esc(t("next"))}</button>
          </div>
        `;
                pageBar.querySelector("[data-prev]")?.addEventListener("click", () => {
                    if (pagedRows.hasPreviousPage) {
                        page--;
                        void loadData();
                    }
                });
                pageBar.querySelector("[data-next]")?.addEventListener("click", () => {
                    if (pagedRows.hasNextPage) {
                        page++;
                        void loadData();
                    }
                });
            }
            catch (err) {
                cardsHost.innerHTML = "";
                pageBar.innerHTML = "";
                tableArea.innerHTML = `<div class="p-8 text-center text-xs text-danger">${esc(formatApiError(err))}</div>`;
            }
        }
        typeSelect.addEventListener("change", () => {
            summaryType = Number(typeSelect.value);
            page = 1;
            void loadData();
        });
        host.querySelector("[data-excel-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/master-data-summary/export/excel?${buildQuery()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-pdf-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/master-data-summary/export/pdf?${buildQuery()}&lang=${getLang()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        void loadData();
    }
    // ==========================================
    // 12. Vehicle Performance Report
    // ==========================================
    function renderVehiclePerformance(host) {
        let page = 1;
        let pageSize = 20;
        host.innerHTML = `
      <div class="card p-4 space-y-4 bg-surface">
        <div class="flex flex-wrap items-center gap-3">
          <div class="flex flex-col gap-1 text-xs min-w-[220px]">
            <label class="text-ink-secondary font-medium">${esc(t("vehicle"))} <span class="text-danger">*</span></label>
            <select data-vehicle class="input-field py-1 text-xs font-semibold">
              <option value="">${esc(t("selectVehiclePrompt"))}</option>
              ${vehicles.map((v) => `<option value="${v.id}">${esc(v.plateNumber)} - ${esc(v.make)} ${esc(v.model)}</option>`).join("")}
            </select>
          </div>
          <div class="flex items-center gap-2">
            <div class="flex flex-col gap-1 text-xs">
              <label class="text-ink-secondary font-medium">${esc(t("fromDate"))}</label>
              <input type="date" data-from value="${esc(getFinancialYearRange(getRuntimeSettings()).fromDate)}" class="input-field py-1 text-xs" />
            </div>
            <div class="flex flex-col gap-1 text-xs">
              <label class="text-ink-secondary font-medium">${esc(t("toDate"))}</label>
              <input type="date" data-to value="${esc(getFinancialYearRange(getRuntimeSettings()).toDate)}" class="input-field py-1 text-xs" />
            </div>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[160px]">
            <label class="text-ink-secondary font-medium">${esc(t("expenseCategory"))}</label>
            <select data-cat class="input-field py-1 text-xs">
              <option value="">${esc(t("allExpenseTypes"))}</option>
              <option value="1">${esc(t("fuel"))}</option>
              <option value="2">${esc(t("oilsAndFilters"))}</option>
              <option value="3">${esc(t("maintenanceAndRepairs"))}</option>
              <option value="4">${esc(t("tires"))}</option>
              <option value="5">${esc(t("washingAndCleaning"))}</option>
              <option value="6">${esc(t("licensingAndInsurance"))}</option>
              <option value="7">${esc(t("trafficFines"))}</option>
              <option value="8">${esc(localizedName("أخرى", "Other"))}</option>
            </select>
          </div>
          <div class="flex items-end gap-2 mt-auto">
            <button type="button" data-filter-btn class="btn-primary py-1.5 px-3 text-xs font-semibold">${esc(t("filterBtn"))}</button>
            <button type="button" data-reset-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("reset"))}</button>
            <button type="button" data-excel-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportExcel"))}</button>
            <button type="button" data-pdf-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportPdf"))}</button>
            <button type="button" data-print-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">🖨️ ${esc(t("printReport"))}</button>
          </div>
        </div>

        <!-- Vehicle Overview & Responsible Person Info -->
        <div data-vehicle-header-area class="space-y-3"></div>

        <!-- Category Summary Cards -->
        <div data-category-summary-area class="grid grid-cols-2 sm:grid-cols-4 lg:grid-cols-8 gap-2"></div>

        <!-- Detail Table Area -->
        <div data-table-area class="overflow-x-auto"></div>
        <div data-page-bar class="flex items-center justify-between border-t border-border pt-3 text-xs text-ink-secondary"></div>
      </div>
    `;
        const vehicleSelect = host.querySelector("[data-vehicle]");
        const fromInput = host.querySelector("[data-from]");
        const toInput = host.querySelector("[data-to]");
        const catSelect = host.querySelector("[data-cat]");
        const vehicleHeaderArea = host.querySelector("[data-vehicle-header-area]");
        const categorySummaryArea = host.querySelector("[data-category-summary-area]");
        const tableArea = host.querySelector("[data-table-area]");
        const pageBar = host.querySelector("[data-page-bar]");
        function buildQuery() {
            const q = new URLSearchParams();
            q.set("pageNumber", String(page));
            q.set("pageSize", String(pageSize));
            q.set("vehicleId", vehicleSelect.value);
            if (fromInput.value)
                q.set("fromDate", fromInput.value);
            if (toInput.value)
                q.set("toDate", toInput.value);
            if (catSelect.value)
                q.set("expenseType", catSelect.value);
            return q.toString();
        }
        async function loadData() {
            if (!vehicleSelect.value) {
                vehicleHeaderArea.innerHTML = "";
                categorySummaryArea.innerHTML = "";
                tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("selectVehiclePrompt"))}</div>`;
                pageBar.innerHTML = "";
                return;
            }
            if (fromInput.value && toInput.value && fromInput.value > toInput.value) {
                showToast(localizedName("تاريخ البداية لا يمكن أن يكون بعد تاريخ النهاية", "From date cannot be after To date"), "error");
                return;
            }
            tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
            try {
                const res = await bridge.get(`api/v1/reports/vehicle-performance?${buildQuery()}`);
                const { summary, pagedRows } = res;
                const isRtl = getLang() === "ar";
                // 1. Vehicle & Responsible Header
                const currentRep = isRtl
                    ? (summary.currentResponsiblePersonNameAr || summary.currentResponsiblePersonNameEn || "-")
                    : (summary.currentResponsiblePersonNameEn || summary.currentResponsiblePersonNameAr || "-");
                const currentRepCode = summary.currentResponsiblePersonCode ? `(${summary.currentResponsiblePersonCode})` : "";
                vehicleHeaderArea.innerHTML = `
          <div class="grid grid-cols-1 md:grid-cols-3 gap-3">
            <!-- Vehicle Card -->
            <div class="card p-3 bg-surface border border-border flex flex-col justify-between">
              <div class="text-xs font-semibold text-ink-secondary flex items-center justify-between">
                <span>${esc(t("vehicle"))}</span>
                <span class="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-bold bg-primary/10 text-primary">${esc(summary.status)}</span>
              </div>
              <div class="mt-2 text-base font-bold text-ink">${esc(summary.plateNumber)} - ${esc(summary.make)} ${esc(summary.model)}</div>
              <div class="mt-1 text-xs text-ink-muted flex items-center gap-3">
                <span>${esc(t("manufacturingYear"))}: ${summary.manufacturingYear}</span>
                <span>${esc(t("currentOdometer"))}: ${formatVehicleMetric(summary.currentOdometerReading)} km</span>
              </div>
            </div>

            <!-- Responsible Person Card -->
            <div class="card p-3 bg-surface border border-border flex flex-col justify-between">
              <div class="text-xs font-semibold text-ink-secondary flex items-center justify-between">
                <span>${esc(t("currentResponsiblePerson"))}</span>
                <span class="text-base">👤</span>
              </div>
              <div class="mt-2 text-base font-bold text-ink">${esc(currentRep)} ${esc(currentRepCode)}</div>
              ${summary.hasMultipleResponsiblePersonsDuringPeriod
                    ? `<div class="mt-1 text-[11px] font-semibold text-amber-600 flex items-center gap-1">⚠️ ${esc(t("multipleResponsibleNotice"))}</div>`
                    : `<div class="mt-1 text-[11px] text-ink-muted">${esc(summary.currentResponsiblePersonType === 1 ? t("rep") : localizedName("موظف", "Employee"))}</div>`}
            </div>

            <!-- Total Expenses KPI Card -->
            <div class="card p-3 bg-surface border border-border flex flex-col justify-between">
              <div class="text-xs font-semibold text-ink-secondary flex items-center justify-between">
                <span>${esc(t("totalVehicleExpenses"))}</span>
                <span class="text-base">💰</span>
              </div>
              <div class="mt-2 text-xl font-bold text-primary">${formatMoney(summary.totalExpenses)}</div>
              <div class="mt-1 text-xs text-ink-muted">${summary.totalExpenseCount} ${esc(t("totalExpenseRecords"))}</div>
            </div>
          </div>

          <!-- Historical Responsible Persons if changed during period -->
          ${summary.hasMultipleResponsiblePersonsDuringPeriod && summary.responsiblePersonsDuringPeriod.length > 0
                    ? `
            <div class="card p-3 bg-amber-500/5 border border-amber-500/20 rounded-md">
              <div class="text-xs font-bold text-amber-800 mb-1 flex items-center gap-1.5">
                <span>📋</span> ${esc(t("periodResponsiblePersons"))}
              </div>
              <div class="flex flex-wrap gap-2 text-xs">
                ${summary.responsiblePersonsDuringPeriod.map((p) => `
                  <div class="px-2.5 py-1 bg-surface rounded border border-border text-[11px] flex items-center gap-1.5">
                    <span class="font-bold text-ink">${esc(isRtl ? (p.nameAr || p.nameEn) : (p.nameEn || p.nameAr))} (${esc(p.code)})</span>
                    <span class="text-ink-muted">|</span>
                    <span class="text-ink-secondary">${formatDate(p.startDate)} ~ ${p.endDate ? formatDate(p.endDate) : localizedName("الآن", "Now")}</span>
                    ${p.isCurrent ? `<span class="px-1 py-0.2 rounded bg-success/15 text-success text-[10px] font-bold">${esc(localizedName("الحالي", "Current"))}</span>` : ""}
                  </div>
                `).join("")}
              </div>
            </div>
          ` : ""}
        `;
                // 2. Category Summary Breakdown
                categorySummaryArea.innerHTML = summary.categorySummaries.map((c) => `
          <div class="card p-2.5 bg-surface-muted/50 border border-border rounded flex flex-col justify-between">
            <div class="text-[11px] font-semibold text-ink-secondary truncate" title="${esc(localizedName(c.categoryNameAr, c.categoryNameEn))}">
              ${esc(localizedName(c.categoryNameAr, c.categoryNameEn))}
            </div>
            <div class="mt-1 text-sm font-bold text-ink">${formatMoney(c.totalAmount)}</div>
            <div class="mt-0.5 text-[10px] text-ink-muted flex items-center justify-between">
              <span>${c.expenseCount}</span>
              <span class="font-semibold text-primary">${c.percentageOfTotal}%</span>
            </div>
          </div>
        `).join("");
                // 3. Detailed Table
                if (pagedRows.items.length === 0) {
                    tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("empty"))}</div>`;
                }
                else {
                    tableArea.innerHTML = `
            <table class="w-full text-start border-collapse text-xs">
              <thead>
                <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold uppercase">
                  <th class="p-2.5 text-start">${esc(t("expenseDate"))}</th>
                  <th class="p-2.5 text-start font-mono">${esc(t("expenseNumber"))}</th>
                  <th class="p-2.5 text-start">${esc(t("expenseCategory"))}</th>
                  <th class="p-2.5 text-start">${esc(t("description") || "Description")}</th>
                  <th class="p-2.5 text-start">${esc(t("responsiblePersonAtExpense"))}</th>
                  <th class="p-2.5 text-end font-bold">${esc(t("amount"))}</th>
                  <th class="p-2.5 text-end">${esc(t("odometerReading"))}</th>
                  <th class="p-2.5 text-center">${esc(t("fuelLiters"))} / ${esc(t("pricePerLiter"))}</th>
                  <th class="p-2.5 text-start">${esc(t("receiptNumber"))}</th>
                  <th class="p-2.5 text-start">${esc(t("supplier"))}</th>
                </tr>
              </thead>
              <tbody class="divide-y border-border">
                ${pagedRows.items.map((row) => `
                  <tr class="hover:bg-surface-muted/40">
                    <td class="p-2.5 whitespace-nowrap">${formatDate(row.expenseDate)}</td>
                    <td class="p-2.5 font-mono text-ink-secondary">${esc(row.expenseNumber)}</td>
                    <td class="p-2.5 font-semibold text-ink">${esc(localizedName(row.categoryNameAr, row.categoryNameEn))}</td>
                    <td class="p-2.5 max-w-[200px] truncate" title="${esc(row.description)}">${esc(row.description)}</td>
                    <td class="p-2.5 whitespace-nowrap">
                      <span class="font-mono text-ink-muted text-[11px]">${esc(row.responsiblePersonCode)}</span>
                      <span class="font-medium text-ink">${esc(localizedName(row.responsiblePersonNameAr, row.responsiblePersonNameEn))}</span>
                    </td>
                    <td class="p-2.5 text-end font-bold text-ink">${formatMoney(row.amount)}</td>
                    <td class="p-2.5 text-end">${row.odometerReading > 0 ? formatVehicleMetric(row.odometerReading) : "-"}</td>
                    <td class="p-2.5 text-center whitespace-nowrap">
                      ${row.fuelLiters != null ? `${formatVehicleMetric(row.fuelLiters)} L @ ${formatMoney(row.pricePerLiter)}` : "-"}
                    </td>
                    <td class="p-2.5 text-ink-muted">${esc(row.receiptNumber || "-")}</td>
                    <td class="p-2.5 text-ink-muted max-w-[120px] truncate" title="${esc(row.supplierName || "-")}">${esc(row.supplierName || "-")}</td>
                  </tr>
                `).join("")}
              </tbody>
            </table>
          `;
                }
                // 4. Page Bar
                pageBar.innerHTML = `
          <div>${pagedRows.totalCount} ${t("totalRows")} | ${t("pageOf", { page: pagedRows.pageNumber, total: Math.max(pagedRows.totalPages, 1), count: pagedRows.totalCount })}</div>
          <div class="flex items-center gap-2">
            <button type="button" data-prev class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasPreviousPage ? "disabled" : ""}>${esc(t("previous"))}</button>
            <button type="button" data-next class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasNextPage ? "disabled" : ""}>${esc(t("next"))}</button>
          </div>
        `;
                pageBar.querySelector("[data-prev]")?.addEventListener("click", () => {
                    if (pagedRows.hasPreviousPage) {
                        page--;
                        void loadData();
                    }
                });
                pageBar.querySelector("[data-next]")?.addEventListener("click", () => {
                    if (pagedRows.hasNextPage) {
                        page++;
                        void loadData();
                    }
                });
            }
            catch (err) {
                tableArea.innerHTML = `<div class="p-8 text-center text-xs text-danger">${esc(formatApiError(err))}</div>`;
            }
        }
        host.querySelector("[data-filter-btn]")?.addEventListener("click", () => {
            page = 1;
            void loadData();
        });
        bindFinancialYearReset(host, () => {
            page = 1;
            void loadData();
        });
        vehicleSelect.addEventListener("change", () => {
            page = 1;
            void loadData();
        });
        catSelect.addEventListener("change", () => {
            page = 1;
            void loadData();
        });
        host.querySelector("[data-excel-btn]")?.addEventListener("click", async () => {
            if (!vehicleSelect.value) {
                showToast(t("selectVehiclePrompt"), "warning");
                return;
            }
            try {
                await bridge.exportFile(`api/v1/reports/vehicle-performance/export/excel?${buildQuery()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-pdf-btn]")?.addEventListener("click", async () => {
            if (!vehicleSelect.value) {
                showToast(t("selectVehiclePrompt"), "warning");
                return;
            }
            try {
                await bridge.exportFile(`api/v1/reports/vehicle-performance/export/pdf?${buildQuery()}&lang=${getLang()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-print-btn]")?.addEventListener("click", async () => {
            if (!vehicleSelect.value) {
                showToast(t("selectVehiclePrompt"), "warning");
                return;
            }
            try {
                const res = await bridge.get(`api/v1/reports/vehicle-performance?${buildQuery()}&pageSize=10000`);
                const isRtl = getLang() === "ar";
                const dateStr = new Date().toLocaleDateString(isRtl ? "ar-EG" : "en-US");
                const rows = res.pagedRows.items;
                const currentRep = isRtl
                    ? (res.summary.currentResponsiblePersonNameAr || res.summary.currentResponsiblePersonNameEn || "-")
                    : (res.summary.currentResponsiblePersonNameEn || res.summary.currentResponsiblePersonNameAr || "-");
                const printHtmlStr = `
          <div dir="${isRtl ? "rtl" : "ltr"}" style="font-family: system-ui, sans-serif; padding: 20px; color: #1e293b;">
            <div style="border-bottom: 2px solid #e2e8f0; padding-bottom: 12px; margin-bottom: 16px;">
              <h2 style="margin: 0; font-size: 18px;">${esc(t("tabVehiclePerformance"))} - ${esc(res.summary.plateNumber)} (${esc(res.summary.make)} ${esc(res.summary.model)})</h2>
              <div style="font-size: 11px; color: #64748b; margin-top: 4px;">${dateStr}</div>
              <div style="display: flex; gap: 20px; margin-top: 10px; font-size: 12px;">
                <div><strong>${esc(t("currentResponsiblePerson"))}:</strong> ${esc(currentRep)}</div>
                <div><strong>${esc(t("totalVehicleExpenses"))}:</strong> ${formatMoney(res.summary.totalExpenses)}</div>
                <div><strong>${esc(t("totalExpenseRecords"))}:</strong> ${res.summary.totalExpenseCount}</div>
              </div>
            </div>
            <table style="width: 100%; border-collapse: collapse; font-size: 10px; text-align: ${isRtl ? "right" : "left"};">
              <thead>
                <tr style="background-color: #f1f5f9; border-bottom: 2px solid #cbd5e1;">
                  <th style="padding: 6px;">${esc(t("expenseDate"))}</th>
                  <th style="padding: 6px;">${esc(t("expenseNumber"))}</th>
                  <th style="padding: 6px;">${esc(t("expenseCategory"))}</th>
                  <th style="padding: 6px;">${esc(t("description") || "Description")}</th>
                  <th style="padding: 6px;">${esc(t("responsiblePersonAtExpense"))}</th>
                  <th style="padding: 6px; text-align: ${isRtl ? "left" : "right"};">${esc(t("amount"))}</th>
                  <th style="padding: 6px; text-align: ${isRtl ? "left" : "right"};">${esc(t("odometerReading"))}</th>
                  <th style="padding: 6px;">${esc(t("receiptNumber"))}</th>
                  <th style="padding: 6px;">${esc(t("supplier"))}</th>
                </tr>
              </thead>
              <tbody>
                ${rows.map((r) => `
                  <tr style="border-bottom: 1px solid #e2e8f0;">
                    <td style="padding: 6px;">${formatDate(r.expenseDate)}</td>
                    <td style="padding: 6px; font-family: monospace;">${esc(r.expenseNumber)}</td>
                    <td style="padding: 6px;">${esc(isRtl ? r.categoryNameAr : r.categoryNameEn)}</td>
                    <td style="padding: 6px;">${esc(r.description)}</td>
                    <td style="padding: 6px;">${esc(isRtl ? r.responsiblePersonNameAr : r.responsiblePersonNameEn)} (${esc(r.responsiblePersonCode)})</td>
                    <td style="padding: 6px; text-align: ${isRtl ? "left" : "right"}; font-weight: bold;">${formatMoney(r.amount)}</td>
                    <td style="padding: 6px; text-align: ${isRtl ? "left" : "right"};">${r.odometerReading > 0 ? formatVehicleMetric(r.odometerReading) : "-"}</td>
                    <td style="padding: 6px;">${esc(r.receiptNumber || "-")}</td>
                    <td style="padding: 6px;">${esc(r.supplierName || "-")}</td>
                  </tr>
                `).join("")}
              </tbody>
            </table>
          </div>
        `;
                printHtml(printHtmlStr);
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        void loadData();
    }
    // ==========================================
    // 13. Customers Without Collections Report
    // ==========================================
    function renderCustomersWithoutCollections(host) {
        let page = 1;
        let pageSize = 20;
        let sortBy = "CustomerName";
        let sortDescending = false;
        const initialFy = getFinancialYearRange(getRuntimeSettings());
        host.innerHTML = `
      <div class="card p-4 space-y-4 bg-surface">
        <div class="flex flex-wrap items-center gap-3">
          <div class="flex flex-col gap-1 text-xs min-w-[200px]">
            <label class="text-ink-secondary font-medium">${esc(t("salesRep"))}</label>
            <select data-rep class="input-field py-1 text-xs">
              <option value="">${esc(t("allRepresentatives"))}</option>
              ${reps.map((r) => `<option value="${r.id}">${esc(r.code)} - ${esc(localizedName(r.nameAr, r.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex items-center gap-2">
            <div class="flex flex-col gap-1 text-xs">
              <label class="text-ink-secondary font-medium">${esc(t("fromDate"))}</label>
              <input type="date" data-from class="input-field py-1 text-xs" value="${esc(initialFy.fromDate)}" />
            </div>
            <div class="flex flex-col gap-1 text-xs">
              <label class="text-ink-secondary font-medium">${esc(t("toDate"))}</label>
              <input type="date" data-to class="input-field py-1 text-xs" value="${esc(initialFy.toDate)}" />
            </div>
          </div>
          <div class="flex items-end gap-2 mt-auto">
            <button type="button" data-filter-btn class="btn-primary py-1.5 px-3 text-xs font-semibold">${esc(t("filterBtn"))}</button>
            <button type="button" data-reset-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("reset"))}</button>
            <button type="button" data-excel-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportExcel"))}</button>
            <button type="button" data-pdf-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportPdf"))}</button>
            <button type="button" data-print-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">🖨️ ${esc(t("printReport"))}</button>
          </div>
        </div>

        <!-- Summary KPI Cards -->
        <div data-kpi-area class="grid grid-cols-1 sm:grid-cols-3 gap-3"></div>

        <!-- Table Area -->
        <div data-table-area class="overflow-x-auto"></div>
        <div data-page-bar class="flex items-center justify-between border-t border-border pt-3 text-xs text-ink-secondary"></div>
      </div>
    `;
        const repSelect = host.querySelector("[data-rep]");
        const fromInput = host.querySelector("[data-from]");
        const toInput = host.querySelector("[data-to]");
        const kpiArea = host.querySelector("[data-kpi-area]");
        const tableArea = host.querySelector("[data-table-area]");
        const pageBar = host.querySelector("[data-page-bar]");
        function buildQuery() {
            const q = new URLSearchParams();
            q.set("pageNumber", String(page));
            q.set("pageSize", String(pageSize));
            if (fromInput.value)
                q.set("fromDate", fromInput.value);
            if (toInput.value)
                q.set("toDate", toInput.value);
            if (repSelect.value)
                q.set("representativeId", repSelect.value);
            if (sortBy)
                q.set("sortBy", sortBy);
            q.set("sortDescending", String(sortDescending));
            return q.toString();
        }
        function getSortIcon(column) {
            if (sortBy !== column)
                return '<span class="opacity-30 inline-block text-[10px] mx-1">⇅</span>';
            return sortDescending ? '<span class="text-primary inline-block text-[10px] mx-1">▼</span>' : '<span class="text-primary inline-block text-[10px] mx-1">▲</span>';
        }
        async function loadData() {
            if (fromInput.value && toInput.value && fromInput.value > toInput.value) {
                showToast(localizedName("تاريخ البداية لا يمكن أن يكون بعد تاريخ النهاية", "From date cannot be after To date"), "error");
                return;
            }
            tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
            try {
                const res = await bridge.get(`api/v1/reports/customers-without-collections?${buildQuery()}`);
                const { summary, pagedRows } = res;
                const isRtl = getLang() === "ar";
                const repTitle = summary.representativeCode
                    ? `${esc(isRtl ? summary.representativeNameAr ?? "" : summary.representativeNameEn ?? "")} (${esc(summary.representativeCode)})`
                    : esc(t("allRepresentatives"));
                kpiArea.innerHTML = `
          ${renderKpiCard(t("totalCustomersWithoutCollections"), String(summary.totalCustomersCount), "👥")}
          ${renderKpiCard(t("totalOutstandingBalanceKpi"), formatMoney(summary.totalOutstandingBalance), "⚖️")}
          ${renderKpiCard(t("salesRep"), repTitle, "👤")}
        `;
                if (pagedRows.items.length === 0) {
                    tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(localizedName("لا توجد نتائج مطابقة للفلاتر المحددة", "No records found matching the selected filters"))}</div>`;
                }
                else {
                    tableArea.innerHTML = `
            <table class="w-full text-start border-collapse text-xs">
              <thead>
                <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold select-none">
                  <th class="p-2.5 text-start w-28">${esc(t("code"))}</th>
                  <th class="p-2.5 text-start cursor-pointer hover:text-ink transition-colors" data-sort="CustomerName">
                    ${esc(t("customerName"))} ${getSortIcon("CustomerName")}
                  </th>
                  <th class="p-2.5 text-start cursor-pointer hover:text-ink transition-colors" data-sort="Representative">
                    ${esc(t("salesRep"))} ${getSortIcon("Representative")}
                  </th>
                  <th class="p-2.5 text-center cursor-pointer hover:text-ink transition-colors" data-sort="LastCollectionDate">
                    ${esc(t("lastCollectionDate"))} ${getSortIcon("LastCollectionDate")}
                  </th>
                  <th class="p-2.5 text-end cursor-pointer hover:text-ink transition-colors" data-sort="CurrentBalance">
                    ${esc(t("currentOutstandingBalance"))} ${getSortIcon("CurrentBalance")}
                  </th>
                </tr>
              </thead>
              <tbody class="divide-y divide-border">
                ${pagedRows.items
                        .map((row) => {
                        const custName = isRtl ? row.customerNameAr : row.customerNameEn;
                        const repName = isRtl
                            ? (row.salesRepresentativeNameAr || row.salesRepresentativeNameEn || "-")
                            : (row.salesRepresentativeNameEn || row.salesRepresentativeNameAr || "-");
                        const repDisplay = row.salesRepresentativeCode
                            ? `${esc(repName)} <span class="text-ink-muted text-[11px]">(${esc(row.salesRepresentativeCode)})</span>`
                            : esc(repName);
                        const lastCollectionBadge = row.lastCollectionDate
                            ? `<span class="font-medium">${formatDate(row.lastCollectionDate)}</span>`
                            : `<span class="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-medium bg-amber-500/10 text-amber-700 dark:text-amber-400 border border-amber-200 dark:border-amber-800">${esc(t("neverCollected"))}</span>`;
                        const balanceClass = row.currentOutstandingBalance > 0
                            ? "text-danger font-bold"
                            : row.currentOutstandingBalance < 0
                                ? "text-success font-medium"
                                : "text-ink-muted";
                        return `
                      <tr class="hover:bg-surface-muted/40 transition-colors">
                        <td class="p-2.5 font-mono text-ink-muted">${esc(row.customerCode)}</td>
                        <td class="p-2.5 font-medium text-ink">${esc(custName)}</td>
                        <td class="p-2.5">${repDisplay}</td>
                        <td class="p-2.5 text-center">${lastCollectionBadge}</td>
                        <td class="p-2.5 text-end ${balanceClass}">${formatMoney(row.currentOutstandingBalance)}</td>
                      </tr>
                    `;
                    })
                        .join("")}
              </tbody>
            </table>
          `;
                    tableArea.querySelectorAll("[data-sort]").forEach((th) => {
                        th.addEventListener("click", () => {
                            const col = th.dataset.sort;
                            if (sortBy === col) {
                                sortDescending = !sortDescending;
                            }
                            else {
                                sortBy = col;
                                sortDescending = false;
                            }
                            page = 1;
                            void loadData();
                        });
                    });
                }
                pageBar.innerHTML = `
          <div>${pagedRows.totalCount} ${t("totalRows")} | ${t("pageOf", { page: pagedRows.pageNumber, total: Math.max(pagedRows.totalPages, 1), count: pagedRows.totalCount })}</div>
          <div class="flex items-center gap-2">
            <button type="button" data-prev class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasPreviousPage ? "disabled" : ""}>${esc(t("previous"))}</button>
            <button type="button" data-next class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasNextPage ? "disabled" : ""}>${esc(t("next"))}</button>
          </div>
        `;
                pageBar.querySelector("[data-prev]")?.addEventListener("click", () => {
                    if (pagedRows.hasPreviousPage) {
                        page--;
                        void loadData();
                    }
                });
                pageBar.querySelector("[data-next]")?.addEventListener("click", () => {
                    if (pagedRows.hasNextPage) {
                        page++;
                        void loadData();
                    }
                });
            }
            catch (err) {
                tableArea.innerHTML = `<div class="p-8 text-center text-xs text-danger">${esc(formatApiError(err))}</div>`;
            }
        }
        host.querySelector("[data-filter-btn]")?.addEventListener("click", () => {
            page = 1;
            void loadData();
        });
        bindFinancialYearReset(host, () => {
            page = 1;
            void loadData();
        });
        host.querySelector("[data-excel-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/customers-without-collections/export/excel?${buildQuery()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-pdf-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/customers-without-collections/export/pdf?${buildQuery()}&lang=${getLang()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-print-btn]")?.addEventListener("click", async () => {
            try {
                const res = await bridge.get(`api/v1/reports/customers-without-collections?${buildQuery()}&pageSize=10000`);
                const isRtl = getLang() === "ar";
                const dateStr = new Date().toLocaleDateString(isRtl ? "ar-EG" : "en-US");
                const rows = res.pagedRows.items;
                const repFilterTitle = res.summary.representativeCode
                    ? `${isRtl ? res.summary.representativeNameAr ?? "" : res.summary.representativeNameEn ?? ""} (${res.summary.representativeCode})`
                    : (isRtl ? "جميع المناديب" : "All Representatives");
                const printHtmlStr = `
          <div dir="${isRtl ? "rtl" : "ltr"}" style="font-family: system-ui, sans-serif; padding: 20px; color: #1e293b;">
            <div style="border-bottom: 2px solid #e2e8f0; padding-bottom: 12px; margin-bottom: 16px;">
              <h2 style="margin: 0; font-size: 18px;">${esc(t("customersWithoutCollectionsTitle"))}</h2>
              <div style="font-size: 11px; color: #64748b; margin-top: 4px;">${dateStr}</div>
              <div style="display: flex; gap: 20px; margin-top: 10px; font-size: 12px;">
                <div><strong>${esc(t("salesRep"))}:</strong> ${esc(repFilterTitle)}</div>
                ${fromInput.value ? `<div><strong>${esc(t("fromDate"))}:</strong> ${fromInput.value}</div>` : ""}
                ${toInput.value ? `<div><strong>${esc(t("toDate"))}:</strong> ${toInput.value}</div>` : ""}
                <div><strong>${esc(t("totalCustomersWithoutCollections"))}:</strong> ${res.summary.totalCustomersCount}</div>
                <div><strong>${esc(t("totalOutstandingBalanceKpi"))}:</strong> ${formatMoney(res.summary.totalOutstandingBalance)}</div>
              </div>
            </div>
            <table style="width: 100%; border-collapse: collapse; font-size: 11px; text-align: ${isRtl ? "right" : "left"};">
              <thead>
                <tr style="background-color: #f1f5f9; border-bottom: 2px solid #cbd5e1;">
                  <th style="padding: 8px;">${esc(t("code"))}</th>
                  <th style="padding: 8px;">${esc(t("customerName"))}</th>
                  <th style="padding: 8px;">${esc(t("salesRep"))}</th>
                  <th style="padding: 8px; text-align: center;">${esc(t("lastCollectionDate"))}</th>
                  <th style="padding: 8px; text-align: ${isRtl ? "left" : "right"};">${esc(t("currentOutstandingBalance"))}</th>
                </tr>
              </thead>
              <tbody>
                ${rows.map((r) => {
                    const cName = isRtl ? r.customerNameAr : r.customerNameEn;
                    const rName = isRtl
                        ? (r.salesRepresentativeNameAr || r.salesRepresentativeNameEn || "-")
                        : (r.salesRepresentativeNameEn || r.salesRepresentativeNameAr || "-");
                    const rDisplay = r.salesRepresentativeCode ? `${rName} (${r.salesRepresentativeCode})` : rName;
                    const lastCol = r.lastCollectionDate ? formatDate(r.lastCollectionDate) : (isRtl ? "لم يتم التحصيل سابقاً" : "Never Collected");
                    return `
                    <tr style="border-bottom: 1px solid #e2e8f0;">
                      <td style="padding: 8px; font-family: monospace;">${esc(r.customerCode)}</td>
                      <td style="padding: 8px; font-weight: 500;">${esc(cName)}</td>
                      <td style="padding: 8px;">${esc(rDisplay)}</td>
                      <td style="padding: 8px; text-align: center;">${esc(lastCol)}</td>
                      <td style="padding: 8px; text-align: ${isRtl ? "left" : "right"}; font-weight: bold;">${formatMoney(r.currentOutstandingBalance)}</td>
                    </tr>
                  `;
                }).join("")}
              </tbody>
              <tfoot>
                <tr style="background-color: #f8fafc; border-top: 2px solid #cbd5e1; font-weight: bold;">
                  <td colspan="4" style="padding: 8px; text-align: ${isRtl ? "left" : "right"};">${esc(t("totalOutstandingBalanceKpi"))}:</td>
                  <td style="padding: 8px; text-align: ${isRtl ? "left" : "right"};">${formatMoney(res.summary.totalOutstandingBalance)}</td>
                </tr>
              </tfoot>
            </table>
          </div>
        `;
                printHtml(printHtmlStr);
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        void loadData();
    }
    // ==========================================
    // 14. Inactive Customers Report
    // ==========================================
    function renderInactiveCustomers(host) {
        let page = 1;
        let pageSize = 20;
        let sortBy = "CustomerName";
        let sortDescending = false;
        host.innerHTML = `
      <div class="card p-4 space-y-4 bg-surface">
        <div class="flex flex-wrap items-center gap-3">
          <div class="flex flex-col gap-1 text-xs min-w-[200px]">
            <label class="text-ink-secondary font-medium">${esc(t("salesRep"))}</label>
            <select data-rep class="input-field py-1 text-xs">
              <option value="">${esc(t("allRepresentatives"))}</option>
              ${reps.map((r) => `<option value="${r.id}">${esc(r.code)} - ${esc(localizedName(r.nameAr, r.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[150px]">
            <label class="text-ink-secondary font-medium">${esc(t("inactivityPeriod"))}</label>
            <select data-inactivity class="input-field py-1 text-xs font-semibold">
              <option value="30" selected>${esc(t("days30"))}</option>
              <option value="60">${esc(t("days60"))}</option>
              <option value="90">${esc(t("days90"))}</option>
            </select>
          </div>
          <div class="flex items-end gap-2 mt-auto">
            <button type="button" data-filter-btn class="btn-primary py-1.5 px-3 text-xs font-semibold">${esc(t("filterBtn"))}</button>
            <button type="button" data-excel-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportExcel"))}</button>
            <button type="button" data-pdf-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportPdf"))}</button>
            <button type="button" data-print-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">🖨️ ${esc(t("printReport"))}</button>
          </div>
        </div>

        <!-- Summary KPI Cards -->
        <div data-kpi-area class="grid grid-cols-1 sm:grid-cols-4 gap-3"></div>

        <!-- Table Area -->
        <div data-table-area class="overflow-x-auto"></div>
        <div data-page-bar class="flex items-center justify-between border-t border-border pt-3 text-xs text-ink-secondary"></div>
      </div>
    `;
        const repSelect = host.querySelector("[data-rep]");
        const inactivitySelect = host.querySelector("[data-inactivity]");
        const kpiArea = host.querySelector("[data-kpi-area]");
        const tableArea = host.querySelector("[data-table-area]");
        const pageBar = host.querySelector("[data-page-bar]");
        function buildQuery() {
            const q = new URLSearchParams();
            q.set("pageNumber", String(page));
            q.set("pageSize", String(pageSize));
            q.set("inactivityDays", inactivitySelect.value || "30");
            if (repSelect.value)
                q.set("representativeId", repSelect.value);
            if (sortBy)
                q.set("sortBy", sortBy);
            q.set("sortDescending", String(sortDescending));
            return q.toString();
        }
        function getSortIcon(column) {
            if (sortBy !== column)
                return '<span class="opacity-30 inline-block text-[10px] mx-1">⇅</span>';
            return sortDescending ? '<span class="text-primary inline-block text-[10px] mx-1">▼</span>' : '<span class="text-primary inline-block text-[10px] mx-1">▲</span>';
        }
        async function loadData() {
            tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
            try {
                const res = await bridge.get(`api/v1/reports/inactive-customers?${buildQuery()}`);
                const { summary, pagedRows } = res;
                const isRtl = getLang() === "ar";
                const repTitle = summary.representativeCode
                    ? `${esc(isRtl ? summary.representativeNameAr ?? "" : summary.representativeNameEn ?? "")} (${esc(summary.representativeCode)})`
                    : esc(t("allRepresentatives"));
                kpiArea.innerHTML = `
          ${renderKpiCard(t("totalInactiveCustomers"), String(summary.totalCustomersCount), "👥")}
          ${renderKpiCard(t("totalOutstandingBalanceKpi"), formatMoney(summary.totalOutstandingBalance), "⚖️")}
          ${renderKpiCard(t("inactivityPeriod"), `${summary.inactivityDays} ${esc(isRtl ? "يوماً" : "Days")}`, "⏳")}
          ${renderKpiCard(t("salesRep"), repTitle, "👤")}
        `;
                if (pagedRows.items.length === 0) {
                    tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(localizedName("لا توجد نتائج مطابقة للفلاتر المحددة", "No records found matching the selected filters"))}</div>`;
                }
                else {
                    tableArea.innerHTML = `
            <table class="w-full text-start border-collapse text-xs">
              <thead>
                <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold select-none">
                  <th class="p-2.5 text-start w-28">${esc(t("code"))}</th>
                  <th class="p-2.5 text-start cursor-pointer hover:text-ink transition-colors" data-sort="CustomerName">
                    ${esc(t("customerName"))} ${getSortIcon("CustomerName")}
                  </th>
                  <th class="p-2.5 text-start cursor-pointer hover:text-ink transition-colors" data-sort="Representative">
                    ${esc(t("salesRep"))} ${getSortIcon("Representative")}
                  </th>
                  <th class="p-2.5 text-center cursor-pointer hover:text-ink transition-colors" data-sort="LastSaleDate">
                    ${esc(t("lastSaleDate"))} ${getSortIcon("LastSaleDate")}
                  </th>
                  <th class="p-2.5 text-center cursor-pointer hover:text-ink transition-colors" data-sort="LastCollectionDate">
                    ${esc(t("lastCollectionDate"))} ${getSortIcon("LastCollectionDate")}
                  </th>
                  <th class="p-2.5 text-center cursor-pointer hover:text-ink transition-colors" data-sort="LastActivityDate">
                    ${esc(t("lastActivityDate"))} ${getSortIcon("LastActivityDate")}
                  </th>
                  <th class="p-2.5 text-center cursor-pointer hover:text-ink transition-colors" data-sort="DaysSinceLastActivity">
                    ${esc(t("daysSinceLastActivity"))} ${getSortIcon("DaysSinceLastActivity")}
                  </th>
                  <th class="p-2.5 text-end cursor-pointer hover:text-ink transition-colors" data-sort="CurrentBalance">
                    ${esc(t("currentOutstandingBalance"))} ${getSortIcon("CurrentBalance")}
                  </th>
                </tr>
              </thead>
              <tbody class="divide-y divide-border">
                ${pagedRows.items
                        .map((row) => {
                        const custName = isRtl ? row.customerNameAr : row.customerNameEn;
                        const repName = isRtl
                            ? (row.salesRepresentativeNameAr || row.salesRepresentativeNameEn || "-")
                            : (row.salesRepresentativeNameEn || row.salesRepresentativeNameAr || "-");
                        const repDisplay = row.salesRepresentativeCode
                            ? `${esc(repName)} <span class="text-ink-muted text-[11px]">(${esc(row.salesRepresentativeCode)})</span>`
                            : esc(repName);
                        const lastSaleDisplay = row.lastSaleDate ? formatDate(row.lastSaleDate) : "-";
                        const lastCollectionDisplay = row.lastCollectionDate ? formatDate(row.lastCollectionDate) : "-";
                        const lastActivityDisplay = row.lastActivityDate ? formatDate(row.lastActivityDate) : "-";
                        const daysBadge = row.daysSinceLastActivity != null
                            ? `<span class="inline-flex items-center px-2 py-0.5 rounded text-[11px] font-semibold bg-danger/10 text-danger border border-danger/20">${row.daysSinceLastActivity}</span>`
                            : "-";
                        const balanceClass = row.currentOutstandingBalance > 0
                            ? "text-danger font-bold"
                            : row.currentOutstandingBalance < 0
                                ? "text-success font-bold"
                                : "text-ink-muted font-medium";
                        return `
                      <tr class="hover:bg-surface-muted/40 transition-colors">
                        <td class="p-2.5 font-mono text-ink-muted">${esc(row.customerCode)}</td>
                        <td class="p-2.5 font-medium text-ink">${esc(custName)}</td>
                        <td class="p-2.5">${repDisplay}</td>
                        <td class="p-2.5 text-center font-mono">${lastSaleDisplay}</td>
                        <td class="p-2.5 text-center font-mono">${lastCollectionDisplay}</td>
                        <td class="p-2.5 text-center font-mono font-medium">${lastActivityDisplay}</td>
                        <td class="p-2.5 text-center">${daysBadge}</td>
                        <td class="p-2.5 text-end ${balanceClass}">${formatMoney(row.currentOutstandingBalance)}</td>
                      </tr>
                    `;
                    })
                        .join("")}
              </tbody>
            </table>
          `;
                    tableArea.querySelectorAll("[data-sort]").forEach((th) => {
                        th.addEventListener("click", () => {
                            const col = th.dataset.sort;
                            if (sortBy === col) {
                                sortDescending = !sortDescending;
                            }
                            else {
                                sortBy = col;
                                sortDescending = false;
                            }
                            page = 1;
                            void loadData();
                        });
                    });
                }
                pageBar.innerHTML = `
          <div>${pagedRows.totalCount} ${t("totalRows")} | ${t("pageOf", { page: pagedRows.pageNumber, total: Math.max(pagedRows.totalPages, 1), count: pagedRows.totalCount })}</div>
          <div class="flex items-center gap-2">
            <button type="button" data-prev class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasPreviousPage ? "disabled" : ""}>${esc(t("previous"))}</button>
            <button type="button" data-next class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasNextPage ? "disabled" : ""}>${esc(t("next"))}</button>
          </div>
        `;
                pageBar.querySelector("[data-prev]")?.addEventListener("click", () => {
                    if (pagedRows.hasPreviousPage) {
                        page--;
                        void loadData();
                    }
                });
                pageBar.querySelector("[data-next]")?.addEventListener("click", () => {
                    if (pagedRows.hasNextPage) {
                        page++;
                        void loadData();
                    }
                });
            }
            catch (err) {
                tableArea.innerHTML = `<div class="p-8 text-center text-xs text-danger">${esc(formatApiError(err))}</div>`;
            }
        }
        host.querySelector("[data-filter-btn]")?.addEventListener("click", () => {
            page = 1;
            void loadData();
        });
        host.querySelector("[data-excel-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/inactive-customers/export/excel?${buildQuery()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-pdf-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/inactive-customers/export/pdf?${buildQuery()}&lang=${getLang()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-print-btn]")?.addEventListener("click", async () => {
            try {
                const res = await bridge.get(`api/v1/reports/inactive-customers?${buildQuery()}&pageSize=10000`);
                const isRtl = getLang() === "ar";
                const dateStr = new Date().toLocaleDateString(isRtl ? "ar-EG" : "en-US");
                const rows = res.pagedRows.items;
                const repFilterTitle = res.summary.representativeCode
                    ? `${isRtl ? res.summary.representativeNameAr ?? "" : res.summary.representativeNameEn ?? ""} (${res.summary.representativeCode})`
                    : (isRtl ? "جميع المناديب" : "All Representatives");
                const printHtmlStr = `
          <div dir="${isRtl ? "rtl" : "ltr"}" style="font-family: system-ui, sans-serif; padding: 20px; color: #1e293b;">
            <div style="border-bottom: 2px solid #e2e8f0; padding-bottom: 12px; margin-bottom: 16px;">
              <h2 style="margin: 0; font-size: 18px;">${esc(t("inactiveCustomersTitle"))}</h2>
              <div style="font-size: 11px; color: #64748b; margin-top: 4px;">${dateStr}</div>
              <div style="display: flex; gap: 20px; margin-top: 10px; font-size: 12px;">
                <div><strong>${esc(t("salesRep"))}:</strong> ${esc(repFilterTitle)}</div>
                <div><strong>${esc(t("inactivityPeriod"))}:</strong> ${res.summary.inactivityDays} ${isRtl ? "يوماً" : "Days"}</div>
                <div><strong>${esc(t("totalInactiveCustomers"))}:</strong> ${res.summary.totalCustomersCount}</div>
                <div><strong>${esc(t("totalOutstandingBalanceKpi"))}:</strong> ${formatMoney(res.summary.totalOutstandingBalance)}</div>
              </div>
            </div>
            <table style="width: 100%; border-collapse: collapse; font-size: 11px; text-align: ${isRtl ? "right" : "left"};">
              <thead>
                <tr style="background-color: #f1f5f9; border-bottom: 2px solid #cbd5e1;">
                  <th style="padding: 8px;">${esc(t("code"))}</th>
                  <th style="padding: 8px;">${esc(t("customerName"))}</th>
                  <th style="padding: 8px;">${esc(t("salesRep"))}</th>
                  <th style="padding: 8px; text-align: center;">${esc(t("lastSaleDate"))}</th>
                  <th style="padding: 8px; text-align: center;">${esc(t("lastCollectionDate"))}</th>
                  <th style="padding: 8px; text-align: center;">${esc(t("lastActivityDate"))}</th>
                  <th style="padding: 8px; text-align: center;">${esc(t("daysSinceLastActivity"))}</th>
                  <th style="padding: 8px; text-align: ${isRtl ? "left" : "right"};">${esc(t("currentOutstandingBalance"))}</th>
                </tr>
              </thead>
              <tbody>
                ${rows.map((r) => {
                    const cName = isRtl ? r.customerNameAr : r.customerNameEn;
                    const rName = isRtl
                        ? (r.salesRepresentativeNameAr || r.salesRepresentativeNameEn || "-")
                        : (r.salesRepresentativeNameEn || r.salesRepresentativeNameAr || "-");
                    const rDisplay = r.salesRepresentativeCode ? `${rName} (${r.salesRepresentativeCode})` : rName;
                    const lastSale = r.lastSaleDate ? formatDate(r.lastSaleDate) : "-";
                    const lastCol = r.lastCollectionDate ? formatDate(r.lastCollectionDate) : "-";
                    const lastAct = r.lastActivityDate ? formatDate(r.lastActivityDate) : "-";
                    const daysSince = r.daysSinceLastActivity != null ? String(r.daysSinceLastActivity) : "-";
                    return `
                    <tr style="border-bottom: 1px solid #e2e8f0;">
                      <td style="padding: 8px; font-family: monospace;">${esc(r.customerCode)}</td>
                      <td style="padding: 8px; font-weight: 500;">${esc(cName)}</td>
                      <td style="padding: 8px;">${esc(rDisplay)}</td>
                      <td style="padding: 8px; text-align: center;">${esc(lastSale)}</td>
                      <td style="padding: 8px; text-align: center;">${esc(lastCol)}</td>
                      <td style="padding: 8px; text-align: center;">${esc(lastAct)}</td>
                      <td style="padding: 8px; text-align: center;">${esc(daysSince)}</td>
                      <td style="padding: 8px; text-align: ${isRtl ? "left" : "right"}; font-weight: bold;">${formatMoney(r.currentOutstandingBalance)}</td>
                    </tr>
                  `;
                }).join("")}
              </tbody>
              <tfoot>
                <tr style="background-color: #f8fafc; border-top: 2px solid #cbd5e1; font-weight: bold;">
                  <td colspan="7" style="padding: 8px; text-align: ${isRtl ? "left" : "right"};">${esc(t("totalOutstandingBalanceKpi"))}:</td>
                  <td style="padding: 8px; text-align: ${isRtl ? "left" : "right"};">${formatMoney(res.summary.totalOutstandingBalance)}</td>
                </tr>
              </tfoot>
            </table>
          </div>
        `;
                printHtml(printHtmlStr);
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        void loadData();
    }
    // ==========================================
    // 15. New Customers by Representative
    // ==========================================
    function renderNewCustomersByRep(host) {
        let page = 1;
        let pageSize = 20;
        const initialFy = getFinancialYearRange(getRuntimeSettings());
        const baseYear = initialFy.financialYear;
        const yearOptions = [baseYear - 3, baseYear - 2, baseYear - 1, baseYear, baseYear + 1];
        host.innerHTML = `
      <div class="card p-4 space-y-4 bg-surface">
        <div class="flex flex-wrap items-center justify-between gap-2 border-b border-border pb-3">
          <div>
            <h2 class="text-sm font-bold text-ink">${esc(t("newCustomersByRepTitle"))}</h2>
            <p class="text-[11px] text-ink-muted mt-0.5" data-period-note></p>
          </div>
        </div>

        <!-- Filter Bar -->
        <div class="flex flex-wrap items-center gap-3">
          <div class="flex flex-col gap-1 text-xs min-w-[130px]">
            <label class="text-ink-secondary font-medium">${esc(t("financialYear"))}</label>
            <select data-fy class="input-field py-1 text-xs font-semibold">
              ${yearOptions.map((y) => `<option value="${y}" ${y === baseYear ? "selected" : ""}>${y}</option>`).join("")}
            </select>
          </div>
          <div class="flex flex-col gap-1 text-xs min-w-[190px]">
            <label class="text-ink-secondary font-medium">${esc(t("salesRep"))}</label>
            <select data-rep class="input-field py-1 text-xs">
              <option value="">${esc(t("allRepresentatives"))}</option>
              ${reps.map((r) => `<option value="${r.id}">${esc(r.code)} - ${esc(localizedName(r.nameAr, r.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div class="flex items-end gap-2 mt-auto">
            <button type="button" data-filter-btn class="btn-primary py-1.5 px-3 text-xs font-semibold">${esc(t("filterBtn"))}</button>
            <button type="button" data-reset-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("reset"))}</button>
            <button type="button" data-excel-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportExcel"))}</button>
            <button type="button" data-pdf-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">${esc(t("exportPdf"))}</button>
            <button type="button" data-print-btn class="btn-secondary py-1.5 px-3 text-xs font-semibold">🖨️ ${esc(t("printReport"))}</button>
          </div>
        </div>

        <!-- Summary KPI Cards -->
        <div data-kpi-area class="grid grid-cols-1 sm:grid-cols-3 gap-3"></div>

        <!-- Per-Representative Breakdown -->
        <div data-breakdown-area class="hidden"></div>

        <!-- Table Area -->
        <div data-table-area class="overflow-x-auto"></div>
        <div data-page-bar class="flex items-center justify-between border-t border-border pt-3 text-xs text-ink-secondary"></div>
      </div>
    `;
        const fySelect = host.querySelector("[data-fy]");
        const repSelect = host.querySelector("[data-rep]");
        const periodNote = host.querySelector("[data-period-note]");
        const kpiArea = host.querySelector("[data-kpi-area]");
        const breakdownArea = host.querySelector("[data-breakdown-area]");
        const tableArea = host.querySelector("[data-table-area]");
        const pageBar = host.querySelector("[data-page-bar]");
        function buildQuery() {
            const params = new URLSearchParams();
            if (fySelect.value)
                params.set("financialYear", fySelect.value);
            if (repSelect.value)
                params.set("representativeId", repSelect.value);
            params.set("pageNumber", String(page));
            params.set("pageSize", String(pageSize));
            return params.toString();
        }
        async function loadData() {
            tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}...</div>`;
            try {
                const res = await bridge.get(`api/v1/reports/new-customers-by-representative?${buildQuery()}`);
                const s = res.summary;
                const { pagedRows } = res;
                const periodLabel = `${formatDate(s.periodStartDate)} — ${formatDate(s.periodEndDate)}`;
                periodNote.textContent = `${t("financialYear")}: ${s.financialYear} (${periodLabel})`;
                const repFilterLabel = s.representativeId
                    ? `${s.representativeCode ? `${s.representativeCode} - ` : ""}${localizedName(s.representativeNameAr || "", s.representativeNameEn || "")}`
                    : t("allRepresentatives");
                kpiArea.innerHTML = [
                    renderKpiCard(t("totalNewCustomers"), String(s.totalNewCustomersCount), "👥"),
                    renderKpiCard(t("financialYear"), String(s.financialYear), "📅", periodLabel),
                    renderKpiCard(t("salesRep"), repFilterLabel, "🧑‍💼", `${s.representativeBreakdown.length} ${localizedName("مندوب", "Rep(s)")}`)
                ].join("");
                if (s.representativeBreakdown.length > 0) {
                    breakdownArea.classList.remove("hidden");
                    breakdownArea.innerHTML = `
            <div class="rounded-control border border-border bg-surface-muted/40 p-3">
              <div class="text-xs font-semibold text-ink-secondary mb-2">${esc(localizedName("ملخص العملاء الجدد حسب المندوب", "New Customers Summary by Representative"))}</div>
              <div class="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-2">
                ${s.representativeBreakdown
                        .map((b) => `
                  <div class="flex items-center justify-between rounded-control border border-border bg-surface px-3 py-2 text-xs">
                    <span class="truncate font-medium text-ink">${esc(b.representativeCode)} - ${esc(localizedName(b.representativeNameAr, b.representativeNameEn))}</span>
                    <span class="ms-2 inline-flex items-center rounded-full bg-primary/10 px-2 py-0.5 font-bold text-primary">${b.newCustomersCount}</span>
                  </div>`)
                        .join("")}
              </div>
            </div>
          `;
                }
                else {
                    breakdownArea.classList.add("hidden");
                    breakdownArea.innerHTML = "";
                }
                if (pagedRows.items.length === 0) {
                    tableArea.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("empty"))}</div>`;
                }
                else {
                    tableArea.innerHTML = `
            <table class="w-full text-start border-collapse text-xs">
              <thead>
                <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold select-none">
                  <th class="p-2.5 text-start w-36">${esc(t("customerIdCol"))}</th>
                  <th class="p-2.5 text-start">${esc(t("customerName"))}</th>
                  <th class="p-2.5 text-start">${esc(t("salesRep"))}</th>
                  <th class="p-2.5 text-center w-36">${esc(t("customerCreationDate"))}</th>
                </tr>
              </thead>
              <tbody class="divide-y divide-border">
                ${pagedRows.items
                        .map((r) => {
                        const cName = localizedName(r.customerNameAr, r.customerNameEn);
                        const acqRepName = localizedName(r.acquisitionRepresentativeNameAr, r.acquisitionRepresentativeNameEn);
                        const acqRepDisplay = r.acquisitionRepresentativeCode
                            ? `${esc(acqRepName)} <span class="text-ink-muted text-[11px]">(${esc(r.acquisitionRepresentativeCode)})</span>`
                            : esc(acqRepName);
                        const isReassigned = r.currentRepresentativeId != null && r.currentRepresentativeId !== r.acquisitionRepresentativeId;
                        const curRepName = isReassigned
                            ? localizedName(r.currentRepresentativeNameAr || "", r.currentRepresentativeNameEn || "")
                            : "";
                        return `
                      <tr class="hover:bg-surface-muted/40 transition-colors">
                        <td class="p-2.5 font-mono text-ink-secondary">#${r.customerId} <span class="text-[11px] text-ink-muted">(${esc(r.customerCode)})</span></td>
                        <td class="p-2.5 font-medium text-ink">${esc(cName)}</td>
                        <td class="p-2.5">
                          <div class="font-medium text-ink">${acqRepDisplay}</div>
                          ${isReassigned ? `<div class="text-[11px] text-ink-muted mt-0.5">${esc(t("currentlyReassignedTo"))}: ${esc(curRepName)}</div>` : ""}
                        </td>
                        <td class="p-2.5 text-center font-mono text-ink-secondary">${esc(formatDate(r.acquisitionDate || r.customerCreatedAtUtc))}</td>
                      </tr>
                    `;
                    })
                        .join("")}
              </tbody>
              <tfoot>
                <tr class="font-bold bg-surface-muted/50 border-t-2 border-border">
                  <td colspan="3" class="p-2.5 text-end text-ink-secondary">${esc(t("totalNewCustomers"))}:</td>
                  <td class="p-2.5 text-center font-mono text-ink">${s.totalNewCustomersCount}</td>
                </tr>
              </tfoot>
            </table>
          `;
                }
                pageBar.innerHTML = `
          <div>${pagedRows.totalCount} ${t("totalRows")} | ${t("pageOf", { page: pagedRows.pageNumber, total: Math.max(pagedRows.totalPages, 1), count: pagedRows.totalCount })}</div>
          <div class="flex items-center gap-2">
            <button type="button" data-prev class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasPreviousPage ? "disabled" : ""}>${esc(t("previous"))}</button>
            <button type="button" data-next class="btn-secondary py-1 px-2.5 text-xs" ${!pagedRows.hasNextPage ? "disabled" : ""}>${esc(t("next"))}</button>
          </div>
        `;
                pageBar.querySelector("[data-prev]")?.addEventListener("click", () => {
                    if (pagedRows.hasPreviousPage) {
                        page--;
                        void loadData();
                    }
                });
                pageBar.querySelector("[data-next]")?.addEventListener("click", () => {
                    if (pagedRows.hasNextPage) {
                        page++;
                        void loadData();
                    }
                });
            }
            catch (err) {
                tableArea.innerHTML = `<div class="p-8 text-center text-xs text-danger">${esc(formatApiError(err))}</div>`;
            }
        }
        host.querySelector("[data-filter-btn]")?.addEventListener("click", () => {
            page = 1;
            void loadData();
        });
        host.querySelector("[data-reset-btn]")?.addEventListener("click", () => {
            const fy = getFinancialYearRange(getRuntimeSettings());
            fySelect.value = String(fy.financialYear);
            repSelect.value = "";
            page = 1;
            void loadData();
        });
        host.querySelector("[data-excel-btn]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/reports/new-customers-by-representative/export/excel?${buildQuery()}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-pdf-btn]")?.addEventListener("click", async () => {
            try {
                const lang = getLang();
                await bridge.exportFile(`api/v1/reports/new-customers-by-representative/export/pdf?${buildQuery()}&lang=${lang}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        host.querySelector("[data-print-btn]")?.addEventListener("click", async () => {
            try {
                const printParams = new URLSearchParams();
                if (fySelect.value)
                    printParams.set("financialYear", fySelect.value);
                if (repSelect.value)
                    printParams.set("representativeId", repSelect.value);
                printParams.set("pageNumber", "1");
                printParams.set("pageSize", "100");
                const res = await bridge.get(`api/v1/reports/new-customers-by-representative?${printParams.toString()}`);
                const s = res.summary;
                const rows = res.pagedRows.items;
                const isRtl = getLang() === "ar";
                const repFilterTitle = s.representativeId
                    ? `${s.representativeCode ? `${s.representativeCode} - ` : ""}${localizedName(s.representativeNameAr || "", s.representativeNameEn || "")}`
                    : t("allRepresentatives");
                const printHtmlStr = `
          <div style="font-family: 'Segoe UI', Tahoma, sans-serif; direction: ${isRtl ? "rtl" : "ltr"}; padding: 16px;">
            <div style="border-bottom: 2px solid #0f172a; padding-bottom: 10px; margin-bottom: 14px;">
              <h2 style="margin: 0; font-size: 16px;">${esc(t("newCustomersByRepTitle"))}</h2>
              <div style="font-size: 11px; color: #64748b; margin-top: 4px;">${esc(t("financialYear"))}: ${s.financialYear} (${formatDate(s.periodStartDate)} — ${formatDate(s.periodEndDate)})</div>
              <div style="display: flex; gap: 20px; margin-top: 10px; font-size: 12px;">
                <div><strong>${esc(t("salesRep"))}:</strong> ${esc(repFilterTitle)}</div>
                <div><strong>${esc(t("totalNewCustomers"))}:</strong> ${s.totalNewCustomersCount}</div>
              </div>
            </div>
            <table style="width: 100%; border-collapse: collapse; font-size: 11px; text-align: ${isRtl ? "right" : "left"};">
              <thead>
                <tr style="background-color: #f1f5f9; border-bottom: 2px solid #cbd5e1;">
                  <th style="padding: 8px;">${esc(t("customerIdCol"))}</th>
                  <th style="padding: 8px;">${esc(t("customerName"))}</th>
                  <th style="padding: 8px;">${esc(t("salesRep"))}</th>
                  <th style="padding: 8px; text-align: center;">${esc(t("customerCreationDate"))}</th>
                </tr>
              </thead>
              <tbody>
                ${rows
                    .map((r) => {
                    const cName = isRtl ? r.customerNameAr : r.customerNameEn;
                    const acqRep = isRtl ? r.acquisitionRepresentativeNameAr : r.acquisitionRepresentativeNameEn;
                    const acqDisplay = r.acquisitionRepresentativeCode ? `${r.acquisitionRepresentativeCode} - ${acqRep}` : acqRep;
                    return `
                      <tr style="border-bottom: 1px solid #e2e8f0;">
                        <td style="padding: 8px; font-family: monospace;">${r.customerId} (${esc(r.customerCode)})</td>
                        <td style="padding: 8px; font-weight: 500;">${esc(cName)}</td>
                        <td style="padding: 8px;">${esc(acqDisplay)}</td>
                        <td style="padding: 8px; text-align: center;">${esc(formatDate(r.acquisitionDate || r.customerCreatedAtUtc))}</td>
                      </tr>
                    `;
                })
                    .join("")}
              </tbody>
              <tfoot>
                <tr style="background-color: #f8fafc; border-top: 2px solid #cbd5e1; font-weight: bold;">
                  <td colspan="3" style="padding: 8px; text-align: ${isRtl ? "left" : "right"};">${esc(t("totalNewCustomers"))}:</td>
                  <td style="padding: 8px; text-align: center;">${s.totalNewCustomersCount}</td>
                </tr>
              </tfoot>
            </table>
          </div>
        `;
                printHtml(printHtmlStr);
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        void loadData();
    }
    void loadLookups().then(() => renderLayout());
}

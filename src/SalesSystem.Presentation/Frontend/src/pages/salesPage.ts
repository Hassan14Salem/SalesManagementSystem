import { bridge, fetchAllPaged, formatApiError, toQueryString } from "../bridge/apiClient";
import { bindAllIntegerQuantityInputs, confirmDelete, createDataTable, esc, openModal, printHtml, showToast } from "../components/ui";
import { renderDocumentPrintHtml } from "../components/documentTemplates";
import { getLang, localizedName, t } from "../i18n/translations";
import { formatCurrencyPreview, getFinancialYearRange, getRuntimeSettings, toLocalIsoDate } from "../state/runtimeSettings";
import { syncHub } from "../state/syncHub";
import { formatInventoryQuantity } from "../utils/quantityFormat";
import {
  renderCustomerFlatStatementPrintHtml,
  renderCustomerFlatStatementTableHtml,
  type FlatStatementRenderOptions
} from "./customerFlatStatement";
import type {
  AccountStatementSummaryDto,
  BankAccountDto,
  CustomerBalanceDto,
  CustomerCreditStatusDto,
  CustomerDto,
  CustomerFlatStatementDto,
  DiscountType,
  DocumentStatus,
  FinancialVoucherDto,
  FinancialVoucherSummaryDto,
  InvoiceFinancialSummaryDto,
  PagedResult,
  PaymentAccountType,
  PaymentMethod,
  ProductBatchDto,
  ProductDetailDto,
  ProductDto,
  SalesExpenseType,
  SalesInvoiceDefaultsDto,
  SalesInvoiceDetailDto,
  SalesInvoiceDto,
  SalesPaymentType,
  SalesRepresentativeDto,
  SalesRepresentativeTargetDto,
  SalesReturnDetailDto,
  SalesReturnDto,
  SetSalesRepresentativeTargetRequest,
  StockStatus,
  WarehouseDto
} from "../types";

type SalesTab = "invoices" | "returns" | "customerPayments" | "balances" | "targets";

interface EditableSalesLine {
  productId: number;
  productBatchId: number | null;
  unitId: number;
  quantity: number;
  unitPrice: number;
  discountType: DiscountType;
  discountValue: number;
  notes: string;
}

interface EditableSalesExpense {
  expenseType: SalesExpenseType;
  description: string;
  amount: number;
}

function docStatusBadge(status: DocumentStatus): string {
  if (status === 1)
    return `<span class="inline-flex rounded-full bg-surface-muted px-2.5 py-0.5 text-xs font-medium text-ink-secondary">${esc(t("draft"))}</span>`;
  if (status === 2)
    return `<span class="inline-flex rounded-full bg-success-soft px-2.5 py-0.5 text-xs font-medium text-success">${esc(t("approved"))}</span>`;
  return `<span class="inline-flex rounded-full bg-danger-soft px-2.5 py-0.5 text-xs font-medium text-danger">${esc(t("cancelled"))}</span>`;
}

function paymentTypeLabel(pt: SalesPaymentType): string {
  if (pt === 1) return t("cashPayment");
  if (pt === 2) return t("creditPayment");
  return t("partialPayment");
}

function expenseTypeLabel(et: SalesExpenseType): string {
  switch (et) {
    case 1:
      return t("expenseDelivery");
    case 2:
      return t("expenseTransportation");
    case 3:
      return t("expenseCommission");
    case 4:
      return t("expensePackaging");
    default:
      return t("expenseOther");
  }
}

export function renderSalesPage(container: HTMLElement): void {
  let activeTab: SalesTab = "invoices";

  container.innerHTML = `
    <div class="space-y-4">
      <div class="flex flex-wrap gap-2">
        <button type="button" data-stab="invoices" class="btn-primary min-h-[36px] text-xs sm:text-sm">${esc(t("salesInvoices"))}</button>
        <button type="button" data-stab="returns" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("salesReturns"))}</button>
        <button type="button" data-stab="customerPayments" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("customerPayments"))}</button>
        <button type="button" data-stab="balances" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("customerBalances"))}</button>
        <button type="button" data-stab="targets" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("tabSalesTargets"))}</button>
      </div>
      <div data-stab-content></div>
    </div>
  `;

  const host = container.querySelector<HTMLElement>("[data-stab-content]")!;

  function updateTabs(): void {
    container.querySelectorAll<HTMLElement>("[data-stab]").forEach((btn) => {
      const selected = btn.dataset.stab === activeTab;
      btn.className = `${selected ? "btn-primary" : "btn-secondary"} min-h-[36px] text-xs sm:text-sm`;
    });

    const tabWrapper = document.createElement("div");
    host.replaceChildren(tabWrapper);

    if (activeTab === "invoices") void renderInvoicesTab(tabWrapper);
    else if (activeTab === "returns") void renderReturnsTab(tabWrapper);
    else if (activeTab === "customerPayments") void renderCustomerPaymentsTab(tabWrapper);
    else if (activeTab === "balances") void renderBalancesTab(tabWrapper);
    else void renderTargetsTab(tabWrapper);
  }

  container.querySelectorAll<HTMLElement>("[data-stab]").forEach((btn) => {
    btn.addEventListener("click", () => {
      activeTab = btn.dataset.stab as SalesTab;
      updateTabs();
    });
  });

  updateTabs();
}

async function fetchLookupCustomers(): Promise<CustomerDto[]> {
  const res = await bridge.get<PagedResult<CustomerDto>>("api/v1/customers?pageSize=100&isActive=true");
  return res.items;
}

async function fetchLookupReps(): Promise<SalesRepresentativeDto[]> {
  const res = await bridge.get<PagedResult<SalesRepresentativeDto>>("api/v1/sales-representatives?pageSize=100&isActive=true");
  return res.items;
}

async function fetchLookupWarehouses(): Promise<WarehouseDto[]> {
  const res = await bridge.get<PagedResult<WarehouseDto>>("api/v1/warehouses?pageSize=100&isActive=true");
  return res.items;
}

async function fetchLookupProducts(): Promise<ProductDto[]> {
  const res = await bridge.get<PagedResult<ProductDto>>("api/v1/products?pageSize=100&isActive=true");
  return res.items;
}

async function fetchApprovedSalesInvoices(customerId?: number): Promise<SalesInvoiceDto[]> {
  const res = await bridge.get<PagedResult<SalesInvoiceDto>>(
    `api/v1/sales/invoices${toQueryString({ pageSize: 100, status: 2, customerId })}`
  );
  return res.items;
}

async function renderInvoicesTab(host: HTMLElement): Promise<void> {
  const customers = await fetchLookupCustomers();
  const cusOpts = customers.map((c) => `<option value="${c.id}">${esc(c.code)} - ${esc(localizedName(c.nameAr, c.nameEn))}</option>`).join("");

  let filterCustomer = "";
  let filterStatus = "";
  let openRemaining = false;

  const { reload } = createDataTable<SalesInvoiceDto>({
    container: host,
    extraFiltersHtml: `
      <select data-f-cus class="input-field max-w-[200px] text-xs">
        <option value="">${esc(t("customers"))}</option>
        ${cusOpts}
      </select>
      <select data-f-status class="input-field max-w-[160px] text-xs">
        <option value="">${esc(t("allStatuses"))}</option>
        <option value="1">${esc(t("draft"))}</option>
        <option value="2">${esc(t("approved"))}</option>
        <option value="3">${esc(t("cancelled"))}</option>
      </select>
      <label class="inline-flex items-center gap-2 text-xs text-ink px-2">
        <input type="checkbox" data-f-open class="h-4 w-4 accent-teal-700" />
        ${esc(t("openRemainingOnly"))}
      </label>
    `,
    bindExtraFilters: (toolbar, triggerReload) => {
      toolbar.querySelector("[data-f-cus]")?.addEventListener("change", (e) => {
        filterCustomer = (e.currentTarget as HTMLSelectElement).value;
        triggerReload();
      });
      toolbar.querySelector("[data-f-status]")?.addEventListener("change", (e) => {
        filterStatus = (e.currentTarget as HTMLSelectElement).value;
        triggerReload();
      });
      toolbar.querySelector("[data-f-open]")?.addEventListener("change", (e) => {
        openRemaining = (e.currentTarget as HTMLInputElement).checked;
        triggerReload();
      });
    },
    columns: [
      { key: "num", label: t("invoiceNumber"), render: (r) => `<span class="font-mono text-xs font-semibold">${esc(r.invoiceNumber)}</span>` },
      { key: "date", label: t("docDate"), sortKey: "date", render: (r) => esc(r.invoiceDate) },
      { key: "cus", label: t("customers"), render: (r) => esc(localizedName(r.customerNameAr, r.customerNameEn)) },
      { key: "wh", label: t("warehouse"), render: (r) => esc(localizedName(r.warehouseNameAr, r.warehouseNameEn)) },
      { key: "pt", label: t("paymentType"), render: (r) => esc(paymentTypeLabel(r.paymentType)) },
      { key: "tot", label: t("grandTotal"), sortKey: "grandtotal", render: (r) => `<span class="font-semibold">${esc(formatCurrencyPreview(r.grandTotal))}</span>` },
      { key: "rem", label: t("remainingAmount"), render: (r) => `<span class="${r.remainingAmount > 0 ? "text-amber-700 font-semibold" : "text-ink-muted"}">${esc(formatCurrencyPreview(r.remainingAmount))}</span>` },
      { key: "prof", label: t("historicalProfit"), sortKey: "profit", render: (r) => `<span class="font-semibold text-teal-700">${esc(formatCurrencyPreview(r.netHistoricalProfit))}</span>` },
      { key: "st", label: t("status"), render: (r) => docStatusBadge(r.status) },
      {
        key: "act",
        label: t("actions"),
        render: (r) => `
          <div class="inline-flex flex-wrap gap-1.5">
            <button type="button" data-sinv-view="${r.id}" class="rounded-control border border-border px-2 py-1 text-xs hover:bg-surface-muted">${esc(t("view"))}</button>
            ${r.status === 1 ? `<button type="button" data-sinv-edit="${r.id}" class="rounded-control border border-border px-2 py-1 text-xs hover:bg-surface-muted">${esc(t("edit"))}</button>` : ""}
            ${r.status === 1 ? `<button type="button" data-sinv-del="${r.id}" class="rounded-control border border-red-200 bg-danger-soft px-2 py-1 text-xs text-danger hover:bg-red-100">${esc(t("delete"))}</button>` : ""}
          </div>
        `
      }
    ],
    fetchPage: (p) =>
      bridge.get<PagedResult<SalesInvoiceDto>>(
        `api/v1/sales/invoices${toQueryString({
          pageNumber: p.pageNumber,
          pageSize: p.pageSize,
          search: p.search,
          sortBy: p.sortBy,
          sortDescending: p.sortDescending,
          customerId: filterCustomer,
          status: filterStatus,
          openRemainingOnly: openRemaining ? "true" : undefined
        })}`
      ),
    onExportExcel: async (search) => {
      await bridge.exportFile(`api/v1/sales/invoices/export/excel${toQueryString({ search, customerId: filterCustomer, status: filterStatus, lang: getLang() })}`);
      showToast(t("exportedSuccess"));
    },
    onExportPdf: async (search) => {
      await bridge.exportFile(`api/v1/sales/invoices/export/pdf${toQueryString({ search, customerId: filterCustomer, status: filterStatus, lang: getLang() })}`);
      showToast(t("exportedSuccess"));
    },
    onAdd: () => void openInvoiceEditor(null, reload)
  });

  host.querySelector<HTMLElement>("[data-active-filter]")?.classList.add("hidden");

  host.addEventListener("click", (ev) => {
    const target = ev.target as HTMLElement;
    const viewId = target.closest<HTMLElement>("[data-sinv-view]")?.dataset.sinvView;
    const editId = target.closest<HTMLElement>("[data-sinv-edit]")?.dataset.sinvEdit;
    const delId = target.closest<HTMLElement>("[data-sinv-del]")?.dataset.sinvDel;

    if (viewId) void openInvoiceDetails(Number(viewId), reload);
    else if (editId) void openInvoiceEditor(Number(editId), reload);
    else if (delId) {
      confirmDelete(async () => {
        await bridge.delete(`api/v1/sales/invoices/${delId}`);
        showToast(t("deletedSuccess"));
        reload();
      });
    }
  });
}

async function openInvoiceEditor(id: number | null, onSaved: () => void): Promise<void> {
  const [customers, reps, warehouses, products, bankRes] = await Promise.all([
    fetchLookupCustomers(),
    fetchLookupReps(),
    fetchLookupWarehouses(),
    fetchLookupProducts(),
    bridge.get<PagedResult<BankAccountDto>>("api/v1/financial/bank-accounts?isActive=true&pageSize=100").catch(() => ({ items: [] as BankAccountDto[] }))
  ]);
  const banks = bankRes.items;

  if (customers.length === 0 || reps.length === 0 || warehouses.length === 0 || products.length === 0) {
    showToast("Ensure active customers, sales representatives, warehouses, and products exist first.", "error");
    return;
  }

  let existing: SalesInvoiceDetailDto | null = null;
  if (id) existing = await bridge.get<SalesInvoiceDetailDto>(`api/v1/sales/invoices/${id}`);

  const defaults = existing
    ? null
    : await bridge.get<SalesInvoiceDefaultsDto>("api/v1/sales/invoices/defaults");
  const initialCredit = await bridge.get<CustomerCreditStatusDto>(
    `api/v1/sales/customers/${existing?.customerId ?? customers[0].id}/credit-status`
  );

  const detailCache = new Map<number, ProductDetailDto>();
  const batchesCache = new Map<number, ProductBatchDto[]>();
  const runtime = getRuntimeSettings();
  const today = toLocalIsoDate();

  async function ensureProductData(productId: number): Promise<void> {
    if (!detailCache.has(productId)) {
      detailCache.set(productId, await bridge.get<ProductDetailDto>(`api/v1/products/${productId}`));
    }
    if (!batchesCache.has(productId)) {
      const b = await bridge.get<PagedResult<ProductBatchDto>>(`api/v1/product-batches?productId=${productId}&isActive=true&pageSize=100`);
      batchesCache.set(productId, b.items);
    }
  }

  const lines: EditableSalesLine[] = existing
    ? existing.lines.map((l) => ({
        productId: l.productId,
        productBatchId: l.productBatchId ?? null,
        unitId: l.unitId,
        quantity: l.quantity,
        unitPrice: l.unitPrice,
        discountType: l.discountType,
        discountValue: l.discountValue,
        notes: l.notes ?? ""
      }))
    : [{
        productId: products[0].id,
        productBatchId: null,
        unitId: products[0].baseUnitId,
        quantity: 1,
        unitPrice: products[0].defaultSellingPrice,
        discountType: 1,
        discountValue: 0,
        notes: ""
      }];

  const expenses: EditableSalesExpense[] = existing
    ? existing.expenses.map((e) => ({
        expenseType: e.expenseType,
        description: e.description,
        amount: e.amount
      }))
    : [];

  await Promise.all(lines.map((l) => ensureProductData(l.productId)));

  const defaultWhId = existing?.warehouseId ?? defaults?.defaultWarehouseId ?? warehouses[0].id;
  const selectedCustomerId = existing?.customerId ?? customers[0]?.id;
  const initialCustomer = customers.find((c) => c.id === selectedCustomerId);
  const initialRepId = existing ? (existing.salesRepresentativeId ?? "") : (initialCustomer?.salesRepresentativeId ?? "");

  openModal({
    title: existing ? `${t("edit")} ${existing.invoiceNumber}` : t("salesInvoices"),
    maxWidthClass: "max-w-5xl",
    bodyHtml: `
      <form data-sinv-form class="space-y-4">
        <div class="grid grid-cols-1 gap-3 sm:grid-cols-4">
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("customers"))}</label>
            <select name="customerId" data-s-cus class="input-field text-sm">
              ${customers.map((c) => `<option value="${c.id}" ${c.id === (existing?.customerId ?? customers[0].id) ? "selected" : ""}>${esc(localizedName(c.nameAr, c.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("salesRep"))} <span class="text-danger">*</span></label>
            <select name="salesRepresentativeId" data-s-rep required class="input-field text-sm">
              <option value="">${esc(getLang() === "ar" ? "اختر مندوب المبيعات..." : "Select sales representative...")}</option>
              ${reps.map((r) => `<option value="${r.id}" ${String(r.id) === String(initialRepId) ? "selected" : ""}>${esc(localizedName(r.nameAr, r.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("warehouse"))}</label>
            <select name="warehouseId" data-s-wh class="input-field text-sm">
              ${warehouses.map((w) => `<option value="${w.id}" ${w.id === defaultWhId ? "selected" : ""}>${esc(localizedName(w.nameAr, w.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("docDate"))}</label>
            <input name="invoiceDate" type="date" class="input-field text-sm" value="${esc(existing?.invoiceDate ?? today)}" required />
          </div>
        </div>

        <div data-credit-banner class="rounded-lg border border-border bg-surface-muted/50 px-3 py-2 text-xs text-ink-secondary flex flex-wrap gap-4"></div>

        <div class="grid grid-cols-1 gap-3 sm:grid-cols-5">
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("invoiceNumber"))}</label>
            <input name="invoiceNumber" class="input-field text-sm" placeholder="Auto" value="${esc(existing?.invoiceNumber ?? "")}" ${existing ? "disabled" : ""} />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("discountType"))}</label>
            <select name="headerDiscountType" class="input-field text-sm">
              <option value="1" ${(existing?.headerDiscountType ?? 1) === 1 ? "selected" : ""}>${esc(t("fixedDiscount"))}</option>
              <option value="2" ${(existing?.headerDiscountType ?? 1) === 2 ? "selected" : ""}>${esc(t("percentDiscount"))}</option>
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("headerDiscount"))}</label>
            <input name="headerDiscountValue" type="number" step="0.01" min="0" class="input-field text-sm" value="${existing?.headerDiscountValue ?? 0}" />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("taxRateOverride"))}</label>
            <input name="taxRateOverride" type="number" step="0.01" min="0" max="100" class="input-field text-sm" value="${existing ? existing.taxRate : (runtime.isTaxEnabled ? runtime.defaultTaxRate : 0)}" />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("paymentType"))}</label>
            <select name="paymentType" data-pay-type class="input-field text-sm">
              <option value="1" ${(existing?.paymentType ?? 1) === 1 ? "selected" : ""}>${esc(t("cashPayment"))}</option>
              <option value="2" ${(existing?.paymentType ?? 1) === 2 ? "selected" : ""}>${esc(t("creditPayment"))}</option>
              <option value="3" ${(existing?.paymentType ?? 1) === 3 ? "selected" : ""}>${esc(t("partialPayment"))}</option>
            </select>
          </div>
        </div>

        <div data-pay-details class="grid grid-cols-1 gap-3 rounded-lg border border-border bg-surface-muted/40 p-3 sm:grid-cols-5">
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("paidAmount"))}</label>
            <input name="paidAmount" type="number" step="0.01" min="0" class="input-field text-sm" value="${existing?.paidAmount ?? 0}" />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("paymentMethod"))}</label>
            <select name="paymentMethod" class="input-field text-sm">
              <option value="1" ${(existing?.paymentMethod ?? 1) === 1 ? "selected" : ""}>${esc(t("methodCash"))}</option>
              <option value="2" ${(existing?.paymentMethod ?? 1) === 2 ? "selected" : ""}>${esc(t("methodBankTransfer"))}</option>
              <option value="3" ${(existing?.paymentMethod ?? 1) === 3 ? "selected" : ""}>${esc(t("methodCheque"))}</option>
              <option value="4" ${(existing?.paymentMethod ?? 1) === 4 ? "selected" : ""}>${esc(t("methodCard"))}</option>
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("paymentAccount"))}</label>
            <select name="paymentAccountType" class="input-field text-sm">
              <option value="1" ${(existing?.paymentAccountType ?? 1) === 1 ? "selected" : ""}>${esc(t("mainCashTreasury"))}</option>
              <option value="2" ${(existing?.paymentAccountType ?? 1) === 2 ? "selected" : ""}>${esc(t("bankAccount"))}</option>
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("bankAccount"))}</label>
            <select name="bankAccountId" class="input-field text-sm">
              <option value="">--</option>
              ${banks.map((b) => `<option value="${b.id}" ${b.id === (existing?.bankAccountId ?? 0) ? "selected" : ""}>${esc(localizedName(b.bankNameAr, b.bankNameEn))} (${esc(b.accountNumber)})</option>`).join("")}
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("paymentReference"))}</label>
            <input name="paymentReference" class="input-field text-sm" value="${esc(existing?.paymentReference ?? "")}" />
          </div>
        </div>

        <div>
          <div class="mb-2 flex items-center justify-between">
            <span class="text-xs font-semibold text-ink">${esc(t("lines"))}</span>
            <button type="button" data-add-line class="btn-secondary min-h-[30px] px-2.5 text-xs">+ ${esc(t("addLine"))}</button>
          </div>
          <div data-lines-host class="space-y-2 max-h-56 overflow-y-auto"></div>
        </div>

        <div>
          <div class="mb-2 flex items-center justify-between">
            <span class="text-xs font-semibold text-ink">${esc(t("sellingExpenses"))}</span>
            <button type="button" data-add-exp class="btn-secondary min-h-[30px] px-2.5 text-xs">+ ${esc(t("addExpense"))}</button>
          </div>
          <div data-exp-host class="space-y-2 max-h-36 overflow-y-auto"></div>
        </div>

        <div data-summary-box class="rounded-lg border border-teal-500/30 bg-teal-50/50 dark:bg-teal-950/20 p-3 text-xs space-y-1">
          <div class="font-semibold text-ink text-sm mb-1">${esc(t("financialSummary"))}</div>
          <div class="grid grid-cols-2 gap-2 sm:grid-cols-4">
            <div><span class="text-ink-muted">${esc(t("goodsSubtotal"))}:</span> <strong data-sum-subtotal>0.00</strong></div>
            <div><span class="text-ink-muted">${esc(t("totalDiscount"))}:</span> <strong data-sum-discount>0.00</strong></div>
            <div><span class="text-ink-muted">${esc(t("netGoodsTotal"))}:</span> <strong data-sum-net>0.00</strong></div>
            <div><span class="text-ink-muted">${esc(t("sellingExpenses"))}:</span> <strong data-sum-expenses>0.00</strong></div>
            <div><span class="text-ink-muted">${esc(t("tax"))}:</span> <strong data-sum-tax>0.00</strong></div>
            <div><span class="text-ink-muted">${esc(t("grandTotal"))}:</span> <strong data-sum-grand class="text-base font-bold text-teal-700">0.00</strong></div>
            <div><span class="text-ink-muted">${esc(t("paidAmount"))}:</span> <strong data-sum-paid class="text-sm font-semibold text-success">0.00</strong></div>
            <div><span class="text-ink-muted">${esc(t("remainingAmount"))}:</span> <strong data-sum-remaining class="text-sm font-semibold text-amber-700">0.00</strong></div>
          </div>
        </div>

        <div>
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("notes"))}</label>
          <input name="notes" class="input-field text-sm" value="${esc(existing?.notes ?? "")}" />
        </div>

        <div class="flex justify-end gap-2 pt-2">
          <button type="submit" class="btn-primary">${esc(t("save"))}</button>
        </div>
      </form>
    `,
    onMount: (modalEl, close) => {
      const form = modalEl.querySelector<HTMLFormElement>("[data-sinv-form]")!;
      const cusSel = modalEl.querySelector<HTMLSelectElement>("[data-s-cus]")!;
      const repSel = modalEl.querySelector<HTMLSelectElement>("[data-s-rep]")!;
      const whSel = modalEl.querySelector<HTMLSelectElement>("[data-s-wh]")!;
      const creditBanner = modalEl.querySelector<HTMLElement>("[data-credit-banner]")!;
      const linesHost = modalEl.querySelector<HTMLElement>("[data-lines-host]")!;
      const expHost = modalEl.querySelector<HTMLElement>("[data-exp-host]")!;
      const payTypeSel = modalEl.querySelector<HTMLSelectElement>("[data-pay-type]")!;
      const payDetails = modalEl.querySelector<HTMLElement>("[data-pay-details]")!;

      function renderCreditStatus(status: CustomerCreditStatusDto): void {
        const creditDisplay = status.hasUnlimitedCredit
          ? `<strong class="text-success">${esc(t("unlimitedCredit"))}</strong>`
          : `<strong class="${(status.remainingAvailableCredit ?? 0) <= 0 ? "text-danger" : "text-teal-700"}">${esc(formatCurrencyPreview(status.remainingAvailableCredit ?? 0))}</strong> / ${esc(formatCurrencyPreview(status.creditLimit))}`;

        creditBanner.innerHTML = `
          <span>${esc(t("receivableBalance"))}: <strong>${esc(formatCurrencyPreview(status.receivableBalance))}</strong></span>
          <span>${esc(t("availableCredit"))}: ${creditDisplay}</span>
        `;
      }

      renderCreditStatus(initialCredit);

      cusSel.addEventListener("change", async () => {
        try {
          const selectedCus = customers.find((c) => c.id === Number(cusSel.value));
          if (selectedCus?.salesRepresentativeId && !existing) {
            repSel.value = String(selectedCus.salesRepresentativeId);
            repSel.dispatchEvent(new Event("change"));
          }
          const st = await bridge.get<CustomerCreditStatusDto>(`api/v1/sales/customers/${cusSel.value}/credit-status`);
          renderCreditStatus(st);
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });

      // Selecting a representative updates default source warehouse ONLY, never locking either dropdown.
      repSel.addEventListener("change", async () => {
        try {
          const defs = await bridge.get<SalesInvoiceDefaultsDto>(
            `api/v1/sales/invoices/defaults${toQueryString({ salesRepresentativeId: repSel.value || undefined })}`
          );
          if (defs.defaultWarehouseId) whSel.value = String(defs.defaultWarehouseId);
        } catch {
          // Non-critical default lookup
        }
      });

      function syncPayVisibility(): void {
        payDetails.classList.toggle("opacity-50", payTypeSel.value === "2");
      }
      payTypeSel.addEventListener("change", () => {
        syncPayVisibility();
        updateFinancialSummary();
      });
      syncPayVisibility();

      const sumSubtotalEl = modalEl.querySelector<HTMLElement>("[data-sum-subtotal]")!;
      const sumDiscountEl = modalEl.querySelector<HTMLElement>("[data-sum-discount]")!;
      const sumNetEl = modalEl.querySelector<HTMLElement>("[data-sum-net]")!;
      const sumExpensesEl = modalEl.querySelector<HTMLElement>("[data-sum-expenses]")!;
      const sumTaxEl = modalEl.querySelector<HTMLElement>("[data-sum-tax]")!;
      const sumGrandEl = modalEl.querySelector<HTMLElement>("[data-sum-grand]")!;
      const sumPaidEl = modalEl.querySelector<HTMLElement>("[data-sum-paid]")!;
      const sumRemainingEl = modalEl.querySelector<HTMLElement>("[data-sum-remaining]")!;
      const paidInput = form.querySelector<HTMLInputElement>('input[name="paidAmount"]')!;
      const hDiscTypeSel = form.querySelector<HTMLSelectElement>('select[name="headerDiscountType"]')!;
      const hDiscValInput = form.querySelector<HTMLInputElement>('input[name="headerDiscountValue"]')!;
      const taxRateInput = form.querySelector<HTMLInputElement>('input[name="taxRateOverride"]')!;

      let calcTimer: ReturnType<typeof setTimeout> | null = null;

      function updateFinancialSummary(): void {
        let goodsSubtotal = 0;
        let lineDiscounts = 0;
        for (const l of lines) {
          if (l.quantity <= 0 || l.unitPrice < 0) continue;
          const gross = Math.round(l.quantity * l.unitPrice * 10000) / 10000;
          let disc = 0;
          if (l.discountType === 2) {
            const pct = Math.min(100, Math.max(0, l.discountValue));
            disc = Math.round(gross * (pct / 100) * 10000) / 10000;
          } else {
            disc = Math.min(gross, Math.max(0, l.discountValue));
          }
          lineDiscounts += disc;
          goodsSubtotal += (gross - disc);
        }
        goodsSubtotal = Math.round(goodsSubtotal * 10000) / 10000;
        lineDiscounts = Math.round(lineDiscounts * 10000) / 10000;

        const hDiscType = Number(hDiscTypeSel.value || 1);
        const hDiscVal = Number(hDiscValInput.value || 0);
        let headerDiscount = 0;
        if (hDiscType === 2) {
          const hpct = Math.min(100, Math.max(0, hDiscVal));
          headerDiscount = Math.round(goodsSubtotal * (hpct / 100) * 10000) / 10000;
        } else {
          headerDiscount = Math.min(goodsSubtotal, Math.max(0, hDiscVal));
        }

        const totalDiscount = Math.round((lineDiscounts + headerDiscount) * 10000) / 10000;
        const netGoodsTotal = Math.max(0, Math.round((goodsSubtotal - headerDiscount) * 10000) / 10000);

        let totalExpenses = 0;
        for (const exp of expenses) {
          if (exp.amount > 0) totalExpenses += exp.amount;
        }
        totalExpenses = Math.round(totalExpenses * 10000) / 10000;

        const taxRate = taxRateInput.value !== "" ? Number(taxRateInput.value) : (runtime.isTaxEnabled ? runtime.defaultTaxRate : 0);
        const taxAmount = Math.round(netGoodsTotal * (taxRate / 100) * 10000) / 10000;
        const grandTotal = Math.round((netGoodsTotal + taxAmount) * 10000) / 10000;

        const pType = Number(payTypeSel.value || 1);
        let paid = Number(paidInput.value || 0);
        if (pType === 1) {
          paid = grandTotal;
          paidInput.value = grandTotal.toFixed(2);
          paidInput.readOnly = true;
          paidInput.classList.add("bg-surface-muted");
        } else if (pType === 2) {
          paid = 0;
          paidInput.value = "0.00";
          paidInput.readOnly = true;
          paidInput.classList.add("bg-surface-muted");
        } else {
          paidInput.readOnly = false;
          paidInput.classList.remove("bg-surface-muted");
          paid = Math.min(grandTotal, Math.max(0, paid));
        }

        const remaining = Math.max(0, Math.round((grandTotal - paid) * 10000) / 10000);

        sumSubtotalEl.textContent = formatCurrencyPreview(goodsSubtotal);
        sumDiscountEl.textContent = formatCurrencyPreview(totalDiscount);
        sumNetEl.textContent = formatCurrencyPreview(netGoodsTotal);
        sumExpensesEl.textContent = formatCurrencyPreview(totalExpenses);
        sumTaxEl.textContent = `${formatCurrencyPreview(taxAmount)} (${taxRate}%)`;
        sumGrandEl.textContent = formatCurrencyPreview(grandTotal);
        sumPaidEl.textContent = formatCurrencyPreview(paid);
        sumRemainingEl.textContent = formatCurrencyPreview(remaining);

        if (calcTimer) clearTimeout(calcTimer);
        calcTimer = setTimeout(async () => {
          try {
            const serverSum = await bridge.post<InvoiceFinancialSummaryDto>("api/v1/sales/invoices/calculate", {
              headerDiscountType: hDiscType,
              headerDiscountValue: hDiscVal,
              taxRateOverride: taxRateInput.value !== "" ? Number(taxRateInput.value) : null,
              paymentType: pType,
              paidAmount: paid,
              lines: lines.map(l => ({ quantity: l.quantity, unitPrice: l.unitPrice, discountType: l.discountType, discountValue: l.discountValue })),
              expenses: expenses.map(e => ({ amount: e.amount }))
            });
            sumSubtotalEl.textContent = formatCurrencyPreview(serverSum.goodsSubtotal);
            sumDiscountEl.textContent = formatCurrencyPreview(serverSum.totalDiscount);
            sumNetEl.textContent = formatCurrencyPreview(serverSum.netGoodsTotal);
            sumExpensesEl.textContent = formatCurrencyPreview(serverSum.totalSellingExpenses);
            sumTaxEl.textContent = `${formatCurrencyPreview(serverSum.taxAmount)} (${serverSum.taxRate}%)`;
            sumGrandEl.textContent = formatCurrencyPreview(serverSum.grandTotal);
            sumPaidEl.textContent = formatCurrencyPreview(serverSum.paidAmount);
            sumRemainingEl.textContent = formatCurrencyPreview(serverSum.remainingAmount);
          } catch {
            // Client calculation remains active
          }
        }, 250);
      }

      hDiscTypeSel.addEventListener("change", updateFinancialSummary);
      hDiscValInput.addEventListener("input", updateFinancialSummary);
      taxRateInput.addEventListener("input", updateFinancialSummary);
      paidInput.addEventListener("input", updateFinancialSummary);

      function renderLines(): void {
        linesHost.innerHTML = lines
          .map((line, idx) => {
            const pDetail = detailCache.get(line.productId);
            const batches = batchesCache.get(line.productId) ?? [];
            const unitOptions = pDetail
              ? [
                  `<option value="${pDetail.baseUnitId}" ${line.unitId === pDetail.baseUnitId ? "selected" : ""}>${esc(localizedName(pDetail.baseUnitNameAr, pDetail.baseUnitNameEn))}</option>`,
                  ...pDetail.additionalUnits.map((u) => `<option value="${u.unitId}" ${line.unitId === u.unitId ? "selected" : ""}>${esc(localizedName(u.unitNameAr, u.unitNameEn))}</option>`)
                ].join("")
              : "";

            return `
              <div class="grid grid-cols-1 gap-2 rounded-lg border border-border p-2 sm:grid-cols-12 items-center" data-lidx="${idx}">
                <select data-l-prod class="input-field text-xs sm:col-span-3">
                  ${products.map((p) => `<option value="${p.id}" ${p.id === line.productId ? "selected" : ""}>${esc(p.code)} - ${esc(localizedName(p.nameAr, p.nameEn))}</option>`).join("")}
                </select>
                <select data-l-batch class="input-field text-xs sm:col-span-2">
                  <option value="">— ${esc(t("batch"))} —</option>
                  ${batches.map((b) => `<option value="${b.id}" ${b.id === line.productBatchId ? "selected" : ""}>${esc(b.batchNumber)}</option>`).join("")}
                </select>
                <select data-l-unit class="input-field text-xs sm:col-span-1">${unitOptions}</select>
                <input data-l-qty data-qty type="number" step="1" min="1" inputmode="numeric" pattern="[0-9]*" class="input-field text-xs sm:col-span-1" value="${Math.floor(line.quantity) || 1}" title="${esc(t("quantity"))}" />
                <input data-l-price type="number" step="0.01" min="0" class="input-field text-xs sm:col-span-2" value="${line.unitPrice}" title="${esc(t("salesUnitPrice"))}" />
                <select data-l-dtype class="input-field text-xs sm:col-span-1">
                  <option value="1" ${line.discountType === 1 ? "selected" : ""}>${esc(t("fixedDiscount"))}</option>
                  <option value="2" ${line.discountType === 2 ? "selected" : ""}>%</option>
                </select>
                <input data-l-dval type="number" step="0.01" min="0" class="input-field text-xs sm:col-span-1" value="${line.discountValue}" title="${esc(t("discount"))}" />
                <button type="button" data-l-rem class="text-xs text-danger hover:underline sm:col-span-1">✕</button>
              </div>
            `;
          })
          .join("");

        linesHost.querySelectorAll<HTMLElement>("[data-lidx]").forEach((row) => {
          const idx = Number(row.dataset.lidx);
          row.querySelector<HTMLSelectElement>("[data-l-prod]")?.addEventListener("change", async (e) => {
            const pid = Number((e.currentTarget as HTMLSelectElement).value);
            await ensureProductData(pid);
            const p = products.find((x) => x.id === pid)!;
            lines[idx].productId = pid;
            lines[idx].unitId = p.baseUnitId;
            lines[idx].productBatchId = null;
            lines[idx].unitPrice = p.defaultSellingPrice;
            renderLines();
            updateFinancialSummary();
          });
          row.querySelector<HTMLSelectElement>("[data-l-batch]")?.addEventListener("change", (e) => {
            const val = (e.currentTarget as HTMLSelectElement).value;
            lines[idx].productBatchId = val ? Number(val) : null;
          });
          row.querySelector<HTMLSelectElement>("[data-l-unit]")?.addEventListener("change", (e) => {
            lines[idx].unitId = Number((e.currentTarget as HTMLSelectElement).value);
          });
          row.querySelector<HTMLInputElement>("[data-l-qty]")?.addEventListener("input", (e) => {
            const val = Math.floor(Number((e.currentTarget as HTMLInputElement).value) || 0);
            if (val > 0) {
              lines[idx].quantity = val;
            }
            updateFinancialSummary();
          });
          row.querySelector<HTMLInputElement>("[data-l-qty]")?.addEventListener("change", (e) => {
            const raw = Math.floor(Number((e.currentTarget as HTMLInputElement).value) || 0);
            const val = Math.max(1, raw);
            (e.currentTarget as HTMLInputElement).value = String(val);
            lines[idx].quantity = val;
            updateFinancialSummary();
          });
          row.querySelector<HTMLInputElement>("[data-l-price]")?.addEventListener("input", (e) => {
            lines[idx].unitPrice = Number((e.currentTarget as HTMLInputElement).value);
            updateFinancialSummary();
          });
          row.querySelector<HTMLSelectElement>("[data-l-dtype]")?.addEventListener("change", (e) => {
            lines[idx].discountType = Number((e.currentTarget as HTMLSelectElement).value) as DiscountType;
            updateFinancialSummary();
          });
          row.querySelector<HTMLInputElement>("[data-l-dval]")?.addEventListener("input", (e) => {
            lines[idx].discountValue = Number((e.currentTarget as HTMLInputElement).value);
            updateFinancialSummary();
          });
          row.querySelector("[data-l-rem]")?.addEventListener("click", () => {
            if (lines.length <= 1) return;
            lines.splice(idx, 1);
            renderLines();
            updateFinancialSummary();
          });
        });

        bindAllIntegerQuantityInputs(linesHost);
      }

      function renderExpenses(): void {
        expHost.innerHTML = expenses
          .map(
            (exp, idx) => `
          <div class="grid grid-cols-1 gap-2 rounded-lg border border-border p-2 sm:grid-cols-12 items-center" data-eidx="${idx}">
            <select data-e-type class="input-field text-xs sm:col-span-3">
              <option value="1" ${exp.expenseType === 1 ? "selected" : ""}>${esc(t("expenseDelivery"))}</option>
              <option value="2" ${exp.expenseType === 2 ? "selected" : ""}>${esc(t("expenseTransportation"))}</option>
              <option value="3" ${exp.expenseType === 3 ? "selected" : ""}>${esc(t("expenseCommission"))}</option>
              <option value="4" ${exp.expenseType === 4 ? "selected" : ""}>${esc(t("expensePackaging"))}</option>
              <option value="5" ${exp.expenseType === 5 ? "selected" : ""}>${esc(t("expenseOther"))}</option>
            </select>
            <input data-e-desc class="input-field text-xs sm:col-span-6" placeholder="${esc(t("reason"))}" value="${esc(exp.description)}" required />
            <input data-e-amt type="number" step="0.01" min="0" class="input-field text-xs sm:col-span-2" value="${exp.amount}" />
            <button type="button" data-e-rem class="text-xs text-danger hover:underline sm:col-span-1">✕</button>
          </div>`
          )
          .join("");

        expHost.querySelectorAll<HTMLElement>("[data-eidx]").forEach((row) => {
          const idx = Number(row.dataset.eidx);
          row.querySelector<HTMLSelectElement>("[data-e-type]")?.addEventListener("change", (e) => {
            expenses[idx].expenseType = Number((e.currentTarget as HTMLSelectElement).value) as SalesExpenseType;
          });
          row.querySelector<HTMLInputElement>("[data-e-desc]")?.addEventListener("input", (e) => {
            expenses[idx].description = (e.currentTarget as HTMLInputElement).value;
          });
          row.querySelector<HTMLInputElement>("[data-e-amt]")?.addEventListener("input", (e) => {
            expenses[idx].amount = Number((e.currentTarget as HTMLInputElement).value);
            updateFinancialSummary();
          });
          row.querySelector("[data-e-rem]")?.addEventListener("click", () => {
            expenses.splice(idx, 1);
            renderExpenses();
            updateFinancialSummary();
          });
        });
      }

      modalEl.querySelector("[data-add-line]")?.addEventListener("click", async () => {
        const p = products[0];
        await ensureProductData(p.id);
        lines.push({ productId: p.id, productBatchId: null, unitId: p.baseUnitId, quantity: 1, unitPrice: p.defaultSellingPrice, discountType: 1, discountValue: 0, notes: "" });
        renderLines();
        updateFinancialSummary();
      });

      modalEl.querySelector("[data-add-exp]")?.addEventListener("click", () => {
        expenses.push({ expenseType: 1, description: t("expenseDelivery"), amount: 0 });
        renderExpenses();
        updateFinancialSummary();
      });

      renderLines();
      renderExpenses();
      updateFinancialSummary();

      form.addEventListener("submit", async (e) => {
        e.preventDefault();
        const fd = new FormData(form);
        const paymentType = Number(fd.get("paymentType")) as SalesPaymentType;
        const repVal = String(fd.get("salesRepresentativeId") ?? "").trim();
        const parsedRepId = Number(repVal);
        if (!repVal || !Number.isInteger(parsedRepId) || parsedRepId <= 0) {
          showToast(
            getLang() === "ar"
              ? "مندوب المبيعات مطلوب لكل فاتورة بيع."
              : "Sales representative is required for every sales invoice.",
            "error"
          );
          repSel.focus();
          return;
        }
        const taxOverrideRaw = String(fd.get("taxRateOverride") ?? "").trim();

        const accType = Number(fd.get("paymentAccountType")) as PaymentAccountType;
        const rawBankId = Number(fd.get("bankAccountId") || 0);
        const bank = banks.find((b) => b.id === rawBankId);

        const payload = {
          customerId: Number(fd.get("customerId")),
          salesRepresentativeId: parsedRepId,
          warehouseId: Number(fd.get("warehouseId")),
          invoiceNumber: existing ? undefined : (String(fd.get("invoiceNumber") ?? "").trim() || null),
          invoiceDate: String(fd.get("invoiceDate")),
          headerDiscountType: Number(fd.get("headerDiscountType")) as DiscountType,
          headerDiscountValue: Number(fd.get("headerDiscountValue") || 0),
          taxRateOverride: taxOverrideRaw ? Number(taxOverrideRaw) : null,
          paymentType,
          paidAmount: Number(fd.get("paidAmount") || 0),
          paymentMethod: paymentType === 2 ? null : (Number(fd.get("paymentMethod")) as PaymentMethod),
          paymentAccountType: paymentType === 2 ? null : accType,
          bankAccountId: paymentType === 2 || accType !== 2 ? null : (rawBankId > 0 ? rawBankId : null),
          bankAccountName: paymentType === 2 || accType !== 2 ? null : (bank ? bank.bankNameEn : existing?.bankAccountName ?? null),
          paymentReference: String(fd.get("paymentReference") ?? "").trim() || null,
          notes: String(fd.get("notes") ?? "").trim() || null,
          rowVersion: existing?.rowVersion,
          lines: lines.map((l) => ({
            productId: l.productId,
            productBatchId: l.productBatchId,
            unitId: l.unitId,
            quantity: l.quantity,
            unitPrice: l.unitPrice,
            discountType: l.discountType,
            discountValue: l.discountValue,
            notes: l.notes || null
          })),
          expenses: expenses.map((x) => ({
            expenseType: x.expenseType,
            description: x.description,
            amount: x.amount
          }))
        };

        for (const l of lines) {
          if (l.quantity <= 0 || l.quantity !== Math.floor(l.quantity)) {
            showToast(t("quantityMustBePositiveInteger") || "الكمية يجب أن تكون عدداً صحيحاً موجباً", "error");
            return;
          }
        }

        try {
          if (existing) await bridge.put(`api/v1/sales/invoices/${existing.id}`, payload);
          else await bridge.post("api/v1/sales/invoices", payload);
          showToast(t("savedSuccess"));
          close();
          onSaved();
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });
    }
  });
}

async function openInvoiceDetails(id: number, onChanged: () => void): Promise<void> {
  const doc = await bridge.get<SalesInvoiceDetailDto>(`api/v1/sales/invoices/${id}`);
  const totalDiscountAmount = doc.lines.reduce((acc, l) => acc + l.discountAmount, 0) + doc.headerDiscountAmount;

  openModal({
    title: `${doc.invoiceNumber} — ${localizedName(doc.customerNameAr, doc.customerNameEn)}`,
    maxWidthClass: "max-w-4xl",
    bodyHtml: `
      <div class="space-y-4">
        <div class="grid grid-cols-2 gap-3 text-xs sm:grid-cols-5">
          <div><span class="text-ink-muted">${esc(t("docDate"))}:</span> <strong>${esc(doc.invoiceDate)}</strong></div>
          <div><span class="text-ink-muted">${esc(t("salesRep"))}:</span> <strong>${doc.salesRepresentativeId ? esc(localizedName(doc.salesRepresentativeNameAr ?? "", doc.salesRepresentativeNameEn ?? "")) : `<span class="text-danger">${esc(getLang() === "ar" ? "غير محدد" : "Not assigned")}</span>`}</strong></div>
          <div><span class="text-ink-muted">${esc(t("warehouse"))}:</span> <strong>${esc(localizedName(doc.warehouseNameAr, doc.warehouseNameEn))}</strong></div>
          <div><span class="text-ink-muted">${esc(t("paymentType"))}:</span> <strong>${esc(paymentTypeLabel(doc.paymentType))}</strong></div>
          <div>${docStatusBadge(doc.status)}</div>
        </div>

        <div class="rounded-lg border border-teal-500/30 bg-teal-50/50 dark:bg-teal-950/20 p-3 text-xs">
          <div class="font-semibold text-ink text-sm mb-2">${esc(t("financialSummary"))}</div>
          <div class="grid grid-cols-2 gap-2 sm:grid-cols-4">
            <div><span class="text-ink-muted">${esc(t("goodsSubtotal"))}:</span> <strong>${esc(formatCurrencyPreview(doc.goodsSubtotal))}</strong></div>
            <div><span class="text-ink-muted">${esc(t("totalDiscount"))}:</span> <strong>${esc(formatCurrencyPreview(totalDiscountAmount))}</strong></div>
            <div><span class="text-ink-muted">${esc(t("netGoodsTotal"))}:</span> <strong>${esc(formatCurrencyPreview(doc.netGoodsTotal))}</strong></div>
            <div><span class="text-ink-muted">${esc(t("sellingExpenses"))}:</span> <strong>${esc(formatCurrencyPreview(doc.totalSellingExpenses))}</strong></div>
            <div><span class="text-ink-muted">${esc(t("tax"))}:</span> <strong>${esc(formatCurrencyPreview(doc.taxAmount))} (${doc.taxRate}%)</strong></div>
            <div><span class="text-ink-muted">${esc(t("grandTotal"))}:</span> <strong class="text-base font-bold text-teal-700">${esc(formatCurrencyPreview(doc.grandTotal))}</strong></div>
            <div><span class="text-ink-muted">${esc(t("paidAmount"))}:</span> <strong class="text-sm font-semibold text-success">${esc(formatCurrencyPreview(doc.paidAmount))}</strong></div>
            <div><span class="text-ink-muted">${esc(t("remainingAmount"))}:</span> <strong class="text-sm font-semibold text-amber-700">${esc(formatCurrencyPreview(doc.remainingAmount))}</strong></div>
          </div>
          <div class="mt-2 grid grid-cols-2 gap-2 border-t border-teal-200/50 pt-2 sm:grid-cols-3">
            <div><span class="text-ink-muted">${esc(t("costAtSale"))}:</span> <strong>${esc(formatCurrencyPreview(doc.totalCostOfGoodsSold))}</strong></div>
            <div><span class="text-ink-muted">${esc(t("returnedAmount"))}:</span> <strong>${esc(formatCurrencyPreview(doc.returnedTotalAmount))}</strong></div>
            <div><span class="text-ink-muted">${esc(t("historicalProfit"))}:</span> <strong class="text-success">${esc(formatCurrencyPreview(doc.netHistoricalProfit))}</strong></div>
          </div>
        </div>

        <div class="overflow-x-auto rounded-lg border border-border">
          <table class="min-w-full text-xs">
            <thead class="bg-surface-muted text-ink-secondary">
              <tr>
                <th class="px-3 py-2 text-start">${esc(t("product"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("quantity"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("salesUnitPrice"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("discount"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("costAtSale"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("returnableQty"))}</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-border">
              ${doc.lines
                .map(
                  (l) => `
                <tr>
                  <td class="px-3 py-2">${esc(l.productCode)} - ${esc(localizedName(l.productNameAr, l.productNameEn))}</td>
                  <td class="px-3 py-2">${formatInventoryQuantity(l.quantity)} ${esc(localizedName(l.unitNameAr, l.unitNameEn))}</td>
                  <td class="px-3 py-2">${esc(formatCurrencyPreview(l.unitPrice))}</td>
                  <td class="px-3 py-2">${esc(formatCurrencyPreview(l.discountAmount))}</td>
                  <td class="px-3 py-2">${esc(formatCurrencyPreview(l.unitCostAtSale))}</td>
                  <td class="px-3 py-2">${formatInventoryQuantity(l.remainingReturnableBaseQuantity)}</td>
                </tr>`
                )
                .join("")}
            </tbody>
          </table>
        </div>

        ${
          doc.expenses.length > 0
            ? `<div class="rounded-lg border border-border p-3 text-xs space-y-1">
                <div class="font-semibold text-ink">${esc(t("sellingExpenses"))}</div>
                ${doc.expenses.map((e) => `<div>${esc(expenseTypeLabel(e.expenseType))}: ${esc(e.description)} — <strong>${esc(formatCurrencyPreview(e.amount))}</strong></div>`).join("")}
              </div>`
            : ""
        }

        <div class="flex flex-wrap items-center justify-between gap-2 pt-2">
          <div class="flex items-center gap-2">
            <button type="button" data-s-print class="btn-secondary text-xs">🖨️ ${esc(t("printInvoice"))}</button>
            <button type="button" data-s-pdf class="btn-secondary text-xs">📄 ${esc(t("exportPdfOfficial"))}</button>
          </div>
          <div class="flex gap-2">
            ${doc.status === 1 ? `<button type="button" data-s-approve class="btn-primary">${esc(t("approve"))}</button>` : ""}
          </div>
        </div>
        ${
          doc.status === 2
            ? `<form data-s-cancel class="flex flex-col gap-2 rounded-lg border border-danger/30 bg-danger-soft/20 p-3 sm:flex-row sm:items-center">
                <input name="reason" class="input-field text-xs flex-1" placeholder="${esc(t("cancellationReason"))}" required />
                <button type="submit" class="btn-danger text-xs whitespace-nowrap">${esc(t("cancelDoc"))}</button>
              </form>`
            : ""
        }
      </div>
    `,
    onMount: (modalEl, close) => {
      modalEl.querySelector("[data-s-print]")?.addEventListener("click", () => {
        const printContent = renderDocumentPrintHtml({
          documentTypeTitleAr: "فاتورة مبيعات ضريبية",
          documentTypeTitleEn: "Tax Sales Invoice",
          documentNumber: doc.invoiceNumber,
          documentDate: doc.invoiceDate,
          status: doc.status === 2 ? t("approved") : doc.status === 3 ? t("cancelled") : t("draft"),
          warehouseNameAr: doc.warehouseNameAr,
          warehouseNameEn: doc.warehouseNameEn,
          repNameAr: doc.salesRepresentativeNameAr ?? undefined,
          repNameEn: doc.salesRepresentativeNameEn ?? undefined,
          counterpartyLabelAr: "بيانات العميل",
          counterpartyLabelEn: "Customer Information",
          counterpartyCode: doc.customerCode,
          counterpartyNameAr: doc.customerNameAr,
          counterpartyNameEn: doc.customerNameEn,
          paymentTypeLabel: paymentTypeLabel(doc.paymentType),
          paymentReference: doc.paymentReference,
          notes: doc.notes,
          lines: doc.lines.map((l) => ({
            code: l.productCode,
            nameAr: l.productNameAr,
            nameEn: l.productNameEn,
            unitAr: l.unitNameAr,
            unitEn: l.unitNameEn,
            batchNumber: l.batchNumber,
            quantity: l.quantity,
            unitPrice: l.unitPrice,
            discountAmount: l.discountAmount,
            netAmount: l.lineNetAmount
          })),
          summary: {
            goodsSubtotal: doc.goodsSubtotal,
            discountTotal: totalDiscountAmount,
            netGoodsTotal: doc.netGoodsTotal,
            expensesTotal: doc.totalSellingExpenses,
            taxRate: doc.taxRate,
            taxAmount: doc.taxAmount,
            grandTotal: doc.grandTotal,
            paidAmount: doc.paidAmount,
            remainingAmount: doc.remainingAmount
          }
        });
        printHtml(printContent, `${doc.invoiceNumber} - Sales Invoice`);
      });

      modalEl.querySelector("[data-s-pdf]")?.addEventListener("click", async () => {
        try {
          await bridge.exportFile(`api/v1/sales/invoices/${doc.id}/pdf?lang=${getLang()}`);
          showToast(t("exportedSuccess"));
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });

      modalEl.querySelector("[data-s-approve]")?.addEventListener("click", async () => {
        if (!doc.salesRepresentativeId || doc.salesRepresentativeId <= 0) {
          showToast(
            getLang() === "ar"
              ? "مندوب المبيعات مطلوب لاعتماد فاتورة البيع. يرجى تعديل الفاتورة واختيار مندوب أولاً."
              : "Sales representative is required to approve a sales invoice. Please edit the invoice and select a representative first.",
            "error"
          );
          return;
        }
        try {
          await bridge.post(`api/v1/sales/invoices/${doc.id}/approve`, { rowVersion: doc.rowVersion });
          showToast(t("approvedSuccess"));
          close();
          onChanged();
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });

      modalEl.querySelector<HTMLFormElement>("[data-s-cancel]")?.addEventListener("submit", async (e) => {
        e.preventDefault();
        const reason = String(new FormData(e.currentTarget as HTMLFormElement).get("reason") ?? "").trim();
        try {
          await bridge.post(`api/v1/sales/invoices/${doc.id}/cancel`, { rowVersion: doc.rowVersion, reason });
          showToast(t("cancelledSuccess"));
          close();
          onChanged();
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });
    }
  });
}

async function renderReturnsTab(host: HTMLElement): Promise<void> {
  const { reload } = createDataTable<SalesReturnDto>({
    container: host,
    columns: [
      { key: "num", label: t("returnNumber"), render: (r) => `<span class="font-mono text-xs font-semibold">${esc(r.returnNumber)}</span>` },
      { key: "date", label: t("docDate"), render: (r) => esc(r.returnDate) },
      { key: "inv", label: t("invoiceNumber"), render: (r) => esc(r.originalInvoiceNumber) },
      { key: "cus", label: t("customers"), render: (r) => esc(localizedName(r.customerNameAr, r.customerNameEn)) },
      { key: "wh", label: getLang() === "ar" ? "المخزن المُستلِم" : "Received Into", render: (r) => esc(localizedName(r.warehouseNameAr, r.warehouseNameEn) || "-") },
      { key: "tot", label: t("totalReturnAmount"), render: (r) => `<span class="font-semibold">${esc(formatCurrencyPreview(r.totalReturnAmount))}</span>` },
      { key: "ref", label: t("refundPayable"), render: (r) => esc(formatCurrencyPreview(r.refundPayableAmount)) },
      { key: "st", label: t("status"), render: (r) => docStatusBadge(r.status) },
      {
        key: "act",
        label: t("actions"),
        render: (r) => `
          <div class="inline-flex flex-wrap gap-1.5">
            <button type="button" data-sret-view="${r.id}" class="rounded-control border border-border px-2 py-1 text-xs hover:bg-surface-muted">${esc(t("view"))}</button>
            ${r.status === 1 ? `<button type="button" data-sret-del="${r.id}" class="rounded-control border border-red-200 bg-danger-soft px-2 py-1 text-xs text-danger hover:bg-red-100">${esc(t("delete"))}</button>` : ""}
          </div>
        `
      }
    ],
    fetchPage: (p) =>
      bridge.get<PagedResult<SalesReturnDto>>(
        `api/v1/sales/returns${toQueryString({ pageNumber: p.pageNumber, pageSize: p.pageSize, search: p.search })}`
      ),
    onExportExcel: async (search) => {
      await bridge.exportFile(`api/v1/sales/returns/export/excel${toQueryString({ search, lang: getLang() })}`);
      showToast(t("exportedSuccess"));
    },
    onExportPdf: async (search) => {
      await bridge.exportFile(`api/v1/sales/returns/export/pdf${toQueryString({ search, lang: getLang() })}`);
      showToast(t("exportedSuccess"));
    },
    onAdd: () => void openReturnCreator(reload)
  });

  host.querySelector<HTMLElement>("[data-active-filter]")?.classList.add("hidden");

  host.addEventListener("click", (ev) => {
    const target = ev.target as HTMLElement;
    const viewId = target.closest<HTMLElement>("[data-sret-view]")?.dataset.sretView;
    const delId = target.closest<HTMLElement>("[data-sret-del]")?.dataset.sretDel;

    if (viewId) void openReturnDetails(Number(viewId), reload);
    else if (delId) {
      confirmDelete(async () => {
        await bridge.delete(`api/v1/sales/returns/${delId}`);
        showToast(t("deletedSuccess"));
        reload();
      });
    }
  });
}

async function openReturnCreator(onSaved: () => void): Promise<void> {
  const [approvedInvoices, warehouses] = await Promise.all([
    fetchApprovedSalesInvoices(),
    fetchLookupWarehouses()
  ]);

  if (approvedInvoices.length === 0) {
    showToast("No approved sales invoices available to return.", "error");
    return;
  }

  let selectedDetail: SalesInvoiceDetailDto = await bridge.get<SalesInvoiceDetailDto>(`api/v1/sales/invoices/${approvedInvoices[0].id}`);
  const today = toLocalIsoDate();

  openModal({
    title: t("salesReturns"),
    maxWidthClass: "max-w-3xl",
    bodyHtml: `
      <form data-sret-form class="space-y-4">
        <div class="grid grid-cols-1 gap-3 sm:grid-cols-3">
          <div class="sm:col-span-2">
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("selectSalesInvoice"))}</label>
            <select name="salesInvoiceId" data-sr-inv class="input-field text-sm">
              ${approvedInvoices.map((i) => `<option value="${i.id}">${esc(i.invoiceNumber)} — ${esc(localizedName(i.customerNameAr, i.customerNameEn))}</option>`).join("")}
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("docDate"))}</label>
            <input name="returnDate" type="date" class="input-field text-sm" value="${today}" required />
          </div>
          <div class="sm:col-span-2">
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("reason"))}</label>
            <input name="reason" class="input-field text-sm" required />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("returnWarehouse"))}</label>
            <select name="returnWarehouseId" data-sr-wh class="input-field text-sm">
              ${warehouses.map((w) => `<option value="${w.id}" ${w.id === selectedDetail.warehouseId ? "selected" : ""}>${esc(localizedName(w.nameAr, w.nameEn))}</option>`).join("")}
            </select>
          </div>
        </div>
        <div data-sr-lines class="space-y-2 max-h-56 overflow-y-auto"></div>
        <div class="flex justify-end"><button type="submit" class="btn-primary">${esc(t("save"))}</button></div>
      </form>
    `,
    onMount: (modalEl, close) => {
      const linesHost = modalEl.querySelector<HTMLElement>("[data-sr-lines]")!;
      const invSel = modalEl.querySelector<HTMLSelectElement>("[data-sr-inv]")!;
      const whSel = modalEl.querySelector<HTMLSelectElement>("[data-sr-wh]")!;

      function renderReturnableLines(): void {
        const returnable = selectedDetail.lines.filter((l) => l.remainingReturnableBaseQuantity > 0);
        if (returnable.length === 0) {
          linesHost.innerHTML = `<p class="text-xs text-danger">All quantities on this invoice have already been returned.</p>`;
          return;
        }
        linesHost.innerHTML = returnable
          .map(
            (l) => `
          <div class="grid grid-cols-1 gap-2 rounded-lg border border-border p-2 sm:grid-cols-12 items-center" data-rlid="${l.id}">
            <div class="text-xs sm:col-span-5">${esc(l.productCode)} - ${esc(localizedName(l.productNameAr, l.productNameEn))} (${esc(t("returnableQty"))}: ${formatInventoryQuantity(l.remainingReturnableBaseQuantity)})</div>
            <input data-rl-qty data-qty type="number" step="1" min="0" max="${Math.floor(l.remainingReturnableBaseQuantity)}" inputmode="numeric" pattern="[0-9]*" class="input-field text-xs sm:col-span-3" value="0" />
            <select data-rl-status class="input-field text-xs sm:col-span-4">
              <option value="1">${esc(t("available"))}</option>
              <option value="2">${esc(t("damaged"))}</option>
              <option value="3">${esc(t("expired"))}</option>
            </select>
          </div>`
          )
          .join("");
        bindAllIntegerQuantityInputs(linesHost);
      }

      invSel.addEventListener("change", async () => {
        selectedDetail = await bridge.get<SalesInvoiceDetailDto>(`api/v1/sales/invoices/${invSel.value}`);
        whSel.value = String(selectedDetail.warehouseId);
        renderReturnableLines();
      });

      renderReturnableLines();

      modalEl.querySelector<HTMLFormElement>("[data-sret-form]")?.addEventListener("submit", async (e) => {
        e.preventDefault();
        const fd = new FormData(e.currentTarget as HTMLFormElement);
        const lines: { salesInvoiceLineId: number; quantity: number; stockStatus: StockStatus }[] = [];

        linesHost.querySelectorAll<HTMLElement>("[data-rlid]").forEach((row) => {
          const raw = Number(row.querySelector<HTMLInputElement>("[data-rl-qty]")?.value || 0);
          const qty = Math.floor(raw);
          if (qty > 0) {
            lines.push({
              salesInvoiceLineId: Number(row.dataset.rlid),
              quantity: qty,
              stockStatus: Number(row.querySelector<HTMLSelectElement>("[data-rl-status]")?.value || 1) as StockStatus
            });
          }
        });

        if (lines.length === 0) {
          showToast("Enter a return quantity greater than 0 on at least one line.", "error");
          return;
        }

        try {
          await bridge.post("api/v1/sales/returns", {
            salesInvoiceId: Number(fd.get("salesInvoiceId")),
            returnWarehouseId: Number(fd.get("returnWarehouseId")),
            returnDate: String(fd.get("returnDate")),
            reason: String(fd.get("reason")),
            lines
          });
          showToast(t("savedSuccess"));
          close();
          onSaved();
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });
    }
  });
}

async function openReturnDetails(id: number, onChanged: () => void): Promise<void> {
  const ret = await bridge.get<SalesReturnDetailDto>(`api/v1/sales/returns/${id}`);

  openModal({
    title: `${ret.returnNumber} — ${ret.originalInvoiceNumber}`,
    maxWidthClass: "max-w-3xl",
    bodyHtml: `
      <div class="space-y-4 text-xs">
        <div class="grid grid-cols-2 gap-3 sm:grid-cols-5">
          <div><span class="text-ink-muted">${esc(t("customers"))}:</span> <strong>${esc(localizedName(ret.customerNameAr, ret.customerNameEn))}</strong></div>
          <div><span class="text-ink-muted">${esc(getLang() === "ar" ? "المخزن المُستلِم" : "Received Into")}:</span> <strong>${esc(localizedName(ret.warehouseNameAr, ret.warehouseNameEn) || "-")}</strong></div>
          <div><span class="text-ink-muted">${esc(t("totalReturnAmount"))}:</span> <strong>${esc(formatCurrencyPreview(ret.totalReturnAmount))}</strong></div>
          <div><span class="text-ink-muted">${esc(t("receivableBalance"))}:</span> <strong>-${esc(formatCurrencyPreview(ret.receivableDeductionAmount))}</strong></div>
          <div><span class="text-ink-muted">${esc(t("refundPayable"))}:</span> <strong class="text-teal-700">${esc(formatCurrencyPreview(ret.refundPayableAmount))}</strong></div>
        </div>
        <div class="overflow-x-auto rounded-lg border border-border">
          <table class="min-w-full text-xs">
            <thead class="bg-surface-muted text-ink-secondary">
              <tr>
                <th class="px-3 py-2 text-start">${esc(t("product"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("quantity"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("stockStatus"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("totalValue"))}</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-border">
              ${ret.lines
                .map(
                  (l) => `
                <tr>
                  <td class="px-3 py-2">${esc(l.productCode)} - ${esc(localizedName(l.productNameAr, l.productNameEn))}</td>
                  <td class="px-3 py-2">${formatInventoryQuantity(l.quantity)} ${esc(localizedName(l.unitNameAr, l.unitNameEn))}</td>
                  <td class="px-3 py-2">${l.stockStatus === 1 ? esc(t("available")) : l.stockStatus === 2 ? esc(t("damaged")) : esc(t("expired"))}</td>
                  <td class="px-3 py-2 font-semibold">${esc(formatCurrencyPreview(l.lineTotal))}</td>
                </tr>`
                )
                .join("")}
            </tbody>
          </table>
        </div>

        <div class="flex flex-wrap items-center justify-between gap-2 pt-2">
          <div class="flex items-center gap-2">
            <button type="button" data-sr-print class="btn-secondary text-xs">🖨️ ${esc(t("printDocument"))}</button>
            <button type="button" data-sr-pdf class="btn-secondary text-xs">📄 ${esc(t("exportPdfOfficial"))}</button>
          </div>
          <div>
            ${ret.status === 1 ? `<button type="button" data-sr-approve class="btn-primary">${esc(t("approve"))}</button>` : ""}
          </div>
        </div>

        ${
          ret.status === 2
            ? `<form data-sr-cancel class="flex flex-col gap-2 rounded-lg border border-danger/30 bg-danger-soft/20 p-3 sm:flex-row sm:items-center">
                <input name="reason" class="input-field text-xs flex-1" placeholder="${esc(t("cancellationReason"))}" required />
                <button type="submit" class="btn-danger text-xs">${esc(t("cancelDoc"))}</button>
              </form>`
            : ""
        }
      </div>
    `,
    onMount: (modalEl, close) => {
      modalEl.querySelector("[data-sr-print]")?.addEventListener("click", () => {
        const printContent = renderDocumentPrintHtml({
          documentTypeTitleAr: "إشعار مرتجع مبيعات",
          documentTypeTitleEn: "Sales Return Credit Note",
          documentNumber: ret.returnNumber,
          documentDate: ret.returnDate,
          status: ret.status === 2 ? t("approved") : ret.status === 3 ? t("cancelled") : t("draft"),
          warehouseNameAr: ret.warehouseNameAr,
          warehouseNameEn: ret.warehouseNameEn,
          counterpartyLabelAr: "بيانات العميل",
          counterpartyLabelEn: "Customer Information",
          counterpartyNameAr: ret.customerNameAr,
          counterpartyNameEn: ret.customerNameEn,
          notes: ret.reason,
          lines: ret.lines.map((l) => ({
            code: l.productCode,
            nameAr: l.productNameAr,
            nameEn: l.productNameEn,
            unitAr: l.unitNameAr,
            unitEn: l.unitNameEn,
            batchNumber: l.batchNumber,
            quantity: l.quantity,
            unitPrice: l.unitPrice,
            discountAmount: 0,
            netAmount: l.lineTotal
          })),
          summary: {
            goodsSubtotal: ret.subtotal,
            discountTotal: 0,
            netGoodsTotal: ret.subtotal,
            taxRate: ret.subtotal > 0 ? (ret.taxAmount / ret.subtotal) * 100 : 0,
            taxAmount: ret.taxAmount,
            grandTotal: ret.totalReturnAmount
          }
        });
        printHtml(printContent, `${ret.returnNumber} - Sales Return`);
      });

      modalEl.querySelector("[data-sr-pdf]")?.addEventListener("click", async () => {
        try {
          await bridge.exportFile(`api/v1/sales/returns/${ret.id}/pdf?lang=${getLang()}`);
          showToast(t("exportedSuccess"));
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });
      modalEl.querySelector("[data-sr-approve]")?.addEventListener("click", async () => {
        try {
          await bridge.post(`api/v1/sales/returns/${ret.id}/approve`, { rowVersion: ret.rowVersion });
          showToast(t("approvedSuccess"));
          close();
          onChanged();
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });

      modalEl.querySelector<HTMLFormElement>("[data-sr-cancel]")?.addEventListener("submit", async (e) => {
        e.preventDefault();
        const reason = String(new FormData(e.currentTarget as HTMLFormElement).get("reason") ?? "").trim();
        try {
          await bridge.post(`api/v1/sales/returns/${ret.id}/cancel`, { rowVersion: ret.rowVersion, reason });
          showToast(t("cancelledSuccess"));
          close();
          onChanged();
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });
    }
  });
}

async function renderBalancesTab(host: HTMLElement): Promise<void> {
  const runtime = getRuntimeSettings();
  let customers: CustomerDto[] = [];
  try {
    customers = await fetchLookupCustomers();
  } catch {
    customers = [];
  }

  let filterCustId: number | null = null;
  let filterFromDate = runtime.financialYearStartDate || "";
  let filterToDate = runtime.financialYearEndDate || "";
  let nonZeroOnly = false;

  host.innerHTML = `
    <div class="space-y-6">
      <div data-cbal-host></div>
      <div class="border-t border-border pt-4 space-y-4">
        <div class="rounded-card border border-border bg-surface p-3 space-y-3">
          <div class="flex flex-wrap items-center justify-between gap-3">
            <div>
              <h3 class="text-sm font-semibold text-ink">${esc(t("customerStatement"))}</h3>
              <p class="text-xs text-ink-secondary">${esc(t("customerStatementSummary"))}</p>
            </div>
            <div class="flex flex-wrap items-end gap-2">
              <label class="flex flex-col gap-1 text-[11px] font-medium text-ink-secondary">
                <span>${esc(t("customers"))}</span>
                <select data-c-statement-customer class="input-field min-h-[34px] w-auto min-w-[220px] max-w-[280px] text-xs">
                  <option value="">${esc(t("allCustomers"))}</option>
                  ${customers.map((c) => `<option value="${c.id}">${esc(c.code)} - ${esc(localizedName(c.nameAr, c.nameEn))}</option>`).join("")}
                </select>
              </label>
              <label class="flex flex-col gap-1 text-[11px] font-medium text-ink-secondary">
                <span>${esc(t("fromDate"))}</span>
                <input type="date" data-c-statement-from value="${filterFromDate}" class="input-field min-h-[34px] w-auto text-xs" />
              </label>
              <label class="flex flex-col gap-1 text-[11px] font-medium text-ink-secondary">
                <span>${esc(t("toDate"))}</span>
                <input type="date" data-c-statement-to value="${filterToDate}" class="input-field min-h-[34px] w-auto text-xs" />
              </label>
              <button type="button" data-c-statement-refresh class="btn-secondary min-h-[34px] px-3 text-xs" title="${esc(t("filterBtn"))}">🔄</button>
            </div>
          </div>
        </div>

        <div data-c-statement-kpis class="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-6"></div>

        <div data-cled-host></div>
      </div>
    </div>
  `;

  const balHost = host.querySelector<HTMLElement>("[data-cbal-host]")!;
  const ledHost = host.querySelector<HTMLElement>("[data-cled-host]")!;
  const kpisEl = host.querySelector<HTMLElement>("[data-c-statement-kpis]")!;
  const custSel = host.querySelector<HTMLSelectElement>("[data-c-statement-customer]")!;
  const fromInput = host.querySelector<HTMLInputElement>("[data-c-statement-from]")!;
  const toInput = host.querySelector<HTMLInputElement>("[data-c-statement-to]")!;
  const refreshBtn = host.querySelector<HTMLButtonElement>("[data-c-statement-refresh]")!;

  async function refreshSummary(): Promise<void> {
    try {
      const summary = await bridge.get<AccountStatementSummaryDto>(
        `api/v1/sales/customers/statement-summary${toQueryString({
          partyId: filterCustId ?? undefined,
          fromDate: filterFromDate || undefined,
          toDate: filterToDate || undefined
        })}`
      );
      kpisEl.innerHTML = `
        <div class="rounded-card border border-border bg-surface p-3">
          <div class="text-[11px] text-ink-muted">${esc(t("openingBalance"))}</div>
          <div class="mt-1 text-base font-bold text-ink">${esc(formatCurrencyPreview(summary.openingBalance))}</div>
        </div>
        <div class="rounded-card border border-border bg-surface p-3">
          <div class="flex items-center justify-between">
            <span class="text-[11px] text-ink-muted">${esc(t("totalSales"))}</span>
            <span class="text-[10px] text-teal-700">${esc(t("salesInvoices"))}</span>
          </div>
          <div class="mt-1 text-base font-bold text-ink">${esc(formatCurrencyPreview(summary.totalSales ?? summary.totalDebit))}</div>
        </div>
        <div class="rounded-card border border-border bg-surface p-3">
          <div class="flex items-center justify-between">
            <span class="text-[11px] text-ink-muted">${esc(t("totalPaid"))}</span>
            <span class="text-[10px] text-teal-700">${esc(t("actualCollections"))}</span>
          </div>
          <div class="mt-1 text-base font-bold text-ink">${esc(formatCurrencyPreview(summary.totalInvoicePaid ?? summary.totalCredit))}</div>
        </div>
        <div class="rounded-card border border-border bg-surface p-3">
          <div class="flex items-center justify-between">
            <span class="text-[11px] text-ink-muted">${esc(t("totalInvoiceDebt"))}</span>
            <span class="text-[10px] text-amber-700">${esc(t("customerDebt"))}</span>
          </div>
          <div class="mt-1 text-base font-bold text-ink">${esc(formatCurrencyPreview(summary.totalInvoiceDebt ?? Math.max(0, (summary.totalSales ?? summary.totalDebit) - (summary.totalInvoicePaid ?? summary.totalCredit))))}</div>
        </div>
        <div class="rounded-card border border-border bg-surface p-3">
          <div class="flex items-center justify-between">
            <span class="text-[11px] text-ink-muted">${esc(t("totalReturns"))}</span>
            <span class="text-[10px] text-amber-700">${esc(t("deductedFromReceivable"))}</span>
          </div>
          <div class="mt-1 text-base font-bold text-ink">${esc(formatCurrencyPreview(summary.totalReturns))}</div>
        </div>
        <div class="rounded-card border border-teal-600 bg-teal-50/50 dark:bg-teal-950/20 p-3">
          <div class="flex items-center justify-between">
            <span class="text-[11px] font-semibold text-teal-800 dark:text-teal-300">${esc(t("closingBalance"))}</span>
            <span class="text-[10px] text-teal-700 dark:text-teal-400">
              ${summary.closingBalance >= 0 ? esc(t("customerOwesCompany")) : esc(t("companyOwesCustomer"))}
            </span>
          </div>
          <div class="mt-1 text-base font-bold text-teal-700 dark:text-teal-400">${esc(formatCurrencyPreview(summary.closingBalance))}</div>
        </div>
      `;
    } catch {
      kpisEl.innerHTML = "";
    }
  }

  createDataTable<CustomerBalanceDto>({
    container: balHost,
    extraFiltersHtml: `
      <label class="inline-flex items-center gap-2 text-xs text-ink px-2">
        <input type="checkbox" data-c-nz class="h-4 w-4 accent-teal-700" />
        ${esc(t("nonZeroOnly"))}
      </label>
    `,
    bindExtraFilters: (toolbar, triggerReload) => {
      toolbar.querySelector("[data-c-nz]")?.addEventListener("change", (e) => {
        nonZeroOnly = (e.currentTarget as HTMLInputElement).checked;
        triggerReload();
      });
    },
    columns: [
      { key: "code", label: t("code"), render: (r) => `<span class="font-mono text-xs">${esc(r.customerCode)}</span>` },
      {
        key: "cus",
        label: t("customers"),
        render: (r) => `<button type="button" data-pick-cust="${r.customerId}" class="font-medium text-teal-700 hover:underline text-start" title="${esc(t("customerStatement"))}">${esc(localizedName(r.customerNameAr, r.customerNameEn))}</button>`
      },
      { key: "lim", label: t("creditLimit"), render: (r) => (r.hasUnlimitedCredit ? esc(t("unlimitedCredit")) : esc(formatCurrencyPreview(r.creditLimit))) },
      { key: "rem", label: t("availableCredit"), render: (r) => (r.hasUnlimitedCredit ? esc(t("unlimitedCredit")) : esc(formatCurrencyPreview(r.remainingAvailableCredit ?? 0))) },
      { key: "rec", label: t("receivableBalance"), sortKey: "receivable", render: (r) => `<span class="font-semibold">${esc(formatCurrencyPreview(r.receivableBalance))}</span>` },
      { key: "ref", label: t("refundPayable"), render: (r) => esc(formatCurrencyPreview(r.refundPayableBalance)) },
      { key: "net", label: t("netReceivable"), render: (r) => `<span class="font-semibold text-teal-700">${esc(formatCurrencyPreview(r.netReceivableBalance))}</span>` }
    ],
    fetchPage: (p) =>
      bridge.get<PagedResult<CustomerBalanceDto>>(
        `api/v1/sales/customers/balances${toQueryString({
          pageNumber: p.pageNumber,
          pageSize: p.pageSize,
          search: p.search,
          sortBy: p.sortBy,
          sortDescending: p.sortDescending,
          nonZeroOnly: nonZeroOnly ? "true" : undefined
        })}`
      )
  });

  balHost.querySelector<HTMLElement>("[data-active-filter]")?.classList.add("hidden");

  balHost.addEventListener("click", (e) => {
    const btn = (e.target as HTMLElement).closest<HTMLButtonElement>("[data-pick-cust]");
    if (btn) {
      const cid = Number(btn.dataset.pickCust);
      if (cid) {
        filterCustId = cid;
        custSel.value = String(cid);
        pageNumber = 1;
        void refreshSummary();
        void loadFlatStatement();
      }
    }
  });

  // Flat Statement Toolbar + Table + Document-Level Pagination
  let pageNumber = 1;
  let pageSize = 20;
  let searchQuery = "";
  let lastStatement: CustomerFlatStatementDto | null = null;
  let searchTimer: number | null = null;

  ledHost.innerHTML = `
    <div class="space-y-3">
      <div class="flex flex-wrap items-center justify-between gap-2 rounded-card border border-border bg-surface px-3 py-2.5">
        <div class="flex flex-wrap items-center gap-2">
          <div class="relative">
            <input type="search" data-cfs-search placeholder="${esc(t("searchPlaceholder"))}" class="input-field min-h-[34px] w-[240px] sm:w-[280px] text-xs" />
          </div>
        </div>
        <div class="flex flex-wrap items-center gap-2">
          <button type="button" data-cfs-print class="btn-secondary min-h-[34px] px-3 text-xs">🖨️ ${esc(t("flatStatementPrintBtn"))}</button>
          <button type="button" data-cfs-excel class="btn-secondary min-h-[34px] px-3 text-xs">📊 ${esc(t("exportExcel"))}</button>
          <button type="button" data-cfs-pdf class="btn-secondary min-h-[34px] px-3 text-xs">📄 ${esc(t("exportPdf"))}</button>
        </div>
      </div>

      <div data-cfs-body class="min-h-[120px]"></div>

      <div data-cfs-pager class="flex flex-wrap items-center justify-between gap-3 rounded-card border border-border bg-surface px-3 py-2 text-xs text-ink-secondary">
        <div class="flex items-center gap-2">
          <select data-cfs-pagesize class="input-field min-h-[32px] w-[76px] py-1 text-xs">
            <option value="10">10</option>
            <option value="20" selected>20</option>
            <option value="50">50</option>
            <option value="100">100</option>
          </select>
          <div data-cfs-info class="tabular-nums font-medium text-ink"></div>
        </div>
        <div class="flex items-center gap-2">
          <button type="button" data-cfs-prev class="btn-secondary min-h-[32px] px-3 text-xs disabled:opacity-40 disabled:cursor-not-allowed">${esc(t("previous"))}</button>
          <span data-cfs-page-badge class="inline-flex min-h-[32px] min-w-[36px] items-center justify-center rounded-md border border-teal-600/30 bg-teal-50 dark:bg-teal-950/40 px-2.5 text-xs font-bold tabular-nums text-teal-800 dark:text-teal-300">1</span>
          <button type="button" data-cfs-next class="btn-secondary min-h-[32px] px-3 text-xs disabled:opacity-40 disabled:cursor-not-allowed">${esc(t("next"))}</button>
        </div>
      </div>
    </div>
  `;

  const searchInput = ledHost.querySelector<HTMLInputElement>("[data-cfs-search]")!;
  const pageSizeSel = ledHost.querySelector<HTMLSelectElement>("[data-cfs-pagesize]")!;
  const printBtn = ledHost.querySelector<HTMLButtonElement>("[data-cfs-print]")!;
  const excelBtn = ledHost.querySelector<HTMLButtonElement>("[data-cfs-excel]")!;
  const pdfBtn = ledHost.querySelector<HTMLButtonElement>("[data-cfs-pdf]")!;
  const bodyEl = ledHost.querySelector<HTMLElement>("[data-cfs-body]")!;
  const infoEl = ledHost.querySelector<HTMLElement>("[data-cfs-info]")!;
  const pageBadgeEl = ledHost.querySelector<HTMLElement>("[data-cfs-page-badge]")!;
  const prevBtn = ledHost.querySelector<HTMLButtonElement>("[data-cfs-prev]")!;
  const nextBtn = ledHost.querySelector<HTMLButtonElement>("[data-cfs-next]")!;

  function buildRenderOptions(): FlatStatementRenderOptions {
    return {
      lang: getLang(),
      labels: {
        rowType: t("rowTypeCol"),
        docDate: t("docDate"),
        docNumber: t("docNumber"),
        description: t("description"),
        product: t("product"),
        unit: t("unit"),
        quantity: t("quantity"),
        unitPrice: t("unitPrice"),
        discount: t("discount"),
        tax: t("tax"),
        lineTotal: t("lineTotalCol"),
        docTotal: t("docTotalCol"),
        debit: t("debitCol"),
        credit: t("creditCol"),
        receivableAfter: t("receivableAfterCol"),
        refundAfter: t("refundAfterCol"),
        reversal: t("reversal"),
        emptyPeriod: t("flatStatementEmptyPeriod"),
        openingBalance: t("openingBalance"),
        closingBalance: t("closingBalance"),
        groupDocInfo: t("groupDocInfo"),
        groupItemInfo: t("groupItemInfo"),
        groupFinancialInfo: t("groupFinancialInfo"),
        rowTypeOpening: t("rowTypeOpening"),
        rowTypeItem: t("rowTypeItem"),
        rowTypeDocTotal: t("rowTypeDocTotal"),
        rowTypeTransaction: t("rowTypeTransaction"),
        rowTypeClosing: t("rowTypeClosing"),
        authoritativeTotalLabel: t("authoritativeTotalLabel"),
        title: t("customerStatement"),
        customerLabel: t("customers"),
        periodLabel: t("docDate")
      },
      formatMoney: formatCurrencyPreview,
      formatQty: formatInventoryQuantity,
      escapeHtml: esc
    };
  }

  async function loadFlatStatement(): Promise<void> {
    bodyEl.innerHTML = `<div class="rounded-card border border-border bg-surface px-4 py-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
    prevBtn.disabled = true;
    nextBtn.disabled = true;

    try {
      const statement = await bridge.get<CustomerFlatStatementDto>(
        `api/v1/sales/customers/ledger/flat${toQueryString({
          pageNumber,
          pageSize,
          search: searchQuery || undefined,
          customerId: filterCustId ?? undefined,
          fromDate: filterFromDate || undefined,
          toDate: filterToDate || undefined
        })}`
      );
      lastStatement = statement;

      bodyEl.innerHTML = renderCustomerFlatStatementTableHtml(statement, buildRenderOptions());

      const totalDocs = statement.totalDocumentCount;
      const totalPages = Math.max(1, Math.ceil(totalDocs / Math.max(1, statement.pageSize)));
      infoEl.textContent = t("flatStatementDocsPagination", {
        total: totalDocs,
        page: statement.pageNumber,
        pages: totalPages
      });
      pageBadgeEl.textContent = String(statement.pageNumber);
      prevBtn.disabled = statement.pageNumber <= 1;
      nextBtn.disabled = statement.pageNumber >= totalPages;
    } catch (err) {
      lastStatement = null;
      infoEl.textContent = "";
      bodyEl.innerHTML = `<div class="rounded-card border border-danger/40 bg-danger-soft/40 px-4 py-6 text-center text-xs text-danger">${esc(formatApiError(err))}</div>`;
    }
  }

  searchInput.addEventListener("input", () => {
    if (searchTimer !== null) window.clearTimeout(searchTimer);
    searchTimer = window.setTimeout(() => {
      searchQuery = searchInput.value.trim();
      pageNumber = 1;
      void loadFlatStatement();
    }, 300);
  });

  pageSizeSel.addEventListener("change", () => {
    pageSize = Number(pageSizeSel.value) || 20;
    pageNumber = 1;
    void loadFlatStatement();
  });

  prevBtn.addEventListener("click", () => {
    if (pageNumber > 1) {
      pageNumber--;
      void loadFlatStatement();
    }
  });

  nextBtn.addEventListener("click", () => {
    pageNumber++;
    void loadFlatStatement();
  });

  printBtn.addEventListener("click", () => {
    if (!lastStatement) return;
    const selectedCustomer = filterCustId ? customers.find((c) => c.id === filterCustId) : null;
    const customerDisplay = selectedCustomer
      ? `${selectedCustomer.code} - ${localizedName(selectedCustomer.nameAr, selectedCustomer.nameEn)}`
      : t("allCustomers");
    const periodDisplay = `${filterFromDate || "-"} → ${filterToDate || "-"}`;
    const html = renderCustomerFlatStatementPrintHtml(lastStatement, customerDisplay, periodDisplay, buildRenderOptions());
    printHtml(html, t("customerStatement"));
  });

  excelBtn.addEventListener("click", async () => {
    try {
      await bridge.exportFile(
        `api/v1/sales/customers/ledger/export/excel${toQueryString({
          search: searchQuery || undefined,
          customerId: filterCustId ?? undefined,
          fromDate: filterFromDate || undefined,
          toDate: filterToDate || undefined,
          lang: getLang()
        })}`
      );
      showToast(t("exportedSuccess"));
    } catch (err) {
      showToast(formatApiError(err), "error");
    }
  });

  pdfBtn.addEventListener("click", async () => {
    try {
      await bridge.exportFile(
        `api/v1/sales/customers/ledger/export/pdf${toQueryString({
          search: searchQuery || undefined,
          customerId: filterCustId ?? undefined,
          fromDate: filterFromDate || undefined,
          toDate: filterToDate || undefined,
          lang: getLang()
        })}`
      );
      showToast(t("exportedSuccess"));
    } catch (err) {
      showToast(formatApiError(err), "error");
    }
  });

  custSel.addEventListener("change", () => {
    filterCustId = custSel.value ? Number(custSel.value) : null;
    pageNumber = 1;
    void refreshSummary();
    void loadFlatStatement();
  });
  fromInput.addEventListener("change", () => {
    filterFromDate = fromInput.value;
    pageNumber = 1;
    void refreshSummary();
    void loadFlatStatement();
  });
  toInput.addEventListener("change", () => {
    filterToDate = toInput.value;
    pageNumber = 1;
    void refreshSummary();
    void loadFlatStatement();
  });
  refreshBtn.addEventListener("click", () => {
    pageNumber = 1;
    void refreshSummary();
    void loadFlatStatement();
  });

  void refreshSummary();
  void loadFlatStatement();
}

async function renderCustomerPaymentsTab(host: HTMLElement): Promise<void> {
  const rowMap = new Map<number, FinancialVoucherDto>();
  const runtime = getRuntimeSettings();
  const today = toLocalIsoDate();

  let customers: CustomerDto[] = [];
  try {
    customers = await fetchLookupCustomers();
  } catch {
    customers = [];
  }

  const customerOpts = customers
    .map((c) => `<option value="${c.id}">${esc(localizedName(c.nameAr, c.nameEn))}</option>`)
    .join("");

  let bankAccounts: BankAccountDto[] = [];
  try {
    const bRes = await bridge.get<PagedResult<BankAccountDto>>("api/v1/financial/bank-accounts?pageSize=100&isActive=true");
    bankAccounts = bRes.items || [];
  } catch {
    bankAccounts = [];
  }

  let filterCustomer = "";
  let filterFromDate = runtime.financialYearStartDate || "";
  let filterToDate = runtime.financialYearEndDate || "";
  let filterMethod = "";
  let filterAccount = "";
  let filterRef = "";
  let filterSource = "";

  host.innerHTML = `
    <div class="space-y-4">
      <!-- KPI Total Summary Card -->
      <div class="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3">
        <div class="rounded-xl border border-border bg-surface p-4 shadow-xs">
          <div class="text-xs font-medium text-ink-muted">${esc(t("customerPayments"))} - ${esc(t("totalCount"))}</div>
          <div data-cp-kpi-count class="mt-1 text-2xl font-bold text-ink">-</div>
        </div>
        <div class="rounded-xl border border-border bg-surface p-4 shadow-xs">
          <div class="text-xs font-medium text-ink-muted">${esc(t("totalFilteredAmount"))}</div>
          <div data-cp-kpi-total class="mt-1 text-2xl font-bold text-teal-700">-</div>
        </div>
      </div>

      <!-- Data Table Host -->
      <div data-cp-table-host></div>
    </div>
  `;

  const kpiCountEl = host.querySelector<HTMLElement>("[data-cp-kpi-count]");
  const kpiTotalEl = host.querySelector<HTMLElement>("[data-cp-kpi-total]");
  const tableHost = host.querySelector<HTMLElement>("[data-cp-table-host]")!;

  async function updateKpiSummary(currentSearch?: string): Promise<void> {
    try {
      const summary = await bridge.get<FinancialVoucherSummaryDto>(
        `api/v1/financial/vouchers/summary${toQueryString({
          voucherType: 1, // CustomerCollection
          customerId: filterCustomer,
          fromDate: filterFromDate,
          toDate: filterToDate,
          paymentMethod: filterMethod,
          accountType: filterAccount,
          referenceNumber: filterRef,
          paymentSourceType: filterSource || undefined,
          search: currentSearch
        })}`
      );
      if (kpiCountEl) kpiCountEl.textContent = String(summary.totalCount);
      if (kpiTotalEl) kpiTotalEl.textContent = formatCurrencyPreview(summary.totalAmount);
    } catch {
      // Fallback
    }
  }

  const extraFiltersHtml = `
    <select data-cp-source class="input-field w-auto min-w-[140px]">
      <option value="">${esc(t("allPaymentSources"))}</option>
      <option value="CASH_INVOICE">${esc(t("cashInvoicePayment"))}</option>
      <option value="PARTIAL_INVOICE">${esc(t("partialInvoicePayment"))}</option>
      <option value="COLLECTION_VOUCHER">${esc(t("collectionVoucherPayment"))}</option>
    </select>
    <select data-cp-cust class="input-field w-auto min-w-[150px]">
      <option value="">${esc(t("allCustomers"))}</option>
      ${customerOpts}
    </select>
    <div class="flex items-center gap-1 text-xs">
      <span class="text-ink-muted">${esc(t("fromDate"))}</span>
      <input type="date" data-cp-from value="${esc(filterFromDate)}" class="input-field w-auto" />
    </div>
    <div class="flex items-center gap-1 text-xs">
      <span class="text-ink-muted">${esc(t("toDate"))}</span>
      <input type="date" data-cp-to value="${esc(filterToDate)}" class="input-field w-auto" />
    </div>
    <select data-cp-method class="input-field w-auto min-w-[130px]">
      <option value="">${esc(t("paymentMethod"))}</option>
      <option value="1">${esc(t("methodCash"))}</option>
      <option value="2">${esc(t("methodBankTransfer"))}</option>
      <option value="3">${esc(t("methodCheque"))}</option>
      <option value="4">${esc(t("methodCard"))}</option>
    </select>
    <select data-cp-account class="input-field w-auto min-w-[140px]">
      <option value="">${esc(t("paymentAccount"))}</option>
      <option value="1">${esc(t("mainCashTreasury"))}</option>
      <option value="2">${esc(t("bankAccount"))}</option>
    </select>
  `;

  function paymentMethodName(m: number): string {
    if (m === 1) return t("methodCash");
    if (m === 2) return t("methodBankTransfer");
    if (m === 3) return t("methodCheque");
    if (m === 4) return t("methodCard");
    return "-";
  }

  function openCustomerPaymentModal(onSaved: () => void): void {
    const custOptions = customers.map((c) => `<option value="${c.id}">${esc(localizedName(c.nameAr, c.nameEn))}</option>`).join("");
    const bankOptions = bankAccounts.map((b) => `<option value="${b.id}">${esc(localizedName(b.bankNameAr, b.bankNameEn))} (${esc(b.accountNumber)})</option>`).join("");

    openModal({
      title: `${t("addNew")} - ${t("customerPayments")}`,
      maxWidthClass: "max-w-2xl",
      bodyHtml: `
        <form data-cp-form class="space-y-4">
          <div class="grid grid-cols-1 gap-3 sm:grid-cols-3">
            <div>
              <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("docDate"))} *</label>
              <input type="date" name="voucherDate" required class="input-field text-sm" value="${today}" />
            </div>
            <div>
              <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("paymentMethod"))} *</label>
              <select name="paymentMethod" class="input-field text-sm">
                <option value="1">${esc(t("methodCash"))}</option>
                <option value="2">${esc(t("methodBankTransfer"))}</option>
                <option value="3">${esc(t("methodCheque"))}</option>
                <option value="4">${esc(t("methodCard"))}</option>
              </select>
            </div>
            <div>
              <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("paymentAccount"))} *</label>
              <select name="accountType" data-cp-acc-type class="input-field text-sm">
                <option value="1">${esc(t("mainCashTreasury"))}</option>
                <option value="2">${esc(t("bankAccount"))}</option>
              </select>
            </div>
          </div>

          <div class="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div data-cp-bank-wrap class="hidden">
              <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("bankAccount"))} *</label>
              <select name="bankAccountId" class="input-field text-sm">${bankOptions}</select>
            </div>
            <div>
              <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("paymentReference"))}</label>
              <input name="referenceNumber" class="input-field text-sm" placeholder="REF-..." />
            </div>
          </div>

          <div class="space-y-2">
            <div>
              <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("customers"))} *</label>
              <select name="customerId" data-cp-cust-sel class="input-field text-sm" required>
                <option value="">${esc(t("allCustomers"))}</option>
                ${custOptions}
              </select>
            </div>
            <div data-cp-credit-info class="hidden rounded-lg border border-border/80 bg-surface-raised/40 p-2.5 text-xs transition-all"></div>
          </div>

          <div class="space-y-2">
            <div>
              <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("selectSalesInvoice"))}</label>
              <select name="salesInvoiceId" data-cp-inv-sel class="input-field text-sm">
                <option value="">${esc(t("onAccountPayment"))}</option>
              </select>
            </div>
            <div data-cp-inv-info class="hidden rounded-lg border border-teal-200 dark:border-teal-800/60 bg-teal-50/60 dark:bg-teal-950/30 p-2.5 text-xs text-teal-900 dark:text-teal-200 space-y-1"></div>
          </div>

          <div>
            <div class="mb-1 flex items-center justify-between">
              <label class="block text-xs font-medium text-ink-secondary">${esc(t("amount"))} *</label>
              <button type="button" data-cp-use-remaining class="hidden text-[11px] font-semibold text-primary hover:underline">
                ${esc(t("autoFillRemaining"))}
              </button>
            </div>
            <input type="number" name="amount" step="0.01" min="0.01" required class="input-field text-sm font-semibold" />
            <div data-cp-amt-warn class="hidden mt-1 text-[11px] font-medium text-amber-600 dark:text-amber-400">
              ${esc(t("paymentExceedsRemaining"))}
            </div>
          </div>

          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("description"))} *</label>
            <input name="description" required class="input-field text-sm" value="${esc(t("voucherCustomerCollection"))}" />
          </div>

          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("notes"))}</label>
            <textarea name="notes" rows="2" class="input-field text-sm"></textarea>
          </div>

          <div class="flex flex-wrap items-center justify-end gap-2 border-t border-border pt-3">
            <button type="button" data-cp-btn-cancel class="btn-secondary text-sm">${esc(t("cancel"))}</button>
            <button type="button" data-cp-btn-draft class="rounded-control border border-border bg-surface px-4 py-2 text-sm font-medium text-ink hover:bg-surface-raised transition-colors">${esc(t("saveDraft"))}</button>
            <button type="button" data-cp-btn-approve class="btn-primary text-sm flex items-center justify-center gap-1.5 font-medium shadow-xs">
              <svg class="h-4 w-4" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                <path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M5 13l4 4L19 7" />
              </svg>
              <span>${esc(t("saveAndApprove"))}</span>
            </button>
          </div>
        </form>
      `,
      onMount: (modalEl: HTMLElement, close: () => void) => {
        let invoicesCache: SalesInvoiceDto[] = [];
        let isSubmitting = false;

        const form = modalEl.querySelector<HTMLFormElement>("[data-cp-form]")!;
        const custSel = modalEl.querySelector<HTMLSelectElement>("[data-cp-cust-sel]")!;
        const creditInfoEl = modalEl.querySelector<HTMLElement>("[data-cp-credit-info]")!;
        const invSel = modalEl.querySelector<HTMLSelectElement>("[data-cp-inv-sel]")!;
        const invInfoEl = modalEl.querySelector<HTMLElement>("[data-cp-inv-info]")!;
        const accTypeSel = modalEl.querySelector<HTMLSelectElement>("[data-cp-acc-type]")!;
        const bankWrap = modalEl.querySelector<HTMLElement>("[data-cp-bank-wrap]")!;
        const amountInput = modalEl.querySelector<HTMLInputElement>('input[name="amount"]')!;
        const useRemainingBtn = modalEl.querySelector<HTMLButtonElement>("[data-cp-use-remaining]")!;
        const amtWarnEl = modalEl.querySelector<HTMLElement>("[data-cp-amt-warn]")!;
        const descInput = modalEl.querySelector<HTMLInputElement>('input[name="description"]')!;
        const cancelBtn = modalEl.querySelector<HTMLButtonElement>("[data-cp-btn-cancel]");
        const draftBtn = modalEl.querySelector<HTMLButtonElement>("[data-cp-btn-draft]")!;
        const approveBtn = modalEl.querySelector<HTMLButtonElement>("[data-cp-btn-approve]")!;

        cancelBtn?.addEventListener("click", close);

        accTypeSel.addEventListener("change", () => {
          if (accTypeSel.value === "2") {
            bankWrap.classList.remove("hidden");
          } else {
            bankWrap.classList.add("hidden");
          }
        });

        function checkAmountWarning(inv: SalesInvoiceDto | undefined): void {
          const enteredAmt = Number(amountInput.value || 0);
          if (inv && enteredAmt > inv.remainingAmount) {
            amtWarnEl.classList.remove("hidden");
          } else {
            amtWarnEl.classList.add("hidden");
          }
        }

        custSel.addEventListener("change", async () => {
          const cId = Number(custSel.value || 0);
          invSel.innerHTML = `<option value="">${esc(t("onAccountPayment"))}</option>`;
          invoicesCache = [];
          invInfoEl.classList.add("hidden");
          invInfoEl.innerHTML = "";
          useRemainingBtn.classList.add("hidden");
          amtWarnEl.classList.add("hidden");

          if (!cId) {
            creditInfoEl.classList.add("hidden");
            creditInfoEl.innerHTML = "";
            descInput.value = t("voucherCustomerCollection");
            return;
          }

          try {
            creditInfoEl.classList.remove("hidden");
            creditInfoEl.innerHTML = `<span class="text-ink-muted text-xs">${esc(t("loading"))}</span>`;
            const st = await bridge.get<CustomerCreditStatusDto>(`api/v1/sales/customers/${cId}/credit-status`);
            const debtClass = st.receivableBalance > 0 ? "text-rose-600 dark:text-rose-400 font-bold" : "text-emerald-600 dark:text-emerald-400 font-semibold";
            const creditLimitText = st.hasUnlimitedCredit
              ? `<span class="text-emerald-600 dark:text-emerald-400 font-semibold">${esc(t("unlimitedCredit"))}</span>`
              : `<span class="${(st.remainingAvailableCredit ?? 0) <= 0 ? "text-rose-600" : "text-teal-700 dark:text-teal-300"} font-semibold">${esc(formatCurrencyPreview(st.remainingAvailableCredit ?? 0))}</span> / <span class="text-ink-muted">${esc(formatCurrencyPreview(st.creditLimit))}</span>`;

            creditInfoEl.innerHTML = `
              <div class="flex flex-wrap items-center justify-between gap-3">
                <div class="flex items-center gap-1.5">
                  <span class="text-ink-secondary">${esc(t("customerCurrentDebt"))}:</span>
                  <span class="${debtClass}">${esc(formatCurrencyPreview(st.receivableBalance))}</span>
                </div>
                <div class="flex items-center gap-1.5">
                  <span class="text-ink-secondary">${esc(t("availableCredit"))}:</span>
                  <span>${creditLimitText}</span>
                </div>
                ${st.refundPayableBalance > 0 ? `
                <div class="flex items-center gap-1.5">
                  <span class="text-ink-secondary">${esc(t("refundPayable"))}:</span>
                  <span class="text-amber-600 font-semibold">${esc(formatCurrencyPreview(st.refundPayableBalance))}</span>
                </div>` : ""}
              </div>
            `;
          } catch {
            creditInfoEl.classList.add("hidden");
          }

          try {
            const invoices = await bridge.get<PagedResult<SalesInvoiceDto>>(
              `api/v1/sales/invoices${toQueryString({ customerId: cId, status: 2, openRemainingOnly: true, pageSize: 100 })}`
            );
            invoicesCache = invoices.items || [];
            for (const inv of invoicesCache) {
              const opt = document.createElement("option");
              opt.value = String(inv.id);
              opt.textContent = `${inv.invoiceNumber} (${esc(t("grandTotal"))}: ${formatCurrencyPreview(inv.grandTotal)} | ${esc(t("remainingAmount"))}: ${formatCurrencyPreview(inv.remainingAmount)})`;
              invSel.appendChild(opt);
            }
          } catch {
            // Keep default on-account option
          }
        });

        invSel.addEventListener("change", () => {
          const invId = Number(invSel.value || 0);
          const inv = invoicesCache.find((i) => i.id === invId);

          if (inv) {
            invInfoEl.classList.remove("hidden");
            invInfoEl.innerHTML = `
              <div class="flex flex-wrap items-center justify-between gap-2 border-b border-teal-200/50 dark:border-teal-800/50 pb-1.5">
                <span class="font-semibold text-teal-800 dark:text-teal-300">${esc(inv.invoiceNumber)}</span>
                <span class="text-ink-muted text-[11px]">${esc(inv.invoiceDate.slice(0, 10))}</span>
              </div>
              <div class="grid grid-cols-3 gap-2 pt-1 text-center">
                <div>
                  <div class="text-[11px] text-ink-muted">${esc(t("grandTotal"))}</div>
                  <div class="font-semibold text-ink">${esc(formatCurrencyPreview(inv.grandTotal))}</div>
                </div>
                <div>
                  <div class="text-[11px] text-ink-muted">${esc(t("totalPaid"))}</div>
                  <div class="font-semibold text-teal-700 dark:text-teal-400">${esc(formatCurrencyPreview(inv.paidAmount))}</div>
                </div>
                <div>
                  <div class="text-[11px] text-ink-muted">${esc(t("remainingAmount"))}</div>
                  <div class="font-bold text-rose-600 dark:text-rose-400">${esc(formatCurrencyPreview(inv.remainingAmount))}</div>
                </div>
              </div>
            `;

            useRemainingBtn.classList.remove("hidden");
            amountInput.value = inv.remainingAmount.toFixed(2);

            const isAr = getLang() === "ar";
            descInput.value = isAr
              ? `تحصيل دفعة للفاتورة ${inv.invoiceNumber}`
              : `Payment collection for invoice ${inv.invoiceNumber}`;
          } else {
            invInfoEl.classList.add("hidden");
            invInfoEl.innerHTML = "";
            useRemainingBtn.classList.add("hidden");
            descInput.value = t("voucherCustomerCollection");
          }

          checkAmountWarning(inv);
        });

        useRemainingBtn.addEventListener("click", () => {
          const invId = Number(invSel.value || 0);
          const inv = invoicesCache.find((i) => i.id === invId);
          if (inv) {
            amountInput.value = inv.remainingAmount.toFixed(2);
            checkAmountWarning(inv);
          }
        });

        amountInput.addEventListener("input", () => {
          const invId = Number(invSel.value || 0);
          const inv = invoicesCache.find((i) => i.id === invId);
          checkAmountWarning(inv);
        });

        async function submitPayment(shouldApprove: boolean): Promise<void> {
          if (isSubmitting) return;

          const fd = new FormData(form);
          const cId = Number(fd.get("customerId"));
          const amount = Number(fd.get("amount"));

          if (!cId) {
            showToast(getLang() === "ar" ? "يرجى اختيار العميل" : "Please select customer", "error");
            return;
          }
          if (!amount || amount <= 0) {
            showToast(getLang() === "ar" ? "يرجى إدخال مبلغ صحيح أكبر من الصفر" : "Please enter a valid amount greater than zero", "error");
            return;
          }

          const accType = Number(fd.get("accountType")) as PaymentAccountType;
          const bankAccountId = accType === 2 ? Number(fd.get("bankAccountId") || 0) || null : null;
          if (accType === 2 && !bankAccountId) {
            showToast(getLang() === "ar" ? "يرجى اختيار الحساب البنكي" : "Please select bank account", "error");
            return;
          }

          const activeBtn = shouldApprove ? approveBtn : draftBtn;
          const originalBtnHtml = activeBtn.innerHTML;

          try {
            isSubmitting = true;
            approveBtn.disabled = true;
            draftBtn.disabled = true;
            activeBtn.innerHTML = `<span class="inline-flex items-center gap-1.5"><svg class="h-4 w-4 animate-spin text-current" viewBox="0 0 24 24" fill="none"><circle class="opacity-25" cx="12" cy="12" r="10" stroke="currentColor" stroke-width="4"></circle><path class="opacity-75" fill="currentColor" d="M4 12a8 8 0 018-8v8H4z"></path></svg>${esc(t("saving"))}</span>`;

            const payload = {
              voucherType: 1, // CustomerCollection
              voucherNumber: null,
              voucherDate: String(fd.get("voucherDate") || today),
              amount,
              paymentMethod: Number(fd.get("paymentMethod")) as PaymentMethod,
              accountType: accType,
              bankAccountId,
              customerId: cId,
              salesInvoiceId: fd.get("salesInvoiceId") ? Number(fd.get("salesInvoiceId")) : null,
              referenceNumber: String(fd.get("referenceNumber") || "").trim() || null,
              description: String(fd.get("description") || "").trim() || t("voucherCustomerCollection"),
              notes: String(fd.get("notes") || "").trim() || null
            };

            const created = await bridge.post<FinancialVoucherDto>("api/v1/financial/vouchers", payload);

            if (shouldApprove) {
              await bridge.post(`api/v1/financial/vouchers/${created.id}/approve`, { rowVersion: created.rowVersion });
              showToast(t("paymentRegisteredAndApproved"));
            } else {
              showToast(t("savedSuccess"));
            }

            if (filterSource && filterSource !== "COLLECTION_VOUCHER") {
              filterSource = "";
              const sourceSel = tableHost.querySelector<HTMLSelectElement>("[data-cp-source]");
              if (sourceSel) sourceSel.value = "";
            }

            close();
            onSaved();
          } catch (err) {
            showToast(formatApiError(err), "error");
            approveBtn.disabled = false;
            draftBtn.disabled = false;
            activeBtn.innerHTML = originalBtnHtml;
            isSubmitting = false;
          }
        }

        draftBtn.addEventListener("click", () => void submitPayment(false));
        approveBtn.addEventListener("click", () => void submitPayment(true));
        form.addEventListener("submit", (e: Event) => {
          e.preventDefault();
          void submitPayment(true);
        });
      }
    });
  }

  const { reload } = createDataTable<FinancialVoucherDto>({
    container: tableHost,
    extraFiltersHtml,
    columns: [
      { key: "num", label: t("voucherNumber"), render: (r) => `<span class="font-mono text-xs font-semibold">${esc(r.voucherNumber)}</span>` },
      { key: "date", label: t("docDate"), render: (r) => esc(r.voucherDate.slice(0, 10)) },
      { key: "cust", label: t("customers"), render: (r) => esc(localizedName(r.customerNameAr || "", r.customerNameEn || "")) },
      {
        key: "source",
        label: t("paymentSourceType"),
        render: (r) => {
          const isAr = getLang() === "ar";
          const label = isAr ? (r.paymentSourceTypeAr || t("collectionVoucherPayment")) : (r.paymentSourceTypeEn || t("collectionVoucherPayment"));
          let badgeClass = "bg-primary-soft text-primary";
          if (r.paymentSourceType === "CASH_INVOICE") {
            badgeClass = "bg-emerald-50 text-emerald-700 dark:bg-emerald-950/40 dark:text-emerald-300";
          } else if (r.paymentSourceType === "PARTIAL_INVOICE") {
            badgeClass = "bg-amber-50 text-amber-700 dark:bg-amber-950/40 dark:text-amber-300";
          } else {
            badgeClass = "bg-blue-50 text-blue-700 dark:bg-blue-950/40 dark:text-blue-300";
          }
          return `<span class="inline-flex items-center rounded px-2 py-0.5 text-xs font-medium ${badgeClass}">${esc(label)}</span>`;
        }
      },
      { key: "amt", label: t("paidAmount"), render: (r) => `<span class="font-semibold text-teal-700">${esc(formatCurrencyPreview(r.amount))}</span>` },
      {
        key: "meth",
        label: t("paymentMethod"),
        render: (r) => esc(paymentMethodName(r.paymentMethod))
      },
      {
        key: "acc",
        label: t("paymentAccount"),
        render: (r) => esc((r.accountType === 2 ? localizedName(r.bankAccountNameAr || "", r.bankAccountNameEn || "") : t("mainCashTreasury")) || "-")
      },
      { key: "ref", label: t("reference"), render: (r) => esc(r.salesInvoiceNumber ? `${t("salesInvoices")}: ${r.salesInvoiceNumber}` : (r.referenceNumber || t("onAccountPayment"))) },
      { key: "notes", label: t("notes"), render: (r) => esc(r.notes || r.description || "-") },
      { key: "st", label: t("status"), render: (r) => docStatusBadge(r.status) },
      {
        key: "act",
        label: t("actions"),
        render: (r) => {
          rowMap.set(r.id, r);
          if (r.id < 0 || (r.paymentSourceType && r.paymentSourceType !== "COLLECTION_VOUCHER")) {
            return `<span class="text-xs text-ink-muted">${esc(t("autoGenerated"))}</span>`;
          }
          if (r.status === 1) {
            return `
              <div class="inline-flex flex-wrap gap-1.5">
                <button type="button" data-cp-approve="${r.id}" class="rounded-control border border-emerald-200 bg-success-soft px-2 py-1 text-xs font-medium text-success hover:bg-emerald-100">${esc(t("approve"))}</button>
                <button type="button" data-cp-del="${r.id}" class="rounded-control border border-red-200 bg-danger-soft px-2 py-1 text-xs text-danger hover:bg-red-100">${esc(t("delete"))}</button>
              </div>
            `;
          }
          if (r.status === 2) {
            return `<button type="button" data-cp-cancel="${r.id}" class="rounded-control border border-red-200 bg-danger-soft px-2 py-1 text-xs text-danger hover:bg-red-100">${esc(t("cancelDoc"))}</button>`;
          }
          return "";
        }
      }
    ],
    onAdd: () => openCustomerPaymentModal(() => {
      reload();
      syncHub.publishMultiple(["sales:changed", "financial:changed", "dashboard:changed"]);
    }),
    fetchPage: async (p) => {
      rowMap.clear();
      void updateKpiSummary(p.search);
      return bridge.get<PagedResult<FinancialVoucherDto>>(
        `api/v1/financial/vouchers${toQueryString({
          pageNumber: p.pageNumber,
          pageSize: p.pageSize,
          search: p.search,
          sortBy: p.sortBy,
          sortDescending: p.sortDescending,
          voucherType: 1, // CustomerCollection
          customerId: filterCustomer,
          fromDate: filterFromDate,
          toDate: filterToDate,
          paymentMethod: filterMethod,
          accountType: filterAccount,
          referenceNumber: filterRef,
          paymentSourceType: filterSource || undefined
        })}`
      );
    },
    onExportExcel: async (search) => {
      await bridge.exportFile(
        `api/v1/financial/vouchers/export/excel${toQueryString({
          search,
          voucherType: 1,
          customerId: filterCustomer,
          fromDate: filterFromDate,
          toDate: filterToDate,
          paymentMethod: filterMethod,
          accountType: filterAccount,
          referenceNumber: filterRef,
          paymentSourceType: filterSource || undefined,
          lang: getLang()
        })}`
      );
      showToast(t("exportedSuccess"));
    },
    onExportPdf: async (search) => {
      await bridge.exportFile(
        `api/v1/financial/vouchers/export/pdf${toQueryString({
          search,
          voucherType: 1,
          customerId: filterCustomer,
          fromDate: filterFromDate,
          toDate: filterToDate,
          paymentMethod: filterMethod,
          accountType: filterAccount,
          referenceNumber: filterRef,
          paymentSourceType: filterSource || undefined,
          lang: getLang()
        })}`
      );
      showToast(t("exportedSuccess"));
    }
  });

  tableHost.querySelector<HTMLElement>("[data-active-filter]")?.classList.add("hidden");

  tableHost.querySelector<HTMLSelectElement>("[data-cp-source]")?.addEventListener("change", (e) => {
    filterSource = (e.target as HTMLSelectElement).value;
    reload();
  });
  tableHost.querySelector<HTMLSelectElement>("[data-cp-cust]")?.addEventListener("change", (e) => {
    filterCustomer = (e.target as HTMLSelectElement).value;
    reload();
  });
  tableHost.querySelector<HTMLInputElement>("[data-cp-from]")?.addEventListener("change", (e) => {
    filterFromDate = (e.target as HTMLInputElement).value;
    reload();
  });
  tableHost.querySelector<HTMLInputElement>("[data-cp-to]")?.addEventListener("change", (e) => {
    filterToDate = (e.target as HTMLInputElement).value;
    reload();
  });
  tableHost.querySelector<HTMLSelectElement>("[data-cp-method]")?.addEventListener("change", (e) => {
    filterMethod = (e.target as HTMLSelectElement).value;
    reload();
  });
  tableHost.querySelector<HTMLSelectElement>("[data-cp-account]")?.addEventListener("change", (e) => {
    filterAccount = (e.target as HTMLSelectElement).value;
    reload();
  });

  tableHost.addEventListener("click", async (ev) => {
    const target = ev.target as HTMLElement;
    const approveId = target.closest<HTMLElement>("[data-cp-approve]")?.dataset.cpApprove;
    const cancelId = target.closest<HTMLElement>("[data-cp-cancel]")?.dataset.cpCancel;
    const delId = target.closest<HTMLElement>("[data-cp-del]")?.dataset.cpDel;

    try {
      if (approveId) {
        const item = rowMap.get(Number(approveId));
        if (!item) return;
        await bridge.post(`api/v1/financial/vouchers/${item.id}/approve`, { rowVersion: item.rowVersion });
        showToast(t("approvedSuccess"));
        reload();
        syncHub.publishMultiple(["sales:changed", "financial:changed", "dashboard:changed"]);
      } else if (cancelId) {
        const item = rowMap.get(Number(cancelId));
        if (!item) return;
        await bridge.post(`api/v1/financial/vouchers/${item.id}/cancel`, { rowVersion: item.rowVersion, reason: "Cancelled by user" });
        showToast(t("cancelledSuccess"));
        reload();
        syncHub.publishMultiple(["sales:changed", "financial:changed", "dashboard:changed"]);
      } else if (delId) {
        confirmDelete(async () => {
          await bridge.delete(`api/v1/financial/vouchers/${delId}`);
          showToast(t("deletedSuccess"));
          reload();
          syncHub.publishMultiple(["sales:changed", "financial:changed", "dashboard:changed"]);
        });
      }
    } catch (err) {
      showToast(formatApiError(err), "error");
    }
  });

  syncHub.subscribe(["sales:changed", "financial:changed"], () => {
    reload();
  });
}

async function renderTargetsTab(host: HTMLElement): Promise<void> {
  host.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;

  let reps: SalesRepresentativeDto[] = [];
  let loadError: string | null = null;
  try {
    reps = await fetchAllPaged<SalesRepresentativeDto>("api/v1/sales-representatives?isActive=true");
  } catch (err) {
    reps = [];
    loadError = formatApiError(err);
  }

  const { financialYear } = getFinancialYearRange();
  const calendarYear = new Date().getFullYear();
  const years = Array.from(new Set([
    financialYear - 1,
    financialYear,
    financialYear + 1,
    financialYear + 2,
    calendarYear
  ])).sort((a, b) => a - b);

  let selectedRepId = reps.length > 0 ? reps[0].id : 0;
  let selectedYear = financialYear;
  let currentTarget: SalesRepresentativeTargetDto | null = null;
  let historyList: SalesRepresentativeTargetDto[] = [];

  const monthNamesEn = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
  const monthNamesAr = ["يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر"];
  const isRtl = getLang() === "ar";
  const monthNames = isRtl ? monthNamesAr : monthNamesEn;

  function renderView(): void {
    const hasReps = reps.length > 0 && selectedRepId > 0;
    host.innerHTML = `
      <div class="card p-5 space-y-6 bg-surface">
        <div class="flex flex-wrap items-center justify-between gap-4 border-b border-border pb-4">
          <div>
            <h2 class="text-base font-bold text-ink">${esc(t("salesTargetsTitle"))}</h2>
            <p class="text-xs text-ink-secondary mt-0.5">${esc(t("salesTargetsSubtitle"))}</p>
          </div>
          <div class="flex flex-wrap items-center gap-3">
            <div class="flex items-center gap-2 text-xs">
              <label class="font-medium text-ink-secondary">${esc(t("salesRepresentative"))}:</label>
              <select data-target-rep class="input-field py-1 text-xs min-w-[180px]" ${hasReps ? "" : "disabled"}>
                ${hasReps
                  ? reps.map(r => `<option value="${r.id}" ${r.id === selectedRepId ? "selected" : ""}>${esc(localizedName(r.nameAr, r.nameEn))} (${esc(r.code)})</option>`).join("")
                  : `<option value="0">${esc(t("empty"))}</option>`}
              </select>
            </div>
            <div class="flex items-center gap-2 text-xs">
              <label class="font-medium text-ink-secondary">${esc(t("financialYear"))}:</label>
              <select data-target-year class="input-field py-1 text-xs" ${hasReps ? "" : "disabled"}>
                ${years.map(y => `<option value="${y}" ${y === selectedYear ? "selected" : ""}>${y}</option>`).join("")}
              </select>
            </div>
          </div>
        </div>

        ${loadError ? `<div class="p-3 rounded-lg border border-danger/40 bg-danger/10 text-xs text-danger">${esc(loadError)}</div>` : ""}
        ${!loadError && !hasReps ? `<div class="p-4 text-center text-xs text-ink-muted border border-dashed border-border rounded-lg bg-surface-muted/20">${esc(t("empty"))}</div>` : ""}

        <div class="grid grid-cols-1 lg:grid-cols-3 gap-6">
          <div class="lg:col-span-2 space-y-4">
            <div class="flex items-center justify-between">
              <h3 class="text-sm font-semibold text-ink">${esc(t("monthlyTargets"))}</h3>
              <div class="text-xs">
                ${currentTarget
                  ? `<span class="badge-success">${esc(t("targetVersion"))} ${currentTarget.version} (${esc(t("approved"))})</span>`
                  : `<span class="badge-warning">${esc(t("noTargetDefined"))}</span>`}
              </div>
            </div>

            <div class="grid grid-cols-2 sm:grid-cols-3 md:grid-cols-4 gap-3">
              ${monthNames.map((mName, idx) => {
                const mNum = idx + 1;
                const mVal = currentTarget ? (currentTarget as any)[`month${mNum}Amount`] ?? 0 : 0;
                return `
                  <div class="flex flex-col gap-1 p-2.5 rounded-lg border border-border bg-surface-muted/30">
                    <span class="text-xs font-medium text-ink-secondary">${mNum}. ${esc(mName)}</span>
                    <input type="number" step="0.01" min="0" data-month="${mNum}" value="${mVal}" class="input-field py-1 text-xs font-semibold text-end" ${hasReps ? "" : "disabled"} />
                  </div>
                `;
              }).join("")}
            </div>

            <div class="flex flex-col gap-1.5 pt-2">
              <label class="text-xs font-medium text-ink-secondary">${esc(t("notesOptional"))}</label>
              <input type="text" data-target-notes value="${esc(currentTarget?.notes ?? "")}" class="input-field py-1.5 text-xs" ${hasReps ? "" : "disabled"} />
            </div>

            <div class="flex items-center justify-between pt-3 border-t border-border">
              <div class="text-xs font-medium text-ink">
                ${esc(t("annualTarget"))}: <span data-annual-total class="text-sm font-bold text-primary">${(currentTarget?.annualTargetAmount ?? 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}</span>
              </div>
              <button type="button" data-save-target-btn class="btn-primary py-1.5 px-4 text-xs font-semibold" ${hasReps ? "" : "disabled"}>${esc(t("saveTargetBtn"))}</button>
            </div>
          </div>

          <div class="space-y-3">
            <h3 class="text-sm font-semibold text-ink">${esc(t("targetHistoryTitle"))}</h3>
            ${historyList.length === 0
              ? `<div class="p-4 text-center text-xs text-ink-muted border border-border rounded-lg">${esc(t("empty"))}</div>`
              : `
                <div class="space-y-2 max-h-[420px] overflow-y-auto">
                  ${historyList.map(h => `
                    <div class="p-3 rounded-lg border ${h.isCurrent ? "border-primary/40 bg-primary/5" : "border-border bg-surface-muted/20"} space-y-1 text-xs">
                      <div class="flex items-center justify-between">
                        <span class="font-bold text-ink">${esc(t("targetVersion"))} ${h.version}</span>
                        ${h.isCurrent ? `<span class="badge-success">${esc(t("approved"))}</span>` : `<span class="badge-warning">${esc(t("supersededAt"))}</span>`}
                      </div>
                      <div class="text-ink-secondary flex justify-between">
                        <span>${esc(t("annualTarget"))}:</span>
                        <span class="font-semibold text-ink">${h.annualTargetAmount.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}</span>
                      </div>
                      <div class="text-[11px] text-ink-muted">
                        ${esc(t("createdBy"))}: ${esc(h.createdBy)} (${new Date(h.createdAtUtc).toLocaleDateString()})
                      </div>
                      ${h.supersededAtUtc ? `
                        <div class="text-[11px] text-ink-muted">
                          ${esc(t("supersededBy"))}: ${esc(h.supersededBy ?? "-")} (${new Date(h.supersededAtUtc).toLocaleDateString()})
                        </div>
                      ` : ""}
                      ${h.notes ? `<div class="text-[11px] text-ink-secondary italic pt-0.5">"${esc(h.notes)}"</div>` : ""}
                    </div>
                  `).join("")}
                </div>
              `}
          </div>
        </div>
      </div>
    `;

    const repSelect = host.querySelector<HTMLSelectElement>("[data-target-rep]");
    const yearSelect = host.querySelector<HTMLSelectElement>("[data-target-year]");
    const saveBtn = host.querySelector<HTMLButtonElement>("[data-save-target-btn]");
    const annualSpan = host.querySelector<HTMLElement>("[data-annual-total]");
    const monthInputs = host.querySelectorAll<HTMLInputElement>("[data-month]");

    function recalcAnnual(): void {
      let sum = 0;
      monthInputs.forEach(inp => {
        sum += Number(inp.value || 0);
      });
      if (annualSpan) annualSpan.textContent = sum.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    monthInputs.forEach(inp => {
      inp.addEventListener("input", recalcAnnual);
    });

    repSelect?.addEventListener("change", () => {
      selectedRepId = Number(repSelect.value);
      void loadTargetData();
    });

    yearSelect?.addEventListener("change", () => {
      selectedYear = Number(yearSelect.value);
      void loadTargetData();
    });

    saveBtn?.addEventListener("click", async () => {
      if (!selectedRepId) {
        showToast("Please select a sales representative", "error");
        return;
      }
      const req: SetSalesRepresentativeTargetRequest = {
        salesRepresentativeId: selectedRepId,
        financialYear: selectedYear,
        month1Amount: Number(host.querySelector<HTMLInputElement>("[data-month='1']")?.value || 0),
        month2Amount: Number(host.querySelector<HTMLInputElement>("[data-month='2']")?.value || 0),
        month3Amount: Number(host.querySelector<HTMLInputElement>("[data-month='3']")?.value || 0),
        month4Amount: Number(host.querySelector<HTMLInputElement>("[data-month='4']")?.value || 0),
        month5Amount: Number(host.querySelector<HTMLInputElement>("[data-month='5']")?.value || 0),
        month6Amount: Number(host.querySelector<HTMLInputElement>("[data-month='6']")?.value || 0),
        month7Amount: Number(host.querySelector<HTMLInputElement>("[data-month='7']")?.value || 0),
        month8Amount: Number(host.querySelector<HTMLInputElement>("[data-month='8']")?.value || 0),
        month9Amount: Number(host.querySelector<HTMLInputElement>("[data-month='9']")?.value || 0),
        month10Amount: Number(host.querySelector<HTMLInputElement>("[data-month='10']")?.value || 0),
        month11Amount: Number(host.querySelector<HTMLInputElement>("[data-month='11']")?.value || 0),
        month12Amount: Number(host.querySelector<HTMLInputElement>("[data-month='12']")?.value || 0),
        notes: host.querySelector<HTMLInputElement>("[data-target-notes]")?.value || undefined
      };

      try {
        await bridge.post("api/v1/sales-targets", req);
        showToast(t("targetSavedSuccess"));
        await loadTargetData();
      } catch (err) {
        showToast(formatApiError(err), "error");
      }
    });
  }

  async function loadTargetData(): Promise<void> {
    if (!selectedRepId) {
      currentTarget = null;
      historyList = [];
      renderView();
      return;
    }
    try {
      const [targetRes, histRes] = await Promise.all([
        bridge.get<SalesRepresentativeTargetDto>(`api/v1/sales-targets/representative/${selectedRepId}/year/${selectedYear}`).catch(() => null),
        bridge.get<SalesRepresentativeTargetDto[]>(`api/v1/sales-targets/representative/${selectedRepId}/year/${selectedYear}/history`).catch(() => [])
      ]);
      currentTarget = targetRes;
      historyList = Array.isArray(histRes) ? histRes : [];
    } catch {
      currentTarget = null;
      historyList = [];
    }
    renderView();
  }

  await loadTargetData();
}

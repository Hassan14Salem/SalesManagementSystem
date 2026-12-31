import { bridge, formatApiError, toQueryString } from "../bridge/apiClient";
import { bindAllIntegerQuantityInputs, confirmDelete, createDataTable, esc, openModal, printHtml, showToast } from "../components/ui";
import { renderDocumentPrintHtml } from "../components/documentTemplates";
import { getLang, localizedName, t } from "../i18n/translations";
import { formatCurrencyPreview, getRuntimeSettings, toLocalIsoDate } from "../state/runtimeSettings";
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
  CustomerFlatStatementDto,
  DocumentStatus,
  PagedResult,
  PaymentAccountType,
  PaymentMethod,
  ProductBatchDto,
  ProductDetailDto,
  ProductDto,
  PurchaseExpenseType,
  PurchaseInvoiceDetailDto,
  PurchaseInvoiceDto,
  PurchaseInvoiceFinancialSummaryDto,
  PurchasePaymentType,
  PurchaseReturnDetailDto,
  PurchaseReturnDto,
  StockStatus,
  SupplierBalanceDto,
  SupplierDto,
  SupplierFlatStatementDto,
  SupplierPaymentDto,
  WarehouseDto
} from "../types";

type PurchasingTab = "invoices" | "returns" | "payments" | "balances";

interface EditableInvoiceLine {
  productId: number;
  productBatchId: number | null;
  unitId: number;
  quantity: number;
  unitPrice: number;
  discountAmount: number;
  notes: string;
}

interface EditableInvoiceExpense {
  expenseType: PurchaseExpenseType;
  description: string;
  amount: number;
  includeInInventoryCost: boolean;
}

function docStatusBadge(status: DocumentStatus): string {
  if (status === 1)
    return `<span class="inline-flex rounded-full bg-surface-muted px-2.5 py-0.5 text-xs font-medium text-ink-secondary">${esc(t("draft"))}</span>`;
  if (status === 2)
    return `<span class="inline-flex rounded-full bg-success-soft px-2.5 py-0.5 text-xs font-medium text-success">${esc(t("approved"))}</span>`;
  return `<span class="inline-flex rounded-full bg-danger-soft px-2.5 py-0.5 text-xs font-medium text-danger">${esc(t("cancelled"))}</span>`;
}

function paymentTypeLabel(pt: PurchasePaymentType): string {
  if (pt === 1) return t("cashPayment");
  if (pt === 2) return t("creditPayment");
  return t("partialPayment");
}

function expenseTypeLabel(et: PurchaseExpenseType): string {
  switch (et) {
    case 1:
      return t("expenseTransportation");
    case 2:
      return t("expenseShipping");
    case 3:
      return t("expenseLoading");
    case 4:
      return t("expenseUnloading");
    case 5:
      return t("expenseCustoms");
    default:
      return t("expenseOther");
  }
}

export function renderPurchasingPage(container: HTMLElement): void {
  let activeTab: PurchasingTab = "invoices";

  container.innerHTML = `
    <div class="space-y-4">
      <div class="flex flex-wrap gap-2">
        <button type="button" data-ptab="invoices" class="btn-primary min-h-[36px] text-xs sm:text-sm">${esc(t("purchaseInvoices"))}</button>
        <button type="button" data-ptab="returns" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("purchaseReturns"))}</button>
        <button type="button" data-ptab="payments" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("supplierPayments"))}</button>
        <button type="button" data-ptab="balances" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("supplierBalances"))}</button>
      </div>
      <div data-ptab-content></div>
    </div>
  `;

  const host = container.querySelector<HTMLElement>("[data-ptab-content]")!;

  function updateTabs(): void {
    container.querySelectorAll<HTMLElement>("[data-ptab]").forEach((btn) => {
      const selected = btn.dataset.ptab === activeTab;
      btn.className = `${selected ? "btn-primary" : "btn-secondary"} min-h-[36px] text-xs sm:text-sm`;
    });

    const tabWrapper = document.createElement("div");
    host.replaceChildren(tabWrapper);

    if (activeTab === "invoices") void renderInvoicesTab(tabWrapper);
    else if (activeTab === "returns") void renderReturnsTab(tabWrapper);
    else if (activeTab === "payments") void renderPaymentsTab(tabWrapper);
    else void renderBalancesTab(tabWrapper);
  }

  container.querySelectorAll<HTMLElement>("[data-ptab]").forEach((btn) => {
    btn.addEventListener("click", () => {
      activeTab = btn.dataset.ptab as PurchasingTab;
      updateTabs();
    });
  });

  updateTabs();
}

async function fetchLookupSuppliers(): Promise<SupplierDto[]> {
  const res = await bridge.get<PagedResult<SupplierDto>>("api/v1/suppliers?pageSize=100&isActive=true");
  return res.items;
}

async function fetchMainWarehouses(): Promise<WarehouseDto[]> {
  const res = await bridge.get<PagedResult<WarehouseDto>>("api/v1/warehouses?pageSize=100&isActive=true");
  return res.items.filter((w) => w.type === 1);
}

async function fetchLookupProducts(): Promise<ProductDto[]> {
  const res = await bridge.get<PagedResult<ProductDto>>("api/v1/products?pageSize=100&isActive=true");
  return res.items;
}

async function fetchApprovedInvoices(supplierId?: number): Promise<PurchaseInvoiceDto[]> {
  const res = await bridge.get<PagedResult<PurchaseInvoiceDto>>(
    `api/v1/purchasing/invoices${toQueryString({ pageSize: 100, status: 2, supplierId })}`
  );
  return res.items;
}

async function renderInvoicesTab(host: HTMLElement): Promise<void> {
  const suppliers = await fetchLookupSuppliers();
  const supOpts = suppliers.map((s) => `<option value="${s.id}">${esc(s.code)} - ${esc(localizedName(s.nameAr, s.nameEn))}</option>`).join("");

  let filterSupplier = "";
  let filterStatus = "";
  let openRemaining = false;

  const { reload } = createDataTable<PurchaseInvoiceDto>({
    container: host,
    extraFiltersHtml: `
      <select data-f-sup class="input-field max-w-[200px] text-xs">
        <option value="">${esc(t("suppliers"))}</option>
        ${supOpts}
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
      toolbar.querySelector("[data-f-sup]")?.addEventListener("change", (e) => {
        filterSupplier = (e.currentTarget as HTMLSelectElement).value;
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
      { key: "sup", label: t("suppliers"), render: (r) => esc(localizedName(r.supplierNameAr, r.supplierNameEn)) },
      { key: "wh", label: t("warehouse"), render: (r) => esc(localizedName(r.warehouseNameAr, r.warehouseNameEn)) },
      { key: "pt", label: t("paymentType"), render: (r) => esc(paymentTypeLabel(r.paymentType)) },
      { key: "tot", label: t("grandTotal"), sortKey: "grandtotal", render: (r) => `<span class="font-semibold">${esc(formatCurrencyPreview(r.grandTotal))}</span>` },
      { key: "paid", label: t("paidAmount"), render: (r) => esc(formatCurrencyPreview(r.paidAmount)) },
      { key: "rem", label: t("remainingAmount"), render: (r) => `<span class="${r.remainingAmount > 0 ? "text-amber-700 font-semibold" : "text-ink-muted"}">${esc(formatCurrencyPreview(r.remainingAmount))}</span>` },
      { key: "st", label: t("status"), render: (r) => docStatusBadge(r.status) },
      {
        key: "act",
        label: t("actions"),
        render: (r) => `
          <div class="inline-flex flex-wrap gap-1.5">
            <button type="button" data-inv-view="${r.id}" class="rounded-control border border-border px-2 py-1 text-xs hover:bg-surface-muted">${esc(t("view"))}</button>
            ${r.status === 1 ? `<button type="button" data-inv-edit="${r.id}" class="rounded-control border border-border px-2 py-1 text-xs hover:bg-surface-muted">${esc(t("edit"))}</button>` : ""}
            ${r.status === 1 ? `<button type="button" data-inv-del="${r.id}" class="rounded-control border border-red-200 bg-danger-soft px-2 py-1 text-xs text-danger hover:bg-red-100">${esc(t("delete"))}</button>` : ""}
          </div>
        `
      }
    ],
    fetchPage: (p) =>
      bridge.get<PagedResult<PurchaseInvoiceDto>>(
        `api/v1/purchasing/invoices${toQueryString({
          pageNumber: p.pageNumber,
          pageSize: p.pageSize,
          search: p.search,
          sortBy: p.sortBy,
          sortDescending: p.sortDescending,
          supplierId: filterSupplier,
          status: filterStatus,
          openRemainingOnly: openRemaining ? "true" : undefined
        })}`
      ),
    onExportExcel: async (search) => {
      await bridge.exportFile(`api/v1/purchasing/invoices/export/excel${toQueryString({ search, supplierId: filterSupplier, status: filterStatus, lang: getLang() })}`);
      showToast(t("exportedSuccess"));
    },
    onExportPdf: async (search) => {
      await bridge.exportFile(`api/v1/purchasing/invoices/export/pdf${toQueryString({ search, supplierId: filterSupplier, status: filterStatus, lang: getLang() })}`);
      showToast(t("exportedSuccess"));
    },
    onAdd: () => void openInvoiceEditor(null, () => {
      reload();
      syncHub.publishMultiple(["purchasing:changed", "inventory:changed", "financial:changed", "dashboard:changed"]);
    })
  });

  host.querySelector<HTMLElement>("[data-active-filter]")?.classList.add("hidden");

  host.addEventListener("click", (ev) => {
    const target = ev.target as HTMLElement;
    const viewId = target.closest<HTMLElement>("[data-inv-view]")?.dataset.invView;
    const editId = target.closest<HTMLElement>("[data-inv-edit]")?.dataset.invEdit;
    const delId = target.closest<HTMLElement>("[data-inv-del]")?.dataset.invDel;

    if (viewId) void openInvoiceDetails(Number(viewId), reload);
    else if (editId) void openInvoiceEditor(Number(editId), reload);
    else if (delId) {
      confirmDelete(async () => {
        await bridge.delete(`api/v1/purchasing/invoices/${delId}`);
        showToast(t("deletedSuccess"));
        reload();
        syncHub.publishMultiple(["purchasing:changed", "inventory:changed", "financial:changed", "dashboard:changed"]);
      });
    }
  });

  syncHub.subscribe("purchasing:changed", () => {
    reload();
  });
}

async function openInvoiceEditor(id: number | null, onSaved: () => void): Promise<void> {
  const [suppliers, warehouses, products, bankRes] = await Promise.all([
    fetchLookupSuppliers(),
    fetchMainWarehouses(),
    fetchLookupProducts(),
    bridge.get<PagedResult<BankAccountDto>>("api/v1/financial/bank-accounts?isActive=true&pageSize=100").catch(() => ({ items: [] as BankAccountDto[] }))
  ]);
  const banks = bankRes.items;

  if (suppliers.length === 0 || warehouses.length === 0 || products.length === 0) {
    showToast("Ensure active suppliers, Main Warehouse, and active products exist first.", "error");
    return;
  }

  let existing: PurchaseInvoiceDetailDto | null = null;
  if (id) existing = await bridge.get<PurchaseInvoiceDetailDto>(`api/v1/purchasing/invoices/${id}`);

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

  const lines: EditableInvoiceLine[] = existing
    ? existing.lines.map((l) => ({
        productId: l.productId,
        productBatchId: l.productBatchId ?? null,
        unitId: l.unitId,
        quantity: l.quantity,
        unitPrice: l.unitPrice,
        discountAmount: l.discountAmount,
        notes: l.notes ?? ""
      }))
    : [{
        productId: products[0].id,
        productBatchId: null,
        unitId: products[0].baseUnitId,
        quantity: 1,
        unitPrice: products[0].defaultSellingPrice,
        discountAmount: 0,
        notes: ""
      }];

  const expenses: EditableInvoiceExpense[] = existing
    ? existing.expenses.map((e) => ({
        expenseType: e.expenseType,
        description: e.description,
        amount: e.amount,
        includeInInventoryCost: e.includeInInventoryCost
      }))
    : [];

  await Promise.all(lines.map((l) => ensureProductData(l.productId)));

  openModal({
    title: existing ? `${t("edit")} ${existing.invoiceNumber}` : t("purchaseInvoices"),
    maxWidthClass: "max-w-4xl",
    bodyHtml: `
      <form data-inv-form class="space-y-4">
        <div class="grid grid-cols-1 gap-3 sm:grid-cols-3">
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("suppliers"))}</label>
            <select name="supplierId" class="input-field text-sm">
              ${suppliers.map((s) => `<option value="${s.id}" ${s.id === (existing?.supplierId ?? suppliers[0].id) ? "selected" : ""}>${esc(localizedName(s.nameAr, s.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("warehouse"))}</label>
            <select name="warehouseId" class="input-field text-sm">
              ${warehouses.map((w) => `<option value="${w.id}" ${w.id === (existing?.warehouseId ?? warehouses[0].id) ? "selected" : ""}>${esc(localizedName(w.nameAr, w.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("docDate"))}</label>
            <input name="invoiceDate" type="date" class="input-field text-sm" value="${esc(existing?.invoiceDate ?? today)}" required />
          </div>
        </div>

        <div class="grid grid-cols-1 gap-3 sm:grid-cols-4">
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("invoiceNumber"))}</label>
            <input name="invoiceNumber" class="input-field text-sm" placeholder="Auto" value="${esc(existing?.invoiceNumber ?? "")}" ${existing ? "disabled" : ""} />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("headerDiscount"))}</label>
            <input name="headerDiscountAmount" type="number" step="0.01" min="0" class="input-field text-sm" value="${existing?.headerDiscountAmount ?? 0}" />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("taxRateOverride"))}</label>
            <input name="taxRateOverride" type="number" step="0.01" min="0" max="100" class="input-field text-sm" value="${existing ? existing.taxRate : (runtime.isTaxEnabled ? runtime.defaultTaxRate : 0)}" />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("paymentType"))}</label>
            <select name="paymentType" data-pay-type class="input-field text-sm">
              <option value="1" ${(existing?.paymentType ?? 2) === 1 ? "selected" : ""}>${esc(t("cashPayment"))}</option>
              <option value="2" ${(existing?.paymentType ?? 2) === 2 ? "selected" : ""}>${esc(t("creditPayment"))}</option>
              <option value="3" ${(existing?.paymentType ?? 2) === 3 ? "selected" : ""}>${esc(t("partialPayment"))}</option>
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
            <span class="text-xs font-semibold text-ink">${esc(t("additionalExpenses"))}</span>
            <button type="button" data-add-exp class="btn-secondary min-h-[30px] px-2.5 text-xs">+ ${esc(t("addExpense"))}</button>
          </div>
          <div data-exp-host class="space-y-2 max-h-40 overflow-y-auto"></div>
        </div>

        <div data-summary-box class="rounded-lg border border-teal-500/30 bg-teal-50/50 dark:bg-teal-950/20 p-3 text-xs space-y-1">
          <div class="font-semibold text-ink text-sm mb-1">${esc(t("financialSummary"))}</div>
          <div class="grid grid-cols-2 gap-2 sm:grid-cols-4">
            <div><span class="text-ink-muted">${esc(t("goodsSubtotal"))}:</span> <strong data-sum-subtotal>0.00</strong></div>
            <div><span class="text-ink-muted">${esc(t("totalDiscount"))}:</span> <strong data-sum-discount>0.00</strong></div>
            <div><span class="text-ink-muted">${esc(t("netGoodsTotal"))}:</span> <strong data-sum-net>0.00</strong></div>
            <div><span class="text-ink-muted">${esc(t("additionalExpenses"))}:</span> <strong data-sum-expenses>0.00</strong></div>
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
      const form = modalEl.querySelector<HTMLFormElement>("[data-inv-form]")!;
      const linesHost = modalEl.querySelector<HTMLElement>("[data-lines-host]")!;
      const expHost = modalEl.querySelector<HTMLElement>("[data-exp-host]")!;
      const payTypeSel = modalEl.querySelector<HTMLSelectElement>("[data-pay-type]")!;
      const payDetails = modalEl.querySelector<HTMLElement>("[data-pay-details]")!;

      const sumSubtotalEl = modalEl.querySelector<HTMLElement>("[data-sum-subtotal]")!;
      const sumDiscountEl = modalEl.querySelector<HTMLElement>("[data-sum-discount]")!;
      const sumNetEl = modalEl.querySelector<HTMLElement>("[data-sum-net]")!;
      const sumExpensesEl = modalEl.querySelector<HTMLElement>("[data-sum-expenses]")!;
      const sumTaxEl = modalEl.querySelector<HTMLElement>("[data-sum-tax]")!;
      const sumGrandEl = modalEl.querySelector<HTMLElement>("[data-sum-grand]")!;
      const sumPaidEl = modalEl.querySelector<HTMLElement>("[data-sum-paid]")!;
      const sumRemainingEl = modalEl.querySelector<HTMLElement>("[data-sum-remaining]")!;
      const paidInput = form.querySelector<HTMLInputElement>('input[name="paidAmount"]')!;
      const hDiscValInput = form.querySelector<HTMLInputElement>('input[name="headerDiscountAmount"]')!;
      const taxRateInput = form.querySelector<HTMLInputElement>('input[name="taxRateOverride"]')!;

      let calcTimer: ReturnType<typeof setTimeout> | null = null;

      function updateFinancialSummary(): void {
        let goodsSubtotal = 0;
        let lineDiscounts = 0;
        for (const l of lines) {
          if (l.quantity <= 0 || l.unitPrice < 0) continue;
          const gross = Math.round(l.quantity * l.unitPrice * 10000) / 10000;
          const disc = Math.min(gross, Math.max(0, l.discountAmount));
          lineDiscounts += disc;
          goodsSubtotal += (gross - disc);
        }
        goodsSubtotal = Math.round(goodsSubtotal * 10000) / 10000;
        lineDiscounts = Math.round(lineDiscounts * 10000) / 10000;

        const headerDiscount = Math.min(goodsSubtotal, Math.max(0, Number(hDiscValInput.value || 0)));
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

        const pType = Number(payTypeSel.value || 2);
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
            const serverSum = await bridge.post<PurchaseInvoiceFinancialSummaryDto>("api/v1/purchasing/invoices/calculate", {
              headerDiscountAmount: Number(hDiscValInput.value || 0),
              taxRateOverride: taxRateInput.value !== "" ? Number(taxRateInput.value) : null,
              paymentType: pType,
              paidAmount: paid,
              lines: lines.map(l => ({ quantity: l.quantity, unitPrice: l.unitPrice, discountAmount: l.discountAmount })),
              expenses: expenses.map(e => ({ amount: e.amount, includeInInventoryCost: e.includeInInventoryCost }))
            });
            sumSubtotalEl.textContent = formatCurrencyPreview(serverSum.goodsSubtotal);
            sumDiscountEl.textContent = formatCurrencyPreview(serverSum.totalDiscount);
            sumNetEl.textContent = formatCurrencyPreview(serverSum.netGoodsTotal);
            sumExpensesEl.textContent = formatCurrencyPreview(serverSum.totalExpenses);
            sumTaxEl.textContent = `${formatCurrencyPreview(serverSum.taxAmount)} (${serverSum.taxRate}%)`;
            sumGrandEl.textContent = formatCurrencyPreview(serverSum.grandTotal);
            sumPaidEl.textContent = formatCurrencyPreview(serverSum.paidAmount);
            sumRemainingEl.textContent = formatCurrencyPreview(serverSum.remainingAmount);
          } catch {
            // Client calculation fallback
          }
        }, 250);
      }

      function syncPayVisibility(): void {
        const isCredit = payTypeSel.value === "2";
        payDetails.classList.toggle("opacity-50", isCredit);
      }
      payTypeSel.addEventListener("change", () => {
        syncPayVisibility();
        updateFinancialSummary();
      });
      syncPayVisibility();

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
                <select data-l-unit class="input-field text-xs sm:col-span-2">${unitOptions}</select>
                <input data-l-qty data-qty type="number" step="1" min="1" inputmode="numeric" pattern="[0-9]*" class="input-field text-xs sm:col-span-1" value="${Math.floor(line.quantity) || 1}" title="${esc(t("quantity"))}" />
                <input data-l-price type="number" step="0.01" min="0" class="input-field text-xs sm:col-span-2" value="${line.unitPrice}" title="${esc(t("unitPrice"))}" />
                <input data-l-disc type="number" step="0.01" min="0" class="input-field text-xs sm:col-span-1" value="${line.discountAmount}" title="${esc(t("discount"))}" />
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
          row.querySelector<HTMLInputElement>("[data-l-disc]")?.addEventListener("input", (e) => {
            lines[idx].discountAmount = Number((e.currentTarget as HTMLInputElement).value);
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
              <option value="1" ${exp.expenseType === 1 ? "selected" : ""}>${esc(t("expenseTransportation"))}</option>
              <option value="2" ${exp.expenseType === 2 ? "selected" : ""}>${esc(t("expenseShipping"))}</option>
              <option value="3" ${exp.expenseType === 3 ? "selected" : ""}>${esc(t("expenseLoading"))}</option>
              <option value="4" ${exp.expenseType === 4 ? "selected" : ""}>${esc(t("expenseUnloading"))}</option>
              <option value="5" ${exp.expenseType === 5 ? "selected" : ""}>${esc(t("expenseCustoms"))}</option>
              <option value="6" ${exp.expenseType === 6 ? "selected" : ""}>${esc(t("expenseOther"))}</option>
            </select>
            <input data-e-desc class="input-field text-xs sm:col-span-4" placeholder="${esc(t("reason"))}" value="${esc(exp.description)}" required />
            <input data-e-amt type="number" step="0.01" min="0" class="input-field text-xs sm:col-span-2" value="${exp.amount}" />
            <label class="inline-flex items-center gap-1 text-[11px] sm:col-span-2">
              <input data-e-cost type="checkbox" ${exp.includeInInventoryCost ? "checked" : ""} />
              <span>${esc(t("includeInInventoryCost"))}</span>
            </label>
            <button type="button" data-e-rem class="text-xs text-danger hover:underline sm:col-span-1">✕</button>
          </div>`
          )
          .join("");

        expHost.querySelectorAll<HTMLElement>("[data-eidx]").forEach((row) => {
          const idx = Number(row.dataset.eidx);
          row.querySelector<HTMLSelectElement>("[data-e-type]")?.addEventListener("change", (e) => {
            expenses[idx].expenseType = Number((e.currentTarget as HTMLSelectElement).value) as PurchaseExpenseType;
          });
          row.querySelector<HTMLInputElement>("[data-e-desc]")?.addEventListener("input", (e) => {
            expenses[idx].description = (e.currentTarget as HTMLInputElement).value;
          });
          row.querySelector<HTMLInputElement>("[data-e-amt]")?.addEventListener("input", (e) => {
            expenses[idx].amount = Number((e.currentTarget as HTMLInputElement).value);
            updateFinancialSummary();
          });
          row.querySelector<HTMLInputElement>("[data-e-cost]")?.addEventListener("change", (e) => {
            expenses[idx].includeInInventoryCost = (e.currentTarget as HTMLInputElement).checked;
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
        lines.push({ productId: p.id, productBatchId: null, unitId: p.baseUnitId, quantity: 1, unitPrice: p.defaultSellingPrice, discountAmount: 0, notes: "" });
        renderLines();
        updateFinancialSummary();
      });

      modalEl.querySelector("[data-add-exp]")?.addEventListener("click", () => {
        expenses.push({ expenseType: 1, description: t("expenseTransportation"), amount: 0, includeInInventoryCost: true });
        renderExpenses();
        updateFinancialSummary();
      });

      renderLines();
      renderExpenses();
      updateFinancialSummary();

      form.addEventListener("submit", async (e) => {
        e.preventDefault();
        const fd = new FormData(form);
        const paymentType = Number(fd.get("paymentType")) as PurchasePaymentType;
        const taxOverrideRaw = String(fd.get("taxRateOverride") ?? "").trim();

        const accType = Number(fd.get("paymentAccountType")) as PaymentAccountType;
        const rawBankId = Number(fd.get("bankAccountId") || 0);
        const bank = banks.find((b) => b.id === rawBankId);

        const payload = {
          supplierId: Number(fd.get("supplierId")),
          invoiceNumber: existing ? undefined : (String(fd.get("invoiceNumber") ?? "").trim() || null),
          invoiceDate: String(fd.get("invoiceDate")),
          warehouseId: Number(fd.get("warehouseId")),
          headerDiscountAmount: Number(fd.get("headerDiscountAmount") || 0),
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
            discountAmount: l.discountAmount,
            notes: l.notes || null
          })),
          expenses: expenses.map((x) => ({
            expenseType: x.expenseType,
            description: x.description,
            amount: x.amount,
            includeInInventoryCost: x.includeInInventoryCost
          }))
        };

        for (const l of lines) {
          if (l.quantity <= 0 || l.quantity !== Math.floor(l.quantity)) {
            showToast(t("quantityMustBePositiveInteger") || "الكمية يجب أن تكون عدداً صحيحاً موجباً", "error");
            return;
          }
        }

        try {
          if (existing) await bridge.put(`api/v1/purchasing/invoices/${existing.id}`, payload);
          else await bridge.post("api/v1/purchasing/invoices", payload);
          showToast(t("savedSuccess"));
          close();
          onSaved();
          syncHub.publishMultiple(["purchasing:changed", "financial:changed", "dashboard:changed"]);
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });
    }
  });
}

async function openInvoiceDetails(id: number, onChanged: () => void): Promise<void> {
  const doc = await bridge.get<PurchaseInvoiceDetailDto>(`api/v1/purchasing/invoices/${id}`);

  openModal({
    title: `${doc.invoiceNumber} — ${localizedName(doc.supplierNameAr, doc.supplierNameEn)}`,
    maxWidthClass: "max-w-4xl",
    bodyHtml: `
      <div class="space-y-4">
        <div class="grid grid-cols-2 gap-3 text-xs sm:grid-cols-4">
          <div><span class="text-ink-muted">${esc(t("docDate"))}:</span> <strong>${esc(doc.invoiceDate)}</strong></div>
          <div><span class="text-ink-muted">${esc(t("warehouse"))}:</span> <strong>${esc(localizedName(doc.warehouseNameAr, doc.warehouseNameEn))}</strong></div>
          <div><span class="text-ink-muted">${esc(t("paymentType"))}:</span> <strong>${esc(paymentTypeLabel(doc.paymentType))}</strong></div>
          <div>${docStatusBadge(doc.status)}</div>
        </div>

        <div class="rounded-lg border border-teal-500/30 bg-teal-50/50 dark:bg-teal-950/20 p-3 text-xs">
          <div class="font-semibold text-ink text-sm mb-2">${esc(t("financialSummary"))}</div>
          <div class="grid grid-cols-2 gap-2 sm:grid-cols-4">
            <div><span class="text-ink-muted">${esc(t("goodsSubtotal"))}:</span> <strong>${esc(formatCurrencyPreview(doc.goodsSubtotal))}</strong></div>
            <div><span class="text-ink-muted">${esc(t("totalDiscount"))}:</span> <strong>${esc(formatCurrencyPreview(doc.headerDiscountAmount))}</strong></div>
            <div><span class="text-ink-muted">${esc(t("netGoodsTotal"))}:</span> <strong>${esc(formatCurrencyPreview(doc.netGoodsTotal))}</strong></div>
            <div><span class="text-ink-muted">${esc(t("additionalExpenses"))}:</span> <strong>${esc(formatCurrencyPreview(doc.totalExpenses))}</strong></div>
            <div><span class="text-ink-muted">${esc(t("tax"))}:</span> <strong>${esc(formatCurrencyPreview(doc.taxAmount))} (${doc.taxRate}%)</strong></div>
            <div><span class="text-ink-muted">${esc(t("grandTotal"))}:</span> <strong class="text-base font-bold text-teal-700">${esc(formatCurrencyPreview(doc.grandTotal))}</strong></div>
            <div><span class="text-ink-muted">${esc(t("paidAmount"))}:</span> <strong class="text-sm font-semibold text-success">${esc(formatCurrencyPreview(doc.paidAmount))}</strong></div>
            <div><span class="text-ink-muted">${esc(t("remainingAmount"))}:</span> <strong class="text-sm font-semibold text-amber-700">${esc(formatCurrencyPreview(doc.remainingAmount))}</strong></div>
          </div>
        </div>

        <div class="overflow-x-auto rounded-lg border border-border">
          <table class="min-w-full text-xs">
            <thead class="bg-surface-muted text-ink-secondary">
              <tr>
                <th class="px-3 py-2 text-start">${esc(t("product"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("quantity"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("unitPrice"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("allocatedExpense"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("landedUnitCost"))}</th>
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
                  <td class="px-3 py-2">${esc(formatCurrencyPreview(l.allocatedExpenseAmount))}</td>
                  <td class="px-3 py-2 font-semibold">${esc(formatCurrencyPreview(l.landedBaseUnitCost))}</td>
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
                <div class="font-semibold text-ink">${esc(t("additionalExpenses"))}</div>
                ${doc.expenses.map((e) => `<div>${esc(expenseTypeLabel(e.expenseType))}: ${esc(e.description)} — <strong>${esc(formatCurrencyPreview(e.amount))}</strong> (${e.includeInInventoryCost ? "✔ Landed Cost" : "Non-Inventory"})</div>`).join("")}
              </div>`
            : ""
        }

        <div class="flex flex-wrap items-center justify-between gap-2 pt-2">
          <div class="flex items-center gap-2">
            <button type="button" data-p-print class="btn-secondary text-xs">🖨️ ${esc(t("printInvoice"))}</button>
            <button type="button" data-p-pdf class="btn-secondary text-xs">📄 ${esc(t("exportPdfOfficial"))}</button>
          </div>
          <div class="flex gap-2">
            ${doc.status === 1 ? `<button type="button" data-approve class="btn-primary">${esc(t("approve"))}</button>` : ""}
          </div>
        </div>
        ${
          doc.status === 2
            ? `<form data-cancel-form class="flex flex-col gap-2 rounded-lg border border-danger/30 bg-danger-soft/20 p-3 sm:flex-row sm:items-center">
                <input name="reason" class="input-field text-xs flex-1" placeholder="${esc(t("cancellationReason"))}" required />
                <button type="submit" class="btn-danger text-xs whitespace-nowrap">${esc(t("cancelDoc"))}</button>
              </form>`
            : ""
        }
      </div>
    `,
    onMount: (modalEl, close) => {
      modalEl.querySelector("[data-p-print]")?.addEventListener("click", () => {
        const printContent = renderDocumentPrintHtml({
          documentTypeTitleAr: "فاتورة مشتريات",
          documentTypeTitleEn: "Purchase Invoice",
          documentNumber: doc.invoiceNumber,
          documentDate: doc.invoiceDate,
          status: doc.status === 2 ? t("approved") : doc.status === 3 ? t("cancelled") : t("draft"),
          warehouseNameAr: doc.warehouseNameAr,
          warehouseNameEn: doc.warehouseNameEn,
          counterpartyLabelAr: "بيانات المورد",
          counterpartyLabelEn: "Supplier Information",
          counterpartyCode: doc.supplierCode,
          counterpartyNameAr: doc.supplierNameAr,
          counterpartyNameEn: doc.supplierNameEn,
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
            discountTotal: doc.headerDiscountAmount + doc.lines.reduce((acc, x) => acc + x.discountAmount, 0),
            netGoodsTotal: doc.netGoodsTotal,
            expensesTotal: doc.totalExpenses,
            taxRate: doc.taxRate,
            taxAmount: doc.taxAmount,
            grandTotal: doc.grandTotal,
            paidAmount: doc.paidAmount,
            remainingAmount: doc.remainingAmount
          }
        });
        printHtml(printContent, `${doc.invoiceNumber} - Purchase Invoice`);
      });

      modalEl.querySelector("[data-p-pdf]")?.addEventListener("click", async () => {
        try {
          await bridge.exportFile(`api/v1/purchasing/invoices/${doc.id}/pdf?lang=${getLang()}`);
          showToast(t("exportedSuccess"));
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });

      modalEl.querySelector("[data-approve]")?.addEventListener("click", async () => {
        try {
          await bridge.post(`api/v1/purchasing/invoices/${doc.id}/approve`, { rowVersion: doc.rowVersion });
          showToast(t("approvedSuccess"));
          close();
          onChanged();
          syncHub.publishMultiple(["purchasing:changed", "inventory:changed", "financial:changed", "dashboard:changed"]);
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });

      modalEl.querySelector<HTMLFormElement>("[data-cancel-form]")?.addEventListener("submit", async (e) => {
        e.preventDefault();
        const reason = String(new FormData(e.currentTarget as HTMLFormElement).get("reason") ?? "").trim();
        try {
          await bridge.post(`api/v1/purchasing/invoices/${doc.id}/cancel`, { rowVersion: doc.rowVersion, reason });
          showToast(t("cancelledSuccess"));
          close();
          onChanged();
          syncHub.publishMultiple(["purchasing:changed", "inventory:changed", "financial:changed", "dashboard:changed"]);
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });
    }
  });
}

async function renderReturnsTab(host: HTMLElement): Promise<void> {
  const { reload } = createDataTable<PurchaseReturnDto>({
    container: host,
    columns: [
      { key: "num", label: t("returnNumber"), render: (r) => `<span class="font-mono text-xs font-semibold">${esc(r.returnNumber)}</span>` },
      { key: "date", label: t("docDate"), render: (r) => esc(r.returnDate) },
      { key: "inv", label: t("invoiceNumber"), render: (r) => esc(r.originalInvoiceNumber) },
      { key: "sup", label: t("suppliers"), render: (r) => esc(localizedName(r.supplierNameAr, r.supplierNameEn)) },
      { key: "wh", label: getLang() === "ar" ? "المخزن الصارف" : "Issued From", render: (r) => esc(localizedName(r.warehouseNameAr, r.warehouseNameEn) || "-") },
      { key: "tot", label: t("totalReturnAmount"), render: (r) => `<span class="font-semibold">${esc(formatCurrencyPreview(r.totalReturnAmount))}</span>` },
      { key: "ded", label: t("payableDeduction"), render: (r) => esc(formatCurrencyPreview(r.payableDeductionAmount)) },
      { key: "ref", label: t("refundReceivable"), render: (r) => esc(formatCurrencyPreview(r.refundReceivableAmount)) },
      { key: "st", label: t("status"), render: (r) => docStatusBadge(r.status) },
      {
        key: "act",
        label: t("actions"),
        render: (r) => `
          <div class="inline-flex flex-wrap gap-1.5">
            <button type="button" data-ret-view="${r.id}" class="rounded-control border border-border px-2 py-1 text-xs hover:bg-surface-muted">${esc(t("view"))}</button>
            ${r.status === 1 ? `<button type="button" data-ret-del="${r.id}" class="rounded-control border border-red-200 bg-danger-soft px-2 py-1 text-xs text-danger hover:bg-red-100">${esc(t("delete"))}</button>` : ""}
          </div>
        `
      }
    ],
    fetchPage: (p) =>
      bridge.get<PagedResult<PurchaseReturnDto>>(
        `api/v1/purchasing/returns${toQueryString({ pageNumber: p.pageNumber, pageSize: p.pageSize, search: p.search })}`
      ),
    onExportExcel: async (search) => {
      await bridge.exportFile(`api/v1/purchasing/returns/export/excel${toQueryString({ search, lang: getLang() })}`);
      showToast(t("exportedSuccess"));
    },
    onExportPdf: async (search) => {
      await bridge.exportFile(`api/v1/purchasing/returns/export/pdf${toQueryString({ search, lang: getLang() })}`);
      showToast(t("exportedSuccess"));
    },
    onAdd: () => void openReturnCreator(reload)
  });

  host.querySelector<HTMLElement>("[data-active-filter]")?.classList.add("hidden");

  host.addEventListener("click", (ev) => {
    const target = ev.target as HTMLElement;
    const viewId = target.closest<HTMLElement>("[data-ret-view]")?.dataset.retView;
    const delId = target.closest<HTMLElement>("[data-ret-del]")?.dataset.retDel;

    if (viewId) void openReturnDetails(Number(viewId), reload);
    else if (delId) {
      confirmDelete(async () => {
        await bridge.delete(`api/v1/purchasing/returns/${delId}`);
        showToast(t("deletedSuccess"));
        reload();
      });
    }
  });
}

async function openReturnCreator(onSaved: () => void): Promise<void> {
  const approvedInvoices = await fetchApprovedInvoices();
  if (approvedInvoices.length === 0) {
    showToast("No approved purchase invoices available to return.", "error");
    return;
  }

  let selectedDetail: PurchaseInvoiceDetailDto = await bridge.get<PurchaseInvoiceDetailDto>(`api/v1/purchasing/invoices/${approvedInvoices[0].id}`);
  const today = toLocalIsoDate();

  openModal({
    title: t("purchaseReturns"),
    maxWidthClass: "max-w-3xl",
    bodyHtml: `
      <form data-ret-form class="space-y-4">
        <div class="grid grid-cols-1 gap-3 sm:grid-cols-3">
          <div class="sm:col-span-2">
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("selectApprovedInvoice"))}</label>
            <select name="purchaseInvoiceId" data-ret-inv class="input-field text-sm">
              ${approvedInvoices.map((i) => `<option value="${i.id}">${esc(i.invoiceNumber)} — ${esc(localizedName(i.supplierNameAr, i.supplierNameEn))}</option>`).join("")}
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("docDate"))}</label>
            <input name="returnDate" type="date" class="input-field text-sm" value="${today}" required />
          </div>
        </div>
        <div>
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("reason"))}</label>
          <input name="reason" class="input-field text-sm" required />
        </div>
        <div data-ret-lines class="space-y-2 max-h-56 overflow-y-auto"></div>
        <div class="flex justify-end"><button type="submit" class="btn-primary">${esc(t("save"))}</button></div>
      </form>
    `,
    onMount: (modalEl, close) => {
      const linesHost = modalEl.querySelector<HTMLElement>("[data-ret-lines]")!;
      const invSel = modalEl.querySelector<HTMLSelectElement>("[data-ret-inv]")!;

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
        selectedDetail = await bridge.get<PurchaseInvoiceDetailDto>(`api/v1/purchasing/invoices/${invSel.value}`);
        renderReturnableLines();
      });

      renderReturnableLines();

      modalEl.querySelector<HTMLFormElement>("[data-ret-form]")?.addEventListener("submit", async (e) => {
        e.preventDefault();
        const fd = new FormData(e.currentTarget as HTMLFormElement);
        const lines: { purchaseInvoiceLineId: number; quantity: number; stockStatus: StockStatus }[] = [];

        linesHost.querySelectorAll<HTMLElement>("[data-rlid]").forEach((row) => {
          const raw = Number(row.querySelector<HTMLInputElement>("[data-rl-qty]")?.value || 0);
          const qty = Math.floor(raw);
          if (qty > 0) {
            lines.push({
              purchaseInvoiceLineId: Number(row.dataset.rlid),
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
          await bridge.post("api/v1/purchasing/returns", {
            purchaseInvoiceId: Number(fd.get("purchaseInvoiceId")),
            returnDate: String(fd.get("returnDate")),
            reason: String(fd.get("reason")),
            lines
          });
          showToast(t("savedSuccess"));
          close();
          onSaved();
          syncHub.publishMultiple(["purchasing:changed", "financial:changed", "dashboard:changed"]);
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });
    }
  });
}

async function openReturnDetails(id: number, onChanged: () => void): Promise<void> {
  const ret = await bridge.get<PurchaseReturnDetailDto>(`api/v1/purchasing/returns/${id}`);

  openModal({
    title: `${ret.returnNumber} — ${ret.originalInvoiceNumber}`,
    maxWidthClass: "max-w-3xl",
    bodyHtml: `
      <div class="space-y-4 text-xs">
        <div class="flex flex-wrap items-center justify-between gap-2 border-b border-border pb-3">
          <div>
            <span class="font-mono font-semibold">${esc(ret.returnNumber)}</span>
            <span class="text-ink-muted"> (${esc(t("invoiceNumber"))}: ${esc(ret.originalInvoiceNumber)})</span>
          </div>
          <div class="flex items-center gap-2">
            <button type="button" data-pret-print class="btn-secondary min-h-[30px] px-2.5 py-1 text-xs">
              <svg class="h-3.5 w-3.5 mr-1" fill="none" stroke="currentColor" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M17 17h2a2 2 0 002-2v-4a2 2 0 00-2-2H5a2 2 0 00-2 2v4a2 2 0 002 2h2m2 4h6a2 2 0 002-2v-4a2 2 0 00-2-2H9a2 2 0 00-2 2v4a2 2 0 002 2zm8-12V5a2 2 0 00-2-2H9a2 2 0 00-2 2v4h10z"/></svg>
              ${esc(t("printDocument"))}
            </button>
            <button type="button" data-pret-pdf class="btn-primary min-h-[30px] px-2.5 py-1 text-xs">
              <svg class="h-3.5 w-3.5 mr-1" fill="none" stroke="currentColor" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M12 10v6m0 0l-3-3m3 3l3-3m2 8H7a2 2 0 01-2-2V5a2 2 0 012-2h5.586a1 1 0 01.707.293l5.414 5.414a1 1 0 01.293.707V19a2 2 0 01-2 2z"/></svg>
              ${esc(t("exportPdfOfficial"))}
            </button>
          </div>
        </div>
        <div class="grid grid-cols-2 gap-3 sm:grid-cols-5">
          <div><span class="text-ink-muted">${esc(t("suppliers"))}:</span> <strong>${esc(localizedName(ret.supplierNameAr, ret.supplierNameEn))}</strong></div>
          <div><span class="text-ink-muted">${esc(getLang() === "ar" ? "المخزن الصارف" : "Issued From")}:</span> <strong>${esc(localizedName(ret.warehouseNameAr, ret.warehouseNameEn) || "-")}</strong></div>
          <div><span class="text-ink-muted">${esc(t("totalReturnAmount"))}:</span> <strong>${esc(formatCurrencyPreview(ret.totalReturnAmount))}</strong></div>
          <div><span class="text-ink-muted">${esc(t("payableDeduction"))}:</span> <strong>${esc(formatCurrencyPreview(ret.payableDeductionAmount))}</strong></div>
          <div><span class="text-ink-muted">${esc(t("refundReceivable"))}:</span> <strong class="text-teal-700">${esc(formatCurrencyPreview(ret.refundReceivableAmount))}</strong></div>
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
        ${ret.status === 1 ? `<div class="flex justify-end"><button type="button" data-ret-approve class="btn-primary">${esc(t("approve"))}</button></div>` : ""}
        ${
          ret.status === 2
            ? `<form data-ret-cancel class="flex flex-col gap-2 rounded-lg border border-danger/30 bg-danger-soft/20 p-3 sm:flex-row sm:items-center">
                <input name="reason" class="input-field text-xs flex-1" placeholder="${esc(t("cancellationReason"))}" required />
                <button type="submit" class="btn-danger text-xs">${esc(t("cancelDoc"))}</button>
              </form>`
            : ""
        }
      </div>
    `,
    onMount: (modalEl, close) => {
      modalEl.querySelector("[data-pret-print]")?.addEventListener("click", () => {
        const printContent = renderDocumentPrintHtml({
          documentTypeTitleAr: "إشعار مرتجع مشتريات",
          documentTypeTitleEn: "Purchase Return Debit Note",
          documentNumber: ret.returnNumber,
          documentDate: ret.returnDate,
          status: ret.status === 2 ? t("approved") : ret.status === 3 ? t("cancelled") : t("draft"),
          warehouseNameAr: ret.warehouseNameAr,
          warehouseNameEn: ret.warehouseNameEn,
          counterpartyLabelAr: "بيانات المورد",
          counterpartyLabelEn: "Supplier Information",
          counterpartyNameAr: ret.supplierNameAr,
          counterpartyNameEn: ret.supplierNameEn,
          notes: ret.notes ? `${ret.reason} - ${ret.notes}` : ret.reason,
          lines: ret.lines.map((l) => ({
            code: l.productCode,
            nameAr: l.productNameAr,
            nameEn: l.productNameEn,
            unitAr: l.unitNameAr,
            unitEn: l.unitNameEn,
            quantity: l.quantity,
            unitPrice: l.unitPrice,
            netAmount: l.lineTotal,
            batchNumber: l.batchNumber ?? undefined
          })),
          summary: {
            goodsSubtotal: ret.subtotal,
            discountTotal: 0,
            netGoodsTotal: ret.subtotal,
            taxAmount: ret.taxAmount,
            grandTotal: ret.totalReturnAmount,
            paidAmount: ret.payableDeductionAmount,
            remainingAmount: ret.refundReceivableAmount
          }
        });
        printHtml(printContent);
      });

      modalEl.querySelector("[data-pret-pdf]")?.addEventListener("click", async () => {
        try {
          await bridge.exportFile(`api/v1/purchasing/returns/${ret.id}/pdf?lang=${getLang()}`);
          showToast(t("exportedSuccess"));
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });

      modalEl.querySelector("[data-ret-approve]")?.addEventListener("click", async () => {
        try {
          await bridge.post(`api/v1/purchasing/returns/${ret.id}/approve`, { rowVersion: ret.rowVersion });
          showToast(t("approvedSuccess"));
          close();
          onChanged();
          syncHub.publishMultiple(["purchasing:changed", "inventory:changed", "financial:changed", "dashboard:changed"]);
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });

      modalEl.querySelector<HTMLFormElement>("[data-ret-cancel]")?.addEventListener("submit", async (e) => {
        e.preventDefault();
        const reason = String(new FormData(e.currentTarget as HTMLFormElement).get("reason") ?? "").trim();
        try {
          await bridge.post(`api/v1/purchasing/returns/${ret.id}/cancel`, { rowVersion: ret.rowVersion, reason });
          showToast(t("cancelledSuccess"));
          close();
          onChanged();
          syncHub.publishMultiple(["purchasing:changed", "inventory:changed", "financial:changed", "dashboard:changed"]);
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });
    }
  });
}

async function renderPaymentsTab(host: HTMLElement): Promise<void> {
  const rowMap = new Map<number, SupplierPaymentDto>();

  const { reload } = createDataTable<SupplierPaymentDto>({
    container: host,
    columns: [
      { key: "num", label: t("paymentNumber"), render: (r) => `<span class="font-mono text-xs font-semibold">${esc(r.paymentNumber)}</span>` },
      { key: "date", label: t("docDate"), render: (r) => esc(r.paymentDate) },
      { key: "sup", label: t("suppliers"), render: (r) => esc(localizedName(r.supplierNameAr, r.supplierNameEn)) },
      { key: "inv", label: t("invoiceNumber"), render: (r) => esc(r.invoiceNumber ?? t("onAccountPayment")) },
      { key: "amt", label: t("paidAmount"), render: (r) => `<span class="font-semibold">${esc(formatCurrencyPreview(r.amount))}</span>` },
      { key: "acc", label: t("paymentAccount"), render: (r) => esc(r.bankAccountName ?? t("mainCashTreasury")) },
      { key: "st", label: t("status"), render: (r) => docStatusBadge(r.status) },
      {
        key: "act",
        label: t("actions"),
        render: (r) => {
          rowMap.set(r.id, r);
          if (r.isAutoGeneratedFromInvoice) return `<span class="text-[11px] text-ink-muted">${esc(t("autoGenerated"))}</span>`;
          if (r.status === 1) {
            return `
              <div class="inline-flex flex-wrap gap-1.5">
                <button type="button" data-pay-approve="${r.id}" class="rounded-control border border-emerald-200 bg-success-soft px-2 py-1 text-xs font-medium text-success hover:bg-emerald-100">${esc(t("approve"))}</button>
                <button type="button" data-pay-del="${r.id}" class="rounded-control border border-red-200 bg-danger-soft px-2 py-1 text-xs text-danger hover:bg-red-100">${esc(t("delete"))}</button>
              </div>
            `;
          }
          if (r.status === 2) {
            return `<button type="button" data-pay-cancel="${r.id}" class="rounded-control border border-red-200 bg-danger-soft px-2 py-1 text-xs text-danger hover:bg-red-100">${esc(t("cancelDoc"))}</button>`;
          }
          return "";
        }
      }
    ],
    fetchPage: (p) => {
      rowMap.clear();
      return bridge.get<PagedResult<SupplierPaymentDto>>(
        `api/v1/purchasing/payments${toQueryString({ pageNumber: p.pageNumber, pageSize: p.pageSize, search: p.search })}`
      );
    },
    onExportExcel: async (search) => {
      await bridge.exportFile(`api/v1/purchasing/payments/export/excel${toQueryString({ search, lang: getLang() })}`);
      showToast(t("exportedSuccess"));
    },
    onExportPdf: async (search) => {
      await bridge.exportFile(`api/v1/purchasing/payments/export/pdf${toQueryString({ search, lang: getLang() })}`);
      showToast(t("exportedSuccess"));
    },
    onAdd: () => void openPaymentCreator(reload)
  });

  host.querySelector<HTMLElement>("[data-active-filter]")?.classList.add("hidden");

  host.addEventListener("click", async (ev) => {
    const target = ev.target as HTMLElement;
    const approveId = target.closest<HTMLElement>("[data-pay-approve]")?.dataset.payApprove;
    const cancelId = target.closest<HTMLElement>("[data-pay-cancel]")?.dataset.payCancel;
    const delId = target.closest<HTMLElement>("[data-pay-del]")?.dataset.payDel;

    try {
      if (approveId) {
        const item = rowMap.get(Number(approveId));
        if (!item) return;
        await bridge.post(`api/v1/purchasing/payments/${item.id}/approve`, { rowVersion: item.rowVersion });
        showToast(t("approvedSuccess"));
        reload();
        syncHub.publishMultiple(["purchasing:changed", "financial:changed", "dashboard:changed"]);
      } else if (cancelId) {
        const item = rowMap.get(Number(cancelId));
        if (!item) return;
        await bridge.post(`api/v1/purchasing/payments/${item.id}/cancel`, { rowVersion: item.rowVersion, reason: "Cancelled by user" });
        showToast(t("cancelledSuccess"));
        reload();
        syncHub.publishMultiple(["purchasing:changed", "financial:changed", "dashboard:changed"]);
      } else if (delId) {
        confirmDelete(async () => {
          await bridge.delete(`api/v1/purchasing/payments/${delId}`);
          showToast(t("deletedSuccess"));
          reload();
          syncHub.publishMultiple(["purchasing:changed", "financial:changed", "dashboard:changed"]);
        });
      }
    } catch (err) {
      showToast(formatApiError(err), "error");
    }
  });

  syncHub.subscribe("purchasing:changed", () => {
    reload();
  });
}

async function openPaymentCreator(onSaved: () => void): Promise<void> {
  const [suppliers, bankRes] = await Promise.all([
    fetchLookupSuppliers(),
    bridge.get<PagedResult<BankAccountDto>>("api/v1/financial/bank-accounts?isActive=true&pageSize=100").catch(() => ({ items: [] as BankAccountDto[] }))
  ]);
  if (suppliers.length === 0) {
    showToast("No active suppliers available.", "error");
    return;
  }
  const banks = bankRes.items;

  let invoices = await fetchApprovedInvoices(suppliers[0].id);
  const today = toLocalIsoDate();

  openModal({
    title: t("supplierPayments"),
    maxWidthClass: "max-w-2xl",
    bodyHtml: `
      <form data-pay-form class="space-y-4">
        <div class="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("suppliers"))}</label>
            <select name="supplierId" data-p-sup class="input-field text-sm">
              ${suppliers.map((s) => `<option value="${s.id}">${esc(localizedName(s.nameAr, s.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("selectApprovedInvoice"))}</label>
            <select name="purchaseInvoiceId" data-p-inv class="input-field text-sm"></select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("docDate"))}</label>
            <input name="paymentDate" type="date" class="input-field text-sm" value="${today}" required />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("paidAmount"))}</label>
            <input name="amount" type="number" step="0.01" min="0.01" class="input-field text-sm" required />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("paymentMethod"))}</label>
            <select name="paymentMethod" class="input-field text-sm">
              <option value="1">${esc(t("methodCash"))}</option>
              <option value="2">${esc(t("methodBankTransfer"))}</option>
              <option value="3">${esc(t("methodCheque"))}</option>
              <option value="4">${esc(t("methodCard"))}</option>
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("paymentAccount"))}</label>
            <select name="accountType" class="input-field text-sm">
              <option value="1">${esc(t("mainCashTreasury"))}</option>
              <option value="2">${esc(t("bankAccount"))}</option>
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("bankAccount"))}</label>
            <select name="bankAccountId" class="input-field text-sm">
              <option value="">--</option>
              ${banks.map((b) => `<option value="${b.id}">${esc(localizedName(b.bankNameAr, b.bankNameEn))} (${esc(b.accountNumber)})</option>`).join("")}
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("paymentReference"))}</label>
            <input name="referenceNumber" class="input-field text-sm" />
          </div>
        </div>
        <div>
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("notes"))}</label>
          <input name="notes" class="input-field text-sm" />
        </div>
        <div class="flex justify-end"><button type="submit" class="btn-primary">${esc(t("save"))}</button></div>
      </form>
    `,
    onMount: (modalEl, close) => {
      const supSel = modalEl.querySelector<HTMLSelectElement>("[data-p-sup]")!;
      const invSel = modalEl.querySelector<HTMLSelectElement>("[data-p-inv]")!;

      function renderInvoiceOptions(): void {
        invSel.innerHTML = [
          `<option value="">${esc(t("onAccountPayment"))}</option>`,
          ...invoices
            .filter((i) => i.remainingAmount > 0)
            .map((i) => `<option value="${i.id}">${esc(i.invoiceNumber)} (${esc(t("remainingAmount"))}: ${esc(formatCurrencyPreview(i.remainingAmount))})</option>`)
        ].join("");
      }

      supSel.addEventListener("change", async () => {
        invoices = await fetchApprovedInvoices(Number(supSel.value));
        renderInvoiceOptions();
      });

      invSel.addEventListener("change", () => {
        const invId = Number(invSel.value || 0);
        const inv = invoices.find((i) => i.id === invId);
        if (inv && inv.remainingAmount > 0) {
          const amtInput = modalEl.querySelector<HTMLInputElement>('input[name="amount"]');
          if (amtInput) {
            amtInput.value = inv.remainingAmount.toFixed(2);
          }
        }
      });

      renderInvoiceOptions();

      modalEl.querySelector<HTMLFormElement>("[data-pay-form]")?.addEventListener("submit", async (e) => {
        e.preventDefault();
        const fd = new FormData(e.currentTarget as HTMLFormElement);
        const invVal = String(fd.get("purchaseInvoiceId") ?? "").trim();
        const accType = Number(fd.get("accountType")) as PaymentAccountType;
        const rawBankId = Number(fd.get("bankAccountId") || 0);
        const bank = banks.find((b) => b.id === rawBankId);

        try {
          await bridge.post("api/v1/purchasing/payments", {
            supplierId: Number(fd.get("supplierId")),
            purchaseInvoiceId: invVal ? Number(invVal) : null,
            paymentDate: String(fd.get("paymentDate")),
            amount: Number(fd.get("amount")),
            paymentMethod: Number(fd.get("paymentMethod")) as PaymentMethod,
            accountType: accType,
            bankAccountId: accType === 2 && rawBankId > 0 ? rawBankId : null,
            bankAccountName: accType === 2 && bank ? bank.bankNameEn : null,
            referenceNumber: String(fd.get("referenceNumber") ?? "").trim() || null,
            notes: String(fd.get("notes") ?? "").trim() || null
          });
          showToast(t("savedSuccess"));
          close();
          onSaved();
          syncHub.publishMultiple(["purchasing:changed", "financial:changed", "dashboard:changed"]);
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });
    }
  });
}

async function renderBalancesTab(host: HTMLElement): Promise<void> {
  const runtime = getRuntimeSettings();
  let suppliers: SupplierDto[] = [];
  try {
    suppliers = await fetchLookupSuppliers();
  } catch {
    suppliers = [];
  }

  let filterSupId: number | null = null;
  let filterFromDate = runtime.financialYearStartDate || "";
  let filterToDate = runtime.financialYearEndDate || "";
  let nonZeroOnly = false;

  host.innerHTML = `
    <div class="space-y-6">
      <div data-bal-host></div>
      <div class="border-t border-border pt-4 space-y-4">
        <div class="rounded-card border border-border bg-surface p-3 space-y-3">
          <div class="flex flex-wrap items-center justify-between gap-3">
            <div>
              <h3 class="text-sm font-semibold text-ink">${esc(t("supplierStatement"))}</h3>
              <p class="text-xs text-ink-secondary">${esc(t("supplierStatementSummary"))}</p>
            </div>
            <div class="flex flex-wrap items-end gap-2">
              <label class="flex flex-col gap-1 text-[11px] font-medium text-ink-secondary">
                <span>${esc(t("suppliers"))}</span>
                <select data-s-statement-supplier class="input-field min-h-[34px] w-auto min-w-[220px] max-w-[280px] text-xs">
                  <option value="">${esc(t("allSuppliers"))}</option>
                  ${suppliers.map((s) => `<option value="${s.id}">${esc(s.code)} - ${esc(localizedName(s.nameAr, s.nameEn))}</option>`).join("")}
                </select>
              </label>
              <label class="flex flex-col gap-1 text-[11px] font-medium text-ink-secondary">
                <span>${esc(t("fromDate"))}</span>
                <input type="date" data-s-statement-from value="${filterFromDate}" class="input-field min-h-[34px] w-auto text-xs" />
              </label>
              <label class="flex flex-col gap-1 text-[11px] font-medium text-ink-secondary">
                <span>${esc(t("toDate"))}</span>
                <input type="date" data-s-statement-to value="${filterToDate}" class="input-field min-h-[34px] w-auto text-xs" />
              </label>
              <button type="button" data-s-statement-refresh class="btn-secondary min-h-[34px] px-3 text-xs" title="${esc(t("filterBtn"))}">🔄</button>
            </div>
          </div>
        </div>

        <div data-s-statement-kpis class="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-5"></div>

        <div data-led-host></div>
      </div>
    </div>
  `;

  const balHost = host.querySelector<HTMLElement>("[data-bal-host]")!;
  const ledHost = host.querySelector<HTMLElement>("[data-led-host]")!;
  const kpisEl = host.querySelector<HTMLElement>("[data-s-statement-kpis]")!;
  const supSel = host.querySelector<HTMLSelectElement>("[data-s-statement-supplier]")!;
  const fromInput = host.querySelector<HTMLInputElement>("[data-s-statement-from]")!;
  const toInput = host.querySelector<HTMLInputElement>("[data-s-statement-to]")!;
  const refreshBtn = host.querySelector<HTMLButtonElement>("[data-s-statement-refresh]")!;

  async function refreshSummary(): Promise<void> {
    try {
      const summary = await bridge.get<AccountStatementSummaryDto>(
        `api/v1/purchasing/suppliers/statement-summary${toQueryString({
          partyId: filterSupId ?? undefined,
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
            <span class="text-[11px] text-ink-muted">${esc(t("totalDebits"))}</span>
            <span class="text-[10px] text-teal-700">${esc(t("actualPayments"))}</span>
          </div>
          <div class="mt-1 text-base font-bold text-ink">${esc(formatCurrencyPreview(summary.totalDebit))}</div>
        </div>
        <div class="rounded-card border border-border bg-surface p-3">
          <div class="flex items-center justify-between">
            <span class="text-[11px] text-ink-muted">${esc(t("totalCredits"))}</span>
            <span class="text-[10px] text-teal-700">${esc(t("cashAndPartialInvoices"))}</span>
          </div>
          <div class="mt-1 text-base font-bold text-ink">${esc(formatCurrencyPreview(summary.totalCredit))}</div>
        </div>
        <div class="rounded-card border border-border bg-surface p-3">
          <div class="flex items-center justify-between">
            <span class="text-[11px] text-ink-muted">${esc(t("totalReturns"))}</span>
            <span class="text-[10px] text-amber-700">${esc(t("includedInDebit"))}</span>
          </div>
          <div class="mt-1 text-base font-bold text-ink">${esc(formatCurrencyPreview(summary.totalReturns))}</div>
        </div>
        <div class="rounded-card border border-teal-600 bg-teal-50/50 dark:bg-teal-950/20 p-3">
          <div class="flex items-center justify-between">
            <span class="text-[11px] font-semibold text-teal-800 dark:text-teal-300">${esc(t("closingBalance"))}</span>
            <span class="text-[10px] text-teal-700 dark:text-teal-400">
              ${summary.closingBalance >= 0 ? esc(t("companyOwesSupplier")) : esc(t("supplierOwesCompany"))}
            </span>
          </div>
          <div class="mt-1 text-base font-bold text-teal-700 dark:text-teal-400">${esc(formatCurrencyPreview(summary.closingBalance))}</div>
        </div>
      `;
    } catch {
      kpisEl.innerHTML = "";
    }
  }

  createDataTable<SupplierBalanceDto>({
    container: balHost,
    extraFiltersHtml: `
      <label class="inline-flex items-center gap-2 text-xs text-ink px-2">
        <input type="checkbox" data-non-zero class="h-4 w-4 accent-teal-700" />
        ${esc(t("nonZeroOnly"))}
      </label>
    `,
    bindExtraFilters: (toolbar, triggerReload) => {
      toolbar.querySelector("[data-non-zero]")?.addEventListener("change", (e) => {
        nonZeroOnly = (e.currentTarget as HTMLInputElement).checked;
        triggerReload();
      });
    },
    columns: [
      { key: "code", label: t("code"), render: (r) => `<span class="font-mono text-xs">${esc(r.supplierCode)}</span>` },
      {
        key: "sup",
        label: t("suppliers"),
        render: (r) => `<button type="button" data-pick-sup="${r.supplierId}" class="font-medium text-teal-700 hover:underline text-start" title="${esc(t("supplierStatement"))}">${esc(localizedName(r.supplierNameAr, r.supplierNameEn))}</button>`
      },
      { key: "pay", label: t("payableBalance"), sortKey: "payable", render: (r) => `<span class="font-semibold">${esc(formatCurrencyPreview(r.payableBalance))}</span>` },
      { key: "ref", label: t("refundReceivable"), render: (r) => esc(formatCurrencyPreview(r.refundReceivableBalance)) },
      { key: "net", label: t("netPayable"), render: (r) => `<span class="font-semibold text-teal-700">${esc(formatCurrencyPreview(r.netPayableBalance))}</span>` }
    ],
    fetchPage: (p) =>
      bridge.get<PagedResult<SupplierBalanceDto>>(
        `api/v1/purchasing/suppliers/balances${toQueryString({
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
    const btn = (e.target as HTMLElement).closest<HTMLButtonElement>("[data-pick-sup]");
    if (btn) {
      const sid = Number(btn.dataset.pickSup);
      if (sid) {
        filterSupId = sid;
        supSel.value = String(sid);
        pageNumber = 1;
        void refreshSummary();
        void loadFlatStatement();
      }
    }
  });

  // Flat Supplier Statement Toolbar + Table + Document-Level Pagination
  // Reuses shared flat-statement table & print renderers from customerFlatStatement.ts
  let pageNumber = 1;
  let pageSize = 20;
  let searchQuery = "";
  let lastStatement: SupplierFlatStatementDto | null = null;
  let searchTimer: number | null = null;

  ledHost.innerHTML = `
    <div class="space-y-3">
      <div class="flex flex-wrap items-center justify-between gap-2 rounded-card border border-border bg-surface px-3 py-2.5">
        <div class="flex flex-wrap items-center gap-2">
          <input type="search" data-sfs-search placeholder="${esc(t("searchPlaceholder"))}" class="input-field min-h-[34px] w-[240px] sm:w-[280px] text-xs" />
        </div>
        <div class="flex flex-wrap items-center gap-2">
          <button type="button" data-sfs-print class="btn-secondary min-h-[34px] px-3 text-xs">🖨️ ${esc(t("flatStatementPrintBtn"))}</button>
          <button type="button" data-sfs-excel class="btn-secondary min-h-[34px] px-3 text-xs">📊 ${esc(t("exportExcel"))}</button>
          <button type="button" data-sfs-pdf class="btn-secondary min-h-[34px] px-3 text-xs">📄 ${esc(t("exportPdf"))}</button>
        </div>
      </div>

      <div data-sfs-body class="min-h-[120px]"></div>

      <div data-sfs-pager class="flex flex-wrap items-center justify-between gap-3 rounded-card border border-border bg-surface px-3 py-2 text-xs text-ink-secondary">
        <div class="flex items-center gap-2">
          <select data-sfs-pagesize class="input-field min-h-[32px] w-[76px] py-1 text-xs">
            <option value="10">10</option>
            <option value="20" selected>20</option>
            <option value="50">50</option>
            <option value="100">100</option>
          </select>
          <div data-sfs-info class="tabular-nums font-medium text-ink"></div>
        </div>
        <div class="flex items-center gap-2">
          <button type="button" data-sfs-prev class="btn-secondary min-h-[32px] px-3 text-xs disabled:opacity-40 disabled:cursor-not-allowed">${esc(t("previous"))}</button>
          <span data-sfs-page-badge class="inline-flex min-h-[32px] min-w-[36px] items-center justify-center rounded-md border border-teal-600/30 bg-teal-50 dark:bg-teal-950/40 px-2.5 text-xs font-bold tabular-nums text-teal-800 dark:text-teal-300">1</span>
          <button type="button" data-sfs-next class="btn-secondary min-h-[32px] px-3 text-xs disabled:opacity-40 disabled:cursor-not-allowed">${esc(t("next"))}</button>
        </div>
      </div>
    </div>
  `;

  const searchInput = ledHost.querySelector<HTMLInputElement>("[data-sfs-search]")!;
  const pageSizeSel = ledHost.querySelector<HTMLSelectElement>("[data-sfs-pagesize]")!;
  const printBtn = ledHost.querySelector<HTMLButtonElement>("[data-sfs-print]")!;
  const excelBtn = ledHost.querySelector<HTMLButtonElement>("[data-sfs-excel]")!;
  const pdfBtn = ledHost.querySelector<HTMLButtonElement>("[data-sfs-pdf]")!;
  const bodyEl = ledHost.querySelector<HTMLElement>("[data-sfs-body]")!;
  const infoEl = ledHost.querySelector<HTMLElement>("[data-sfs-info]")!;
  const pageBadgeEl = ledHost.querySelector<HTMLElement>("[data-sfs-page-badge]")!;
  const prevBtn = ledHost.querySelector<HTMLButtonElement>("[data-sfs-prev]")!;
  const nextBtn = ledHost.querySelector<HTMLButtonElement>("[data-sfs-next]")!;

  function toRenderableStatement(st: SupplierFlatStatementDto): CustomerFlatStatementDto {
    return {
      customerId: st.supplierId,
      fromDate: st.fromDate,
      toDate: st.toDate,
      openingReceivableBalance: st.openingPayableBalance,
      openingRefundPayableBalance: st.openingRefundReceivableBalance,
      closingReceivableBalance: st.closingPayableBalance,
      closingRefundPayableBalance: st.closingRefundReceivableBalance,
      rows: st.rows,
      totalDocumentCount: st.totalDocumentCount,
      pageNumber: st.pageNumber,
      pageSize: st.pageSize
    };
  }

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
        receivableAfter: t("payableAfterCol"),
        refundAfter: t("refundRecAfterCol"),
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
        title: t("supplierStatement"),
        customerLabel: t("suppliers"),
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
      const statement = await bridge.get<SupplierFlatStatementDto>(
        `api/v1/purchasing/suppliers/ledger/flat${toQueryString({
          pageNumber,
          pageSize,
          search: searchQuery || undefined,
          supplierId: filterSupId ?? undefined,
          fromDate: filterFromDate || undefined,
          toDate: filterToDate || undefined
        })}`
      );
      lastStatement = statement;

      bodyEl.innerHTML = renderCustomerFlatStatementTableHtml(toRenderableStatement(statement), buildRenderOptions());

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
    const selectedSupplier = filterSupId ? suppliers.find((s) => s.id === filterSupId) : null;
    const supplierDisplay = selectedSupplier
      ? `${selectedSupplier.code} - ${localizedName(selectedSupplier.nameAr, selectedSupplier.nameEn)}`
      : t("allSuppliers");
    const periodDisplay = `${filterFromDate || "-"} → ${filterToDate || "-"}`;
    const html = renderCustomerFlatStatementPrintHtml(toRenderableStatement(lastStatement), supplierDisplay, periodDisplay, buildRenderOptions());
    printHtml(html, t("supplierStatement"));
  });

  excelBtn.addEventListener("click", async () => {
    try {
      await bridge.exportFile(
        `api/v1/purchasing/suppliers/ledger/export/excel${toQueryString({
          search: searchQuery || undefined,
          supplierId: filterSupId ?? undefined,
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
        `api/v1/purchasing/suppliers/ledger/export/pdf${toQueryString({
          search: searchQuery || undefined,
          supplierId: filterSupId ?? undefined,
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

  supSel.addEventListener("change", () => {
    filterSupId = supSel.value ? Number(supSel.value) : null;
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

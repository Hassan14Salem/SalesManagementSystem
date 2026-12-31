import { bridge, fetchAllPaged, formatApiError, toQueryString } from "../bridge/apiClient";
import { confirmDelete, createDataTable, esc, openModal, printHtml, showToast } from "../components/ui";
import { renderDocumentPrintHtml, renderStatementPrintHtml } from "../components/documentTemplates";
import { getLang, localizedName, t } from "../i18n/translations";
import { formatCurrencyPreview, getFinancialYearRange, getRuntimeSettings, toLocalIsoDate } from "../state/runtimeSettings";
import { syncHub } from "../state/syncHub";
import type {
  AccountStatementDto,
  BankAccountDto,
  CashTreasuryDto,
  CustomerDto,
  DocumentStatus,
  EmployeeDto,
  EmployeeIncentiveDto,
  EmployeeSalaryDto,
  FinancialExpenseCategory,
  FinancialSummaryDto,
  FinancialTransactionDirection,
  FinancialTransactionDto,
  FinancialTransactionType,
  FinancialVoucherDto,
  FinancialVoucherType,
  PagedResult,
  PaymentAccountType,
  PaymentMethod,
  SalesInvoiceDto,
  SalesRepresentativeDto,
  SalesRepresentativeIncentiveDto,
  SalesRepresentativeSalaryDto,
  SupplierDto
} from "../types";

type FinTab = "overview" | "vouchers" | "ledger" | "statements" | "salaries";

function statusBadge(status: DocumentStatus): string {
  if (status === 1) return `<span class="badge-warning">${esc(t("draft"))}</span>`;
  if (status === 2) return `<span class="badge-success">${esc(t("approved"))}</span>`;
  return `<span class="badge-danger">${esc(t("cancelled"))}</span>`;
}

function voucherTypeLabel(vt: FinancialVoucherType): string {
  switch (vt) {
    case 1: return t("voucherCustomerCollection");
    case 2: return t("voucherCustomerRefund");
    case 3: return t("voucherSupplierRefund");
    case 4: return t("voucherExpensePayment");
    case 5: return t("voucherTreasuryOpening");
    case 6: return t("voucherCustomerOpening");
    case 7: return t("voucherSupplierOpening");
    case 8: return t("voucherAdjustment");
    default: return t("voucherTransfer");
  }
}

function txTypeLabel(tt: FinancialTransactionType): string {
  switch (tt) {
    case 1: return t("voucherTreasuryOpening");
    case 2: return t("voucherCustomerCollection");
    case 3: return t("salesInvoices");
    case 4: return t("supplierPayments");
    case 5: return t("voucherExpensePayment");
    case 6: return t("voucherCustomerRefund");
    case 7: return t("voucherSupplierRefund");
    case 8:
    case 9: return t("voucherAdjustment");
    case 10: return t("voucherTransfer");
    default: return t("reversal");
  }
}

export function renderFinancialPage(container: HTMLElement): void {
  let activeTab: FinTab = "overview";

  container.innerHTML = `
    <div class="space-y-4">
      <div class="flex flex-wrap gap-2 border-b border-border pb-3">
        <button type="button" data-ftab="overview" class="btn-primary min-h-[36px] text-xs sm:text-sm">${esc(t("finOverviewTab"))}</button>
        <button type="button" data-ftab="vouchers" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("finVouchersTab"))}</button>
        <button type="button" data-ftab="ledger" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("finLedgerTab"))}</button>
        <button type="button" data-ftab="statements" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("finStatementsTab"))}</button>
        <button type="button" data-ftab="salaries" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("tabSalaries"))}</button>
      </div>
      <div data-fin-host></div>
    </div>
  `;

  const host = container.querySelector<HTMLElement>("[data-fin-host]")!;

  function updateTabs(): void {
    container.querySelectorAll<HTMLElement>("[data-ftab]").forEach((btn) => {
      const selected = btn.dataset.ftab === activeTab;
      btn.className = `${selected ? "btn-primary" : "btn-secondary"} min-h-[36px] text-xs sm:text-sm`;
    });

    const tabWrapper = document.createElement("div");
    host.replaceChildren(tabWrapper);

    if (activeTab === "overview") void renderOverviewTab(tabWrapper);
    else if (activeTab === "vouchers") void renderVouchersTab(tabWrapper);
    else if (activeTab === "ledger") void renderLedgerTab(tabWrapper);
    else if (activeTab === "statements") void renderStatementsTab(tabWrapper);
    else void renderSalariesTab(tabWrapper);
  }

  container.querySelectorAll<HTMLElement>("[data-ftab]").forEach((btn) => {
    btn.addEventListener("click", () => {
      activeTab = btn.dataset.ftab as FinTab;
      updateTabs();
    });
  });

  updateTabs();
}

async function fetchActiveBanks(): Promise<BankAccountDto[]> {
  const res = await bridge.get<PagedResult<BankAccountDto>>("api/v1/financial/bank-accounts?isActive=true&pageSize=100");
  return res.items;
}

async function renderOverviewTab(host: HTMLElement): Promise<void> {
  host.innerHTML = `<div class="space-y-5">
    <div data-fin-cards class="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4"></div>
    <div data-bank-table></div>
  </div>`;

  const cardsHost = host.querySelector<HTMLElement>("[data-fin-cards]")!;
  const bankTableHost = host.querySelector<HTMLElement>("[data-bank-table]")!;

  async function loadSummary(): Promise<void> {
    try {
      const s = await bridge.get<FinancialSummaryDto>("api/v1/financial/summary");
      const tDto = s.mainCashTreasury;
      cardsHost.innerHTML = `
        <div class="rounded-card border border-border bg-surface p-4 space-y-1">
          <div class="flex items-center justify-between gap-2">
            <span class="text-xs font-medium text-ink-secondary">${esc(localizedName(tDto.nameAr, tDto.nameEn))}</span>
            <button type="button" data-edit-treasury class="text-xs font-medium text-primary hover:underline">${esc(t("edit"))}</button>
          </div>
          <div class="text-xl font-bold text-primary">${esc(formatCurrencyPreview(tDto.currentBalance))}</div>
          <div class="text-[11px] text-ink-muted">${esc(t("singletonTreasuryNote"))}</div>
        </div>
        <div class="rounded-card border border-border bg-surface p-4 space-y-1">
          <div class="text-xs font-medium text-ink-secondary">${esc(t("totalBankBalance"))} (${s.activeBankAccountsCount})</div>
          <div class="text-xl font-bold ${s.totalBankBalance < 0 ? "text-danger" : "text-ink"}">${esc(formatCurrencyPreview(s.totalBankBalance))}</div>
          <div class="text-[11px] text-ink-muted">${esc(t("totalLiquidBalance"))}: <span class="font-semibold text-ink">${esc(formatCurrencyPreview(s.totalLiquidBalance))}</span></div>
        </div>
        <div class="rounded-card border border-border bg-surface p-4 space-y-1">
          <div class="text-xs font-medium text-ink-secondary">${esc(t("receivableBalance"))}</div>
          <div class="text-xl font-bold text-ink">${esc(formatCurrencyPreview(s.totalCustomerReceivable))}</div>
          <div class="text-[11px] text-ink-muted">${esc(t("refundPayable"))}: ${esc(formatCurrencyPreview(s.totalCustomerRefundPayable))}</div>
        </div>
        <div class="rounded-card border border-border bg-surface p-4 space-y-1">
          <div class="text-xs font-medium text-ink-secondary">${esc(t("payableBalance"))}</div>
          <div class="text-xl font-bold text-ink">${esc(formatCurrencyPreview(s.totalSupplierPayable))}</div>
          <div class="text-[11px] text-ink-muted">${esc(t("refundReceivable"))}: ${esc(formatCurrencyPreview(s.totalSupplierRefundReceivable))}</div>
        </div>
      `;

      cardsHost.querySelector("[data-edit-treasury]")?.addEventListener("click", () => {
        openTreasuryEditModal(tDto, () => void loadSummary());
      });
    } catch (err) {
      cardsHost.innerHTML = `<div class="col-span-full text-sm text-danger">${esc(formatApiError(err))}</div>`;
    }
  }

  let reloadBanks = () => {};
  const rowMap = new Map<number, BankAccountDto>();

  const table = createDataTable<BankAccountDto>({
    container: bankTableHost,
    columns: [
      { key: "code", label: t("code"), sortKey: "code", render: (r) => `<span class="font-mono text-xs">${esc(r.code)}</span>` },
      { key: "name", label: t("bankAccount"), sortKey: "name", render: (r) => esc(localizedName(r.bankNameAr, r.bankNameEn)) },
      { key: "acc", label: t("accountNumber"), render: (r) => `<span class="font-mono text-xs">${esc(r.accountNumber)}</span>` },
      { key: "branch", label: t("branchName"), render: (r) => esc(r.branchName ?? "-") },
      {
        key: "bal",
        label: t("balanceAfter"),
        sortKey: "balance",
        render: (r) => {
          const negBadge = r.currentBalance < 0 ? ` <span class="badge-danger">${esc(t("overdraftNotice"))}</span>` : "";
          return `<span class="font-semibold ${r.currentBalance < 0 ? "text-danger" : "text-ink"}">${esc(formatCurrencyPreview(r.currentBalance))}</span>${negBadge}`;
        }
      },
      {
        key: "st",
        label: t("status"),
        render: (r) => (r.isActive ? `<span class="badge-success">${esc(t("active"))}</span>` : `<span class="badge-danger">${esc(t("inactive"))}</span>`)
      },
      {
        key: "act",
        label: t("actions"),
        render: (r) => {
          rowMap.set(r.id, r);
          return `<div class="flex gap-2">
            <button type="button" data-bank-edit="${r.id}" class="text-xs font-medium text-primary hover:underline">${esc(t("edit"))}</button>
            <button type="button" data-bank-del="${r.id}" class="text-xs font-medium text-danger hover:underline">${esc(t("delete"))}</button>
          </div>`;
        }
      }
    ],
    fetchPage: (q) => bridge.get<PagedResult<BankAccountDto>>(`api/v1/financial/bank-accounts${toQueryString({ pageNumber: q.pageNumber, pageSize: q.pageSize, search: q.search, sortBy: q.sortBy, sortDescending: q.sortDescending })}`),
    onAdd: () => openBankModal(null, () => { reloadBanks(); void loadSummary(); })
  });

  reloadBanks = table.reload;

  bankTableHost.addEventListener("click", (ev) => {
    const target = ev.target as HTMLElement;
    const editBtn = target.closest<HTMLElement>("[data-bank-edit]");
    if (editBtn) {
      const row = rowMap.get(Number(editBtn.dataset.bankEdit));
      if (row) openBankModal(row, () => { reloadBanks(); void loadSummary(); });
      return;
    }

    const delBtn = target.closest<HTMLElement>("[data-bank-del]");
    if (delBtn) {
      const id = Number(delBtn.dataset.bankDel);
      confirmDelete(async () => {
        try {
          await bridge.delete(`api/v1/financial/bank-accounts/${id}`);
          showToast(t("deletedSuccess"));
          reloadBanks();
          void loadSummary();
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });
    }
  });

  await loadSummary();
}

function openTreasuryEditModal(existing: CashTreasuryDto, onSaved: () => void): void {
  openModal({
    title: `${t("edit")} - ${localizedName(existing.nameAr, existing.nameEn)}`,
    bodyHtml: `
      <form data-tr-form class="space-y-4">
        <div>
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("nameAr"))} *</label>
          <input name="nameAr" required class="input-field" value="${esc(existing.nameAr)}" />
        </div>
        <div>
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("nameEn"))} *</label>
          <input name="nameEn" required class="input-field" value="${esc(existing.nameEn)}" />
        </div>
        <div class="flex justify-end gap-2 pt-2">
          <button type="button" data-close-modal class="btn-secondary">${esc(t("cancel"))}</button>
          <button type="submit" class="btn-primary">${esc(t("save"))}</button>
        </div>
      </form>
    `,
    onMount: (body, close) => {
      body.querySelector("[data-close-modal]")?.addEventListener("click", close);
      body.querySelector<HTMLFormElement>("[data-tr-form]")!.addEventListener("submit", async (e) => {
        e.preventDefault();
        const fd = new FormData(e.currentTarget as HTMLFormElement);
        try {
          await bridge.put("api/v1/financial/treasury", {
            nameAr: String(fd.get("nameAr") ?? ""),
            nameEn: String(fd.get("nameEn") ?? ""),
            rowVersion: existing.rowVersion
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

function openBankModal(existing: BankAccountDto | null, onSaved: () => void): void {
  openModal({
    title: `${existing ? t("edit") : t("addNew")} - ${t("bankAccount")}`,
    bodyHtml: `
      <form data-bank-form class="space-y-3">
        <div class="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("code"))} *</label>
            <input name="code" required class="input-field" value="${esc(existing?.code ?? "")}" />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("accountNumber"))} *</label>
            <input name="accountNumber" required class="input-field" value="${esc(existing?.accountNumber ?? "")}" />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("nameAr"))} *</label>
            <input name="bankNameAr" required class="input-field" value="${esc(existing?.bankNameAr ?? "")}" />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("nameEn"))} *</label>
            <input name="bankNameEn" required class="input-field" value="${esc(existing?.bankNameEn ?? "")}" />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("iban"))}</label>
            <input name="iban" class="input-field" value="${esc(existing?.iban ?? "")}" />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("branchName"))}</label>
            <input name="branchName" class="input-field" value="${esc(existing?.branchName ?? "")}" />
          </div>
        </div>
        <label class="inline-flex items-center gap-2 text-xs text-ink">
          <input type="checkbox" name="isActive" ${existing?.isActive !== false ? "checked" : ""} />
          <span>${esc(t("active"))}</span>
        </label>
        <div class="flex justify-end gap-2 pt-2">
          <button type="button" data-close-modal class="btn-secondary">${esc(t("cancel"))}</button>
          <button type="submit" class="btn-primary">${esc(t("save"))}</button>
        </div>
      </form>
    `,
    onMount: (body, close) => {
      body.querySelector("[data-close-modal]")?.addEventListener("click", close);
      body.querySelector<HTMLFormElement>("[data-bank-form]")!.addEventListener("submit", async (e) => {
        e.preventDefault();
        const fd = new FormData(e.currentTarget as HTMLFormElement);
        const payload = {
          code: String(fd.get("code") ?? "").trim(),
          bankNameAr: String(fd.get("bankNameAr") ?? "").trim(),
          bankNameEn: String(fd.get("bankNameEn") ?? "").trim(),
          accountNumber: String(fd.get("accountNumber") ?? "").trim(),
          iban: String(fd.get("iban") ?? "").trim() || null,
          branchName: String(fd.get("branchName") ?? "").trim() || null,
          isActive: fd.get("isActive") === "on",
          rowVersion: existing?.rowVersion
        };
        try {
          if (existing) await bridge.put(`api/v1/financial/bank-accounts/${existing.id}`, payload);
          else await bridge.post("api/v1/financial/bank-accounts", payload);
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

async function renderVouchersTab(host: HTMLElement): Promise<void> {
  const initialFy = getFinancialYearRange(getRuntimeSettings());
  let filterType = "";
  let filterStatus = "";
  let filterFrom = initialFy.fromDate;
  let filterTo = initialFy.toDate;
  const rowMap = new Map<number, FinancialVoucherDto>();
  let reloadFn = () => {};

  const table = createDataTable<FinancialVoucherDto>({
    container: host,
    extraFiltersHtml: `
      <select data-vf-type class="input-field text-xs">
        <option value="">${esc(t("allDocTypes"))}</option>
        <option value="1">${esc(t("voucherCustomerCollection"))}</option>
        <option value="2">${esc(t("voucherCustomerRefund"))}</option>
        <option value="3">${esc(t("voucherSupplierRefund"))}</option>
        <option value="4">${esc(t("voucherExpensePayment"))}</option>
        <option value="5">${esc(t("voucherTreasuryOpening"))}</option>
        <option value="6">${esc(t("voucherCustomerOpening"))}</option>
        <option value="7">${esc(t("voucherSupplierOpening"))}</option>
        <option value="8">${esc(t("voucherAdjustment"))}</option>
        <option value="9">${esc(t("voucherTransfer"))}</option>
      </select>
      <select data-vf-status class="input-field text-xs">
        <option value="">${esc(t("allStatuses"))}</option>
        <option value="1">${esc(t("draft"))}</option>
        <option value="2">${esc(t("approved"))}</option>
        <option value="3">${esc(t("cancelled"))}</option>
      </select>
      <input type="date" data-vf-from value="${esc(filterFrom)}" class="input-field text-xs" title="${esc(t("fromDate"))}" />
      <input type="date" data-vf-to value="${esc(filterTo)}" class="input-field text-xs" title="${esc(t("toDate"))}" />
      <button type="button" data-vf-reset class="btn-secondary text-xs">${esc(t("reset"))}</button>
    `,
    bindExtraFilters: (el, triggerReload) => {
      const fromEl = el.querySelector<HTMLInputElement>("[data-vf-from]")!;
      const toEl = el.querySelector<HTMLInputElement>("[data-vf-to]")!;
      el.querySelector<HTMLSelectElement>("[data-vf-type]")!.addEventListener("change", (e) => {
        filterType = (e.target as HTMLSelectElement).value;
        triggerReload();
      });
      el.querySelector<HTMLSelectElement>("[data-vf-status]")!.addEventListener("change", (e) => {
        filterStatus = (e.target as HTMLSelectElement).value;
        triggerReload();
      });
      fromEl.addEventListener("change", (e) => {
        filterFrom = (e.target as HTMLInputElement).value;
        triggerReload();
      });
      toEl.addEventListener("change", (e) => {
        filterTo = (e.target as HTMLInputElement).value;
        triggerReload();
      });
      el.querySelector<HTMLButtonElement>("[data-vf-reset]")!.addEventListener("click", () => {
        const fy = getFinancialYearRange(getRuntimeSettings());
        filterFrom = fy.fromDate;
        filterTo = fy.toDate;
        fromEl.value = filterFrom;
        toEl.value = filterTo;
        triggerReload();
      });
    },
    columns: [
      { key: "num", label: t("voucherNumber"), sortKey: "number", render: (r) => `<span class="font-mono text-xs">${esc(r.voucherNumber)}</span>` },
      { key: "dt", label: t("docDate"), sortKey: "date", render: (r) => esc(r.voucherDate) },
      { key: "vt", label: t("voucherType"), render: (r) => esc(voucherTypeLabel(r.voucherType)) },
      {
        key: "party",
        label: t("paymentAccount"),
        render: (r) => {
          const acc = r.accountType === 2 ? localizedName(r.bankAccountNameAr ?? "", r.bankAccountNameEn ?? "") : (r.accountType === 1 ? t("mainCashTreasury") : "-");
          const party = r.customerId
            ? localizedName(r.customerNameAr ?? "", r.customerNameEn ?? "")
            : r.supplierId
            ? localizedName(r.supplierNameAr ?? "", r.supplierNameEn ?? "")
            : r.salesRepresentativeId
            ? `${t("salesRepresentative")}: ${localizedName(r.salesRepresentativeNameAr ?? "", r.salesRepresentativeNameEn ?? "")}`
            : r.employeeId
            ? `${t("employee")}: ${localizedName(r.employeeNameAr ?? "", r.employeeNameEn ?? "")}`
            : "";
          return `<div class="text-xs">${esc(acc)}${party ? `<div class="text-[11px] text-ink-muted">${esc(party)}</div>` : ""}</div>`;
        }
      },
      { key: "amt", label: t("amount"), sortKey: "amount", render: (r) => `<span class="font-semibold">${esc(formatCurrencyPreview(r.amount))}</span>` },
      { key: "desc", label: t("description"), render: (r) => `<span class="text-xs">${esc(r.description)}</span>` },
      { key: "st", label: t("status"), render: (r) => statusBadge(r.status) },
      {
        key: "act",
        label: t("actions"),
        render: (r) => {
          rowMap.set(r.id, r);
          const btns: string[] = [
            `<button type="button" data-v-print="${r.id}" class="text-xs font-medium text-ink hover:underline">🖨️ ${esc(t("printDocument"))}</button>`
          ];
          const isManagedVoucher = r.id > 0 && (!r.paymentSourceType || r.paymentSourceType === "COLLECTION_VOUCHER");
          if (isManagedVoucher && r.status === 1) {
            btns.push(`<button type="button" data-v-approve="${r.id}" class="text-xs font-medium text-success hover:underline">${esc(t("approve"))}</button>`);
            btns.push(`<button type="button" data-v-del="${r.id}" class="text-xs font-medium text-danger hover:underline">${esc(t("delete"))}</button>`);
          } else if (isManagedVoucher && r.status === 2) {
            btns.push(`<button type="button" data-v-cancel="${r.id}" class="text-xs font-medium text-danger hover:underline">${esc(t("cancelDoc"))}</button>`);
          } else if (!isManagedVoucher) {
            btns.push(`<span class="text-[11px] text-ink-muted">${esc(t("autoGenerated"))}</span>`);
          }
          return `<div class="flex items-center gap-2">${btns.join("")}</div>`;
        }
      }
    ],
    fetchPage: (q) => bridge.get<PagedResult<FinancialVoucherDto>>(`api/v1/financial/vouchers${toQueryString({ pageNumber: q.pageNumber, pageSize: q.pageSize, search: q.search, voucherType: filterType || undefined, status: filterStatus || undefined, fromDate: filterFrom || undefined, toDate: filterTo || undefined, sortBy: q.sortBy, sortDescending: q.sortDescending })}`),
    onAdd: () => void openVoucherModal(() => reloadFn()),
    onExportExcel: async (search) => {
      await bridge.exportFile(`api/v1/financial/vouchers/export/excel${toQueryString({ search, voucherType: filterType || undefined, status: filterStatus || undefined, fromDate: filterFrom || undefined, toDate: filterTo || undefined, lang: getLang() })}`);
      showToast(t("exportedSuccess"));
    },
    onExportPdf: async (search) => {
      await bridge.exportFile(`api/v1/financial/vouchers/export/pdf${toQueryString({ search, voucherType: filterType || undefined, status: filterStatus || undefined, fromDate: filterFrom || undefined, toDate: filterTo || undefined, lang: getLang() })}`);
      showToast(t("exportedSuccess"));
    }
  });

  reloadFn = table.reload;

  host.addEventListener("click", async (ev) => {
    const target = ev.target as HTMLElement;

    const printBtn = target.closest<HTMLElement>("[data-v-print]");
    if (printBtn) {
      const row = rowMap.get(Number(printBtn.dataset.vPrint));
      if (!row) return;
      const party = row.customerId
        ? localizedName(row.customerNameAr ?? "", row.customerNameEn ?? "")
        : row.supplierId
        ? localizedName(row.supplierNameAr ?? "", row.supplierNameEn ?? "")
        : row.salesRepresentativeId
        ? localizedName(row.salesRepresentativeNameAr ?? "", row.salesRepresentativeNameEn ?? "")
        : row.employeeId
        ? localizedName(row.employeeNameAr ?? "", row.employeeNameEn ?? "")
        : "";

      const printContent = renderDocumentPrintHtml({
        documentTypeTitleAr: voucherTypeLabel(row.voucherType),
        documentTypeTitleEn: voucherTypeLabel(row.voucherType),
        documentNumber: row.voucherNumber,
        documentDate: row.voucherDate,
        status: row.status === 2 ? t("approved") : row.status === 3 ? t("cancelled") : t("draft"),
        counterpartyLabelAr: row.customerId ? "بيانات العميل" : row.supplierId ? "بيانات المورد" : row.salesRepresentativeId ? "مندوب المبيعات" : row.employeeId ? "الموظف" : "الطرف المعني",
        counterpartyLabelEn: row.customerId ? "Customer Details" : row.supplierId ? "Supplier Details" : row.salesRepresentativeId ? "Sales Representative" : row.employeeId ? "Employee" : "Party Details",
        counterpartyNameAr: party || undefined,
        counterpartyNameEn: party || undefined,
        paymentReference: row.referenceNumber,
        notes: row.description,
        lines: [
          {
            code: row.voucherNumber,
            nameAr: row.description || voucherTypeLabel(row.voucherType),
            nameEn: row.description || voucherTypeLabel(row.voucherType),
            quantity: 1,
            unitPrice: row.amount,
            netAmount: row.amount
          }
        ],
        summary: {
          goodsSubtotal: row.amount,
          discountTotal: 0,
          netGoodsTotal: row.amount,
          grandTotal: row.amount,
          paidAmount: row.amount,
          remainingAmount: 0
        }
      });
      printHtml(printContent, `${row.voucherNumber} - Voucher`);
      return;
    }

    const appBtn = target.closest<HTMLElement>("[data-v-approve]");
    if (appBtn) {
      const row = rowMap.get(Number(appBtn.dataset.vApprove));
      if (!row) return;
      try {
        await bridge.post(`api/v1/financial/vouchers/${row.id}/approve`, { rowVersion: row.rowVersion });
        showToast(t("approvedSuccess"));
        reloadFn();
        syncHub.publishMultiple(["financial:changed", "sales:changed", "purchasing:changed", "dashboard:changed"]);
      } catch (err) {
        showToast(formatApiError(err), "error");
      }
      return;
    }

    const delBtn = target.closest<HTMLElement>("[data-v-del]");
    if (delBtn) {
      const id = Number(delBtn.dataset.vDel);
      confirmDelete(async () => {
        try {
          await bridge.delete(`api/v1/financial/vouchers/${id}`);
          showToast(t("deletedSuccess"));
          reloadFn();
          syncHub.publishMultiple(["financial:changed", "sales:changed", "purchasing:changed", "dashboard:changed"]);
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });
      return;
    }

    const canBtn = target.closest<HTMLElement>("[data-v-cancel]");
    if (canBtn) {
      const row = rowMap.get(Number(canBtn.dataset.vCancel));
      if (!row) return;
      openCancelModal(row, () => reloadFn());
    }
  });

  syncHub.subscribe("financial:changed", () => {
    reloadFn();
  });
}

function openCancelModal(row: FinancialVoucherDto, onCancelled: () => void): void {
  openModal({
    title: `${t("cancelDoc")} - ${row.voucherNumber}`,
    bodyHtml: `
      <form data-vc-form class="space-y-4">
        <div>
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("cancellationReason"))} *</label>
          <textarea name="reason" required rows="3" class="input-field"></textarea>
        </div>
        <div class="flex justify-end gap-2">
          <button type="button" data-close-modal class="btn-secondary">${esc(t("cancel"))}</button>
          <button type="submit" class="btn-danger">${esc(t("cancelDoc"))}</button>
        </div>
      </form>
    `,
    onMount: (body, close) => {
      body.querySelector("[data-close-modal]")?.addEventListener("click", close);
      body.querySelector<HTMLFormElement>("[data-vc-form]")!.addEventListener("submit", async (e) => {
        e.preventDefault();
        const reason = String(new FormData(e.currentTarget as HTMLFormElement).get("reason") ?? "").trim();
        try {
          await bridge.post(`api/v1/financial/vouchers/${row.id}/cancel`, { rowVersion: row.rowVersion, reason });
          showToast(t("cancelledSuccess"));
          close();
          onCancelled();
          syncHub.publishMultiple(["financial:changed", "sales:changed", "purchasing:changed", "dashboard:changed"]);
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });
    }
  });
}

async function openVoucherModal(onSaved: () => void): Promise<void> {
  const [banks, custRes, suppRes, reps, emps] = await Promise.all([
    fetchActiveBanks(),
    bridge.get<PagedResult<CustomerDto>>("api/v1/customers?pageSize=100&isActive=true"),
    bridge.get<PagedResult<SupplierDto>>("api/v1/suppliers?pageSize=100&isActive=true"),
    fetchAllPaged<SalesRepresentativeDto>("api/v1/sales-representatives?isActive=true").catch(() => [] as SalesRepresentativeDto[]),
    fetchAllPaged<EmployeeDto>("api/v1/employees?isActive=true").catch(() => [] as EmployeeDto[])
  ]);

  const customers = custRes.items;
  const suppliers = suppRes.items;
  const today = toLocalIsoDate();

  const bankOptions = banks.map((b) => `<option value="${b.id}">${esc(localizedName(b.bankNameAr, b.bankNameEn))} (${esc(b.accountNumber)})</option>`).join("");
  const custOptions = customers.map((c) => `<option value="${c.id}">${esc(c.code)} - ${esc(localizedName(c.nameAr, c.nameEn))}</option>`).join("");
  const suppOptions = suppliers.map((s) => `<option value="${s.id}">${esc(s.code)} - ${esc(localizedName(s.nameAr, s.nameEn))}</option>`).join("");
  const repOptions = reps.length > 0
    ? reps.map((r) => `<option value="${r.id}">${esc(r.code)} - ${esc(localizedName(r.nameAr, r.nameEn))}</option>`).join("")
    : `<option value="">${esc(t("empty"))}</option>`;
  const empOptions = emps.length > 0
    ? emps.map((emp) => `<option value="${emp.id}">${esc(emp.code)} - ${esc(localizedName(emp.nameAr, emp.nameEn))}</option>`).join("")
    : `<option value="">${esc(t("empty"))}</option>`;

  openModal({
    title: `${t("addNew")} - ${t("finVouchersTab")}`,
    maxWidthClass: "max-w-2xl",
    bodyHtml: `
      <form data-v-form class="space-y-4">
        <div class="grid grid-cols-1 gap-3 sm:grid-cols-3">
          <div class="sm:col-span-2">
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("voucherType"))} *</label>
            <select name="voucherType" data-v-type class="input-field text-sm">
              <option value="1">${esc(t("voucherCustomerCollection"))}</option>
              <option value="2">${esc(t("voucherCustomerRefund"))}</option>
              <option value="3">${esc(t("voucherSupplierRefund"))}</option>
              <option value="4">${esc(t("voucherExpensePayment"))}</option>
              <option value="5">${esc(t("voucherTreasuryOpening"))}</option>
              <option value="6">${esc(t("voucherCustomerOpening"))}</option>
              <option value="7">${esc(t("voucherSupplierOpening"))}</option>
              <option value="8">${esc(t("voucherAdjustment"))}</option>
              <option value="9">${esc(t("voucherTransfer"))}</option>
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("docDate"))} *</label>
            <input type="date" name="voucherDate" required class="input-field text-sm" value="${today}" />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("amount"))} *</label>
            <input type="number" name="amount" step="0.01" min="0.01" required class="input-field text-sm" />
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
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("paymentReference"))}</label>
            <input name="referenceNumber" class="input-field text-sm" />
          </div>
        </div>

        <div data-sec-primary class="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("sourceAccount"))} *</label>
            <select name="accountType" data-src-type class="input-field text-sm">
              <option value="1">${esc(t("mainCashTreasury"))}</option>
              <option value="2">${esc(t("bankAccount"))}</option>
            </select>
          </div>
          <div data-src-bank-wrap class="hidden">
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("bankAccount"))} *</label>
            <select name="bankAccountId" class="input-field text-sm">${bankOptions}</select>
          </div>
        </div>

        <div data-sec-dest class="hidden grid grid-cols-1 gap-3 sm:grid-cols-2">
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("destinationAccount"))} *</label>
            <select name="destinationAccountType" data-dst-type class="input-field text-sm">
              <option value="2">${esc(t("bankAccount"))}</option>
              <option value="1">${esc(t("mainCashTreasury"))}</option>
            </select>
          </div>
          <div data-dst-bank-wrap>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("bankAccount"))} *</label>
            <select name="destinationBankAccountId" class="input-field text-sm">${bankOptions}</select>
          </div>
        </div>

        <div data-sec-cust class="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("customers"))} *</label>
            <select name="customerId" data-v-cust class="input-field text-sm">${custOptions}</select>
          </div>
          <div data-sec-sinv>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("selectSalesInvoice"))}</label>
            <select name="salesInvoiceId" data-v-sinv class="input-field text-sm">
              <option value="">${esc(t("onAccountPayment"))}</option>
            </select>
          </div>
        </div>

        <div data-sec-supp class="hidden">
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("suppliers"))} *</label>
          <select name="supplierId" class="input-field text-sm">${suppOptions}</select>
        </div>

        <div data-sec-exp class="hidden space-y-3">
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("expenseCategory"))} *</label>
            <select name="expenseCategory" data-exp-cat class="input-field text-sm">
              <option value="1">${esc(t("expRent"))}</option>
              <option value="2">${esc(t("expUtilities"))}</option>
              <option value="3">${esc(t("expSalaries"))}</option>
              <option value="9">${esc(t("expIncentives"))}</option>
              <option value="4">${esc(t("expMarketing"))}</option>
              <option value="5">${esc(t("expMaintenance"))}</option>
              <option value="6">${esc(t("expTransport"))}</option>
              <option value="7">${esc(t("expAdmin"))}</option>
              <option value="8">${esc(t("expOther"))}</option>
            </select>
          </div>
          <div data-sec-beneficiary class="hidden grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div>
              <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("beneficiaryType"))} *</label>
              <select name="beneficiaryType" data-ben-type class="input-field text-sm">
                <option value="representative">${esc(t("salesRepCategory"))}</option>
                <option value="employee">${esc(t("employeeCategory"))}</option>
              </select>
            </div>
            <div data-ben-rep-wrap>
              <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("salesRepresentative"))} *</label>
              <select name="salesRepresentativeId" class="input-field text-sm">${repOptions}</select>
            </div>
            <div data-ben-emp-wrap class="hidden">
              <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("employee"))} *</label>
              <select name="employeeId" class="input-field text-sm">${empOptions}</select>
            </div>
          </div>
        </div>

        <div data-sec-adj class="hidden">
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("finDirection"))} *</label>
          <select name="adjustmentDirection" class="input-field text-sm">
            <option value="1">${esc(t("inflow"))}</option>
            <option value="2">${esc(t("outflow"))}</option>
          </select>
        </div>

        <div>
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("description"))} *</label>
          <input name="description" required class="input-field text-sm" />
        </div>
        <div>
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("notes"))}</label>
          <textarea name="notes" rows="2" class="input-field text-sm"></textarea>
        </div>

        <div class="flex justify-end gap-2 pt-2">
          <button type="button" data-close-modal class="btn-secondary">${esc(t("cancel"))}</button>
          <button type="submit" class="btn-primary">${esc(t("save"))}</button>
        </div>
      </form>
    `,
    onMount: (body, close) => {
      const typeSel = body.querySelector<HTMLSelectElement>("[data-v-type]")!;
      const srcTypeSel = body.querySelector<HTMLSelectElement>("[data-src-type]")!;
      const dstTypeSel = body.querySelector<HTMLSelectElement>("[data-dst-type]")!;
      const custSel = body.querySelector<HTMLSelectElement>("[data-v-cust]")!;
      const invSel = body.querySelector<HTMLSelectElement>("[data-v-sinv]")!;

      const secPrimary = body.querySelector<HTMLElement>("[data-sec-primary]")!;
      const srcBankWrap = body.querySelector<HTMLElement>("[data-src-bank-wrap]")!;
      const secDest = body.querySelector<HTMLElement>("[data-sec-dest]")!;
      const dstBankWrap = body.querySelector<HTMLElement>("[data-dst-bank-wrap]")!;
      const secCust = body.querySelector<HTMLElement>("[data-sec-cust]")!;
      const secSinv = body.querySelector<HTMLElement>("[data-sec-sinv]")!;
      const secSupp = body.querySelector<HTMLElement>("[data-sec-supp]")!;
      const secExp = body.querySelector<HTMLElement>("[data-sec-exp]")!;
      const expCatSel = body.querySelector<HTMLSelectElement>("[data-exp-cat]")!;
      const secBen = body.querySelector<HTMLElement>("[data-sec-beneficiary]")!;
      const benTypeSel = body.querySelector<HTMLSelectElement>("[data-ben-type]")!;
      const benRepWrap = body.querySelector<HTMLElement>("[data-ben-rep-wrap]")!;
      const benEmpWrap = body.querySelector<HTMLElement>("[data-ben-emp-wrap]")!;
      const secAdj = body.querySelector<HTMLElement>("[data-sec-adj]")!;

      let openInvoicesCache: SalesInvoiceDto[] = [];
      async function loadOpenInvoices(): Promise<void> {
        const cid = Number(custSel.value || 0);
        if (!cid || Number(typeSel.value) !== 1) {
          openInvoicesCache = [];
          return;
        }
        try {
          const res = await bridge.get<PagedResult<SalesInvoiceDto>>(`api/v1/sales/invoices${toQueryString({ customerId: cid, status: 2, openRemainingOnly: true, pageSize: 100 })}`);
          openInvoicesCache = res.items;
          invSel.innerHTML = `<option value="">${esc(t("onAccountPayment"))}</option>` +
            res.items.map((i) => `<option value="${i.id}">${esc(i.invoiceNumber)} (${esc(t("remainingAmount"))}: ${esc(formatCurrencyPreview(i.remainingAmount))})</option>`).join("");
        } catch {
          openInvoicesCache = [];
          invSel.innerHTML = `<option value="">${esc(t("onAccountPayment"))}</option>`;
        }
      }

      invSel.addEventListener("change", () => {
        const invId = Number(invSel.value || 0);
        const inv = openInvoicesCache.find((i) => i.id === invId);
        if (inv && inv.remainingAmount > 0) {
          const amtInput = body.querySelector<HTMLInputElement>('input[name="amount"]');
          if (amtInput) {
            amtInput.value = inv.remainingAmount.toFixed(2);
          }
        }
      });

      function syncVisibility(): void {
        const vt = Number(typeSel.value) as FinancialVoucherType;
        const needsAccount = ![6, 7].includes(vt);
        secPrimary.classList.toggle("hidden", !needsAccount);
        srcBankWrap.classList.toggle("hidden", !needsAccount || Number(srcTypeSel.value) !== 2);

        secDest.classList.toggle("hidden", vt !== 9);
        dstBankWrap.classList.toggle("hidden", vt !== 9 || Number(dstTypeSel.value) !== 2);

        secCust.classList.toggle("hidden", ![1, 2, 6].includes(vt));
        secSinv.classList.toggle("hidden", vt !== 1);
        secSupp.classList.toggle("hidden", ![3, 7].includes(vt));
        secExp.classList.toggle("hidden", vt !== 4);
        const expCat = Number(expCatSel.value);
        const needsBeneficiary = vt === 4 && (expCat === 3 || expCat === 9);
        secBen.classList.toggle("hidden", !needsBeneficiary);
        const isRepBen = benTypeSel.value === "representative";
        benRepWrap.classList.toggle("hidden", !needsBeneficiary || !isRepBen);
        benEmpWrap.classList.toggle("hidden", !needsBeneficiary || isRepBen);
        secAdj.classList.toggle("hidden", vt !== 8);
      }

      typeSel.addEventListener("change", () => { syncVisibility(); void loadOpenInvoices(); });
      srcTypeSel.addEventListener("change", syncVisibility);
      dstTypeSel.addEventListener("change", syncVisibility);
      expCatSel.addEventListener("change", syncVisibility);
      benTypeSel.addEventListener("change", syncVisibility);
      custSel.addEventListener("change", () => { void loadOpenInvoices(); });
      body.querySelector("[data-close-modal]")?.addEventListener("click", close);

      syncVisibility();
      void loadOpenInvoices();

      body.querySelector<HTMLFormElement>("[data-v-form]")!.addEventListener("submit", async (e) => {
        e.preventDefault();
        const fd = new FormData(e.currentTarget as HTMLFormElement);
        const vt = Number(fd.get("voucherType")) as FinancialVoucherType;
        const accountType = ![6, 7].includes(vt) ? (Number(fd.get("accountType")) as PaymentAccountType) : null;
        const destAccountType = vt === 9 ? (Number(fd.get("destinationAccountType")) as PaymentAccountType) : null;
        const expCat = vt === 4 ? (Number(fd.get("expenseCategory")) as FinancialExpenseCategory) : null;
        const needsBeneficiary = vt === 4 && (expCat === 3 || expCat === 9);
        const benType = String(fd.get("beneficiaryType") ?? "representative");
        const salesRepresentativeId = needsBeneficiary && benType === "representative" ? Number(fd.get("salesRepresentativeId") || 0) || null : null;
        const employeeId = needsBeneficiary && benType === "employee" ? Number(fd.get("employeeId") || 0) || null : null;

        if (needsBeneficiary && !salesRepresentativeId && !employeeId) {
          showToast(t("beneficiaryRequired"), "error");
          return;
        }

        try {
          await bridge.post("api/v1/financial/vouchers", {
            voucherType: vt,
            voucherNumber: null,
            voucherDate: String(fd.get("voucherDate") ?? today),
            amount: Number(fd.get("amount")),
            paymentMethod: Number(fd.get("paymentMethod")) as PaymentMethod,
            accountType,
            bankAccountId: accountType === 2 ? Number(fd.get("bankAccountId") || 0) || null : null,
            destinationAccountType: destAccountType,
            destinationBankAccountId: destAccountType === 2 ? Number(fd.get("destinationBankAccountId") || 0) || null : null,
            adjustmentDirection: vt === 8 ? (Number(fd.get("adjustmentDirection")) as FinancialTransactionDirection) : null,
            expenseCategory: expCat,
            customerId: [1, 2, 6].includes(vt) ? Number(fd.get("customerId")) : null,
            salesInvoiceId: vt === 1 && fd.get("salesInvoiceId") ? Number(fd.get("salesInvoiceId")) : null,
            supplierId: [3, 7].includes(vt) ? Number(fd.get("supplierId")) : null,
            referenceNumber: String(fd.get("referenceNumber") ?? "").trim() || null,
            description: String(fd.get("description") ?? "").trim(),
            notes: String(fd.get("notes") ?? "").trim() || null,
            salesRepresentativeId,
            employeeId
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

async function renderLedgerTab(host: HTMLElement): Promise<void> {
  const initialFy = getFinancialYearRange(getRuntimeSettings());
  let filterAccType = "";
  let filterDir = "";
  let filterFrom = initialFy.fromDate;
  let filterTo = initialFy.toDate;

  createDataTable<FinancialTransactionDto>({
    container: host,
    extraFiltersHtml: `
      <select data-tl-acc class="input-field text-xs">
        <option value="">${esc(t("allDocTypes"))}</option>
        <option value="1">${esc(t("mainCashTreasury"))}</option>
        <option value="2">${esc(t("bankAccount"))}</option>
      </select>
      <select data-tl-dir class="input-field text-xs">
        <option value="">${esc(t("allStatuses"))}</option>
        <option value="1">${esc(t("inflow"))}</option>
        <option value="2">${esc(t("outflow"))}</option>
      </select>
      <input type="date" data-tl-from value="${esc(filterFrom)}" class="input-field text-xs" />
      <input type="date" data-tl-to value="${esc(filterTo)}" class="input-field text-xs" />
      <button type="button" data-tl-reset class="btn-secondary text-xs">${esc(t("reset"))}</button>
    `,
    bindExtraFilters: (el, triggerReload) => {
      const fromEl = el.querySelector<HTMLInputElement>("[data-tl-from]")!;
      const toEl = el.querySelector<HTMLInputElement>("[data-tl-to]")!;
      el.querySelector<HTMLSelectElement>("[data-tl-acc]")!.addEventListener("change", (e) => {
        filterAccType = (e.target as HTMLSelectElement).value;
        triggerReload();
      });
      el.querySelector<HTMLSelectElement>("[data-tl-dir]")!.addEventListener("change", (e) => {
        filterDir = (e.target as HTMLSelectElement).value;
        triggerReload();
      });
      fromEl.addEventListener("change", (e) => {
        filterFrom = (e.target as HTMLInputElement).value;
        triggerReload();
      });
      toEl.addEventListener("change", (e) => {
        filterTo = (e.target as HTMLInputElement).value;
        triggerReload();
      });
      el.querySelector<HTMLButtonElement>("[data-tl-reset]")!.addEventListener("click", () => {
        const fy = getFinancialYearRange(getRuntimeSettings());
        filterFrom = fy.fromDate;
        filterTo = fy.toDate;
        fromEl.value = filterFrom;
        toEl.value = filterTo;
        triggerReload();
      });
    },
    columns: [
      { key: "dt", label: t("docDate"), render: (r) => esc(r.transactionDate) },
      { key: "tt", label: t("type"), render: (r) => esc(txTypeLabel(r.transactionType)) + (r.isReversal ? ` <span class="badge-danger">${esc(t("reversal"))}</span>` : "") },
      { key: "acc", label: t("paymentAccount"), render: (r) => esc(localizedName(r.accountNameAr, r.accountNameEn)) },
      { key: "party", label: t("reference"), render: (r) => `<span class="font-mono text-xs">${esc(r.referenceNumber)}</span>${r.relatedPartyNameEn ? `<div class="text-[11px] text-ink-muted">${esc(localizedName(r.relatedPartyNameAr ?? "", r.relatedPartyNameEn))}</div>` : ""}` },
      {
        key: "amt",
        label: t("amount"),
        render: (r) => `<span class="font-semibold ${r.signedAmount >= 0 ? "text-success" : "text-danger"}">${r.signedAmount >= 0 ? "+" : ""}${esc(formatCurrencyPreview(r.signedAmount))}</span>`
      },
      { key: "bal", label: t("balanceAfter"), render: (r) => `<span class="font-semibold">${esc(formatCurrencyPreview(r.balanceAfter))}</span>` },
      { key: "usr", label: t("username"), render: (r) => esc(r.username ?? "-") }
    ],
    fetchPage: (q) => bridge.get<PagedResult<FinancialTransactionDto>>(`api/v1/financial/transactions${toQueryString({ pageNumber: q.pageNumber, pageSize: q.pageSize, search: q.search, accountType: filterAccType || undefined, direction: filterDir || undefined, fromDate: filterFrom || undefined, toDate: filterTo || undefined })}`),
    onExportExcel: async (search) => {
      await bridge.exportFile(`api/v1/financial/transactions/export/excel${toQueryString({ search, accountType: filterAccType || undefined, direction: filterDir || undefined, fromDate: filterFrom || undefined, toDate: filterTo || undefined, lang: getLang() })}`);
      showToast(t("exportedSuccess"));
    },
    onExportPdf: async (search) => {
      await bridge.exportFile(`api/v1/financial/transactions/export/pdf${toQueryString({ search, accountType: filterAccType || undefined, direction: filterDir || undefined, fromDate: filterFrom || undefined, toDate: filterTo || undefined, lang: getLang() })}`);
      showToast(t("exportedSuccess"));
    }
  });
}

async function renderStatementsTab(host: HTMLElement): Promise<void> {
  const [custRes, suppRes] = await Promise.all([
    bridge.get<PagedResult<CustomerDto>>("api/v1/customers?pageSize=100"),
    bridge.get<PagedResult<SupplierDto>>("api/v1/suppliers?pageSize=100")
  ]);

  const initialFy = getFinancialYearRange(getRuntimeSettings());
  const customers = custRes.items;
  const suppliers = suppRes.items;
  let mode: "customer" | "supplier" = "customer";
  let selectedId = customers[0]?.id ?? 0;
  let fromDate = initialFy.fromDate;
  let toDate = initialFy.toDate;
  let pageNumber = 1;
  let currentStatement: AccountStatementDto | null = null;

  host.innerHTML = `
    <div class="space-y-4">
      <div class="rounded-card border border-border bg-surface p-4 flex flex-wrap items-end gap-3">
        <div>
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("type"))}</label>
          <select data-st-mode class="input-field text-xs">
            <option value="customer">${esc(t("customerStatement"))}</option>
            <option value="supplier">${esc(t("supplierStatement"))}</option>
          </select>
        </div>
        <div class="min-w-[220px]">
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("customers"))} / ${esc(t("suppliers"))}</label>
          <select data-st-party class="input-field text-xs"></select>
        </div>
        <div>
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("fromDate"))}</label>
          <input type="date" data-st-from value="${esc(fromDate)}" class="input-field text-xs" />
        </div>
        <div>
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("toDate"))}</label>
          <input type="date" data-st-to value="${esc(toDate)}" class="input-field text-xs" />
        </div>
        <div>
          <button type="button" data-st-reset class="btn-secondary min-h-[34px] text-xs">${esc(t("reset"))}</button>
        </div>
        <div class="ms-auto flex gap-2">
          <button type="button" data-st-print class="btn-secondary min-h-[34px] text-xs">🖨️ ${esc(t("printDocument"))}</button>
          <button type="button" data-st-excel class="btn-secondary min-h-[34px] text-xs">${esc(t("exportExcel"))}</button>
          <button type="button" data-st-pdf class="btn-secondary min-h-[34px] text-xs">${esc(t("exportPdf"))}</button>
        </div>
      </div>

      <div data-st-kpis class="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-5"></div>

      <div class="rounded-card border border-border bg-surface overflow-hidden">
        <div class="overflow-x-auto">
          <table class="w-full text-sm">
            <thead class="bg-surface-muted text-xs text-ink-secondary">
              <tr>
                <th class="px-4 py-2.5 text-start">${esc(t("docDate"))}</th>
                <th class="px-4 py-2.5 text-start">${esc(t("type"))}</th>
                <th class="px-4 py-2.5 text-start">${esc(t("reference"))}</th>
                <th class="px-4 py-2.5 text-end">${esc(t("debitCol"))}</th>
                <th class="px-4 py-2.5 text-end">${esc(t("creditCol"))}</th>
                <th class="px-4 py-2.5 text-end">${esc(t("runningBalance"))}</th>
                <th class="px-4 py-2.5 text-start">${esc(t("notes"))}</th>
              </tr>
            </thead>
            <tbody data-st-rows class="divide-y divide-border"></tbody>
          </table>
        </div>
        <div data-st-pager class="flex items-center justify-between border-t border-border px-4 py-2.5 text-xs text-ink-secondary"></div>
      </div>
    </div>
  `;

  const modeSel = host.querySelector<HTMLSelectElement>("[data-st-mode]")!;
  const partySel = host.querySelector<HTMLSelectElement>("[data-st-party]")!;
  const kpisEl = host.querySelector<HTMLElement>("[data-st-kpis]")!;
  const rowsEl = host.querySelector<HTMLElement>("[data-st-rows]")!;
  const pagerEl = host.querySelector<HTMLElement>("[data-st-pager]")!;

  function populateParties(): void {
    const list = mode === "customer" ? customers : suppliers;
    partySel.innerHTML = list.map((p) => `<option value="${p.id}">${esc(p.code)} - ${esc(localizedName(p.nameAr, p.nameEn))}</option>`).join("");
    selectedId = list[0]?.id ?? 0;
    if (selectedId) partySel.value = String(selectedId);
  }

  async function loadStatement(): Promise<void> {
    if (!selectedId) {
      kpisEl.innerHTML = "";
      rowsEl.innerHTML = `<tr><td colspan="7" class="px-4 py-6 text-center text-xs text-ink-muted">${esc(t("empty"))}</td></tr>`;
      return;
    }

    try {
      const endpoint = mode === "customer" ? "api/v1/financial/statements/customer" : "api/v1/financial/statements/supplier";
      const st = await bridge.get<AccountStatementDto>(`${endpoint}${toQueryString({ partyId: selectedId, fromDate: fromDate || undefined, toDate: toDate || undefined, pageNumber, pageSize: 20 })}`);
      currentStatement = st;

      const isCust = mode === "customer";
      kpisEl.innerHTML = `
        <div class="rounded-card border border-border bg-surface p-3">
          <div class="text-[11px] text-ink-muted">${esc(t("openingBalance"))}</div>
          <div class="mt-1 text-base font-bold text-ink">${esc(formatCurrencyPreview(st.openingBalance))}</div>
        </div>
        <div class="rounded-card border border-border bg-surface p-3">
          <div class="flex items-center justify-between">
            <span class="text-[11px] text-ink-muted">${esc(t("totalDebits"))}</span>
            <span class="text-[10px] text-teal-700">${isCust ? esc(t("cashAndPartialInvoices")) : esc(t("actualPayments"))}</span>
          </div>
          <div class="mt-1 text-base font-bold text-ink">${esc(formatCurrencyPreview(st.totalDebits))}</div>
        </div>
        <div class="rounded-card border border-border bg-surface p-3">
          <div class="flex items-center justify-between">
            <span class="text-[11px] text-ink-muted">${esc(t("totalCredits"))}</span>
            <span class="text-[10px] text-teal-700">${isCust ? esc(t("actualCollections")) : esc(t("cashAndPartialInvoices"))}</span>
          </div>
          <div class="mt-1 text-base font-bold text-ink">${esc(formatCurrencyPreview(st.totalCredits))}</div>
        </div>
        <div class="rounded-card border border-border bg-surface p-3">
          <div class="flex items-center justify-between">
            <span class="text-[11px] text-ink-muted">${esc(t("totalReturns"))}</span>
            <span class="text-[10px] text-amber-700">${isCust ? esc(t("deductedFromReceivable")) : esc(t("includedInDebit"))}</span>
          </div>
          <div class="mt-1 text-base font-bold text-ink">${esc(formatCurrencyPreview(st.totalReturns))}</div>
        </div>
        <div class="rounded-card border border-teal-600 bg-teal-50/50 dark:bg-teal-950/20 p-3">
          <div class="flex items-center justify-between">
            <span class="text-[11px] font-semibold text-teal-800 dark:text-teal-300">${esc(t("closingBalance"))}</span>
            <span class="text-[10px] text-teal-700 dark:text-teal-400">
              ${isCust ? (st.closingBalance >= 0 ? esc(t("customerOwesCompany")) : esc(t("companyOwesCustomer"))) : (st.closingBalance >= 0 ? esc(t("companyOwesSupplier")) : esc(t("supplierOwesCompany")))}
            </span>
          </div>
          <div class="mt-1 text-base font-bold text-teal-700 dark:text-teal-400">${esc(formatCurrencyPreview(st.closingBalance))}</div>
        </div>
      `;

      const txTypeLabel = (raw: string): string => {
        const isAr = getLang() === "ar";
        const map: Record<string, [string, string]> = {
          SalesInvoice: ["فاتورة مبيعات", "Sales Invoice"],
          InvoiceReversal: ["إلغاء فاتورة", "Invoice Reversal"],
          CustomerCollection: ["تحصيل عميل", "Customer Collection"],
          ReceiptReversal: ["إلغاء تحصيل", "Receipt Reversal"],
          SalesReturn: ["مرتجع مبيعات", "Sales Return"],
          ReturnReversal: ["إلغاء مرتجع", "Return Reversal"],
          CustomerRefund: ["رد مبلغ للعميل", "Customer Refund"],
          PurchaseInvoice: ["فاتورة مشتريات", "Purchase Invoice"],
          SupplierPayment: ["دفعة مورد", "Supplier Payment"],
          PaymentReversal: ["إلغاء دفعة", "Payment Reversal"],
          PurchaseReturn: ["مرتجع مشتريات", "Purchase Return"],
          SupplierRefund: ["استرداد من مورد", "Supplier Refund"],
          OpeningBalance: ["رصيد افتتاحي", "Opening Balance"],
          OpeningBalanceReversal: ["إلغاء رصيد افتتاحي", "Opening Balance Reversal"]
        };
        const entry = map[raw];
        return entry ? (isAr ? entry[0] : entry[1]) : raw;
      };

      const items = st.lines.items;
      rowsEl.innerHTML = items.length === 0
        ? `<tr><td colspan="7" class="px-4 py-6 text-center text-xs text-ink-muted">${esc(t("empty"))}</td></tr>`
        : items.map((l) => {
            const mainRow = `
            <tr>
              <td class="px-4 py-2 text-xs">${esc(l.transactionDateUtc.slice(0, 10))}</td>
              <td class="px-4 py-2 text-xs">${esc(txTypeLabel(l.transactionTypeLabel))}${l.isReversal ? ` <span class="badge-danger">${esc(t("reversal"))}</span>` : ""}</td>
              <td class="px-4 py-2 font-mono text-xs">${esc(l.referenceNumber)}</td>
              <td class="px-4 py-2 text-end text-xs">${l.debit > 0 ? esc(formatCurrencyPreview(l.debit)) : "-"}</td>
              <td class="px-4 py-2 text-end text-xs">${l.credit > 0 ? esc(formatCurrencyPreview(l.credit)) : "-"}</td>
              <td class="px-4 py-2 text-end font-semibold text-xs">${esc(formatCurrencyPreview(l.runningBalance))}</td>
              <td class="px-4 py-2 text-xs text-ink-secondary whitespace-normal break-words">${esc(l.notes ?? "-")}</td>
            </tr>`;
            const subRows = l.itemLines && l.itemLines.length > 0
              ? `
            <tr class="bg-surface-muted/40">
              <td colspan="7" class="px-8 py-1.5">
                <div class="text-[11px] text-ink-secondary space-y-0.5">
                  ${l.itemLines.map((il) => `
                    <div class="flex flex-wrap items-center justify-between gap-2 border-b border-border/50 last:border-b-0 py-0.5">
                      <span>• <span class="font-mono text-ink-muted">[${esc(l.referenceNumber)}]</span> <span class="font-mono">${esc(il.productCode)}</span> — ${esc(localizedName(il.productNameAr, il.productNameEn))}</span>
                      <span class="tabular-nums">
                        ${esc(getLang() === "ar" ? "الكمية" : "Qty")}: <strong>${esc(String(il.quantity))}</strong> ${esc(localizedName(il.unitNameAr, il.unitNameEn))}
                        &nbsp;|&nbsp;
                        ${esc(getLang() === "ar" ? "السعر" : "Price")}: ${esc(formatCurrencyPreview(il.unitPrice))}
                        &nbsp;|&nbsp;
                        ${esc(getLang() === "ar" ? "الإجمالي" : "Total")}: <strong>${esc(formatCurrencyPreview(il.lineTotal))}</strong>
                      </span>
                    </div>
                  `).join("")}
                </div>
              </td>
            </tr>`
              : "";
            return mainRow + subRows;
          }).join("");

      const totalPages = Math.max(1, st.lines.totalPages);
      pagerEl.innerHTML = `
        <span>${esc(t("pageOf", { page: st.lines.pageNumber, total: totalPages, count: st.lines.totalCount }))}</span>
        <div class="flex gap-2">
          <button type="button" data-st-prev ${pageNumber <= 1 ? "disabled" : ""} class="btn-secondary min-h-[30px] px-2 text-xs">${esc(t("previous"))}</button>
          <button type="button" data-st-next ${pageNumber >= totalPages ? "disabled" : ""} class="btn-secondary min-h-[30px] px-2 text-xs">${esc(t("next"))}</button>
        </div>
      `;

      pagerEl.querySelector("[data-st-prev]")?.addEventListener("click", () => { if (pageNumber > 1) { pageNumber--; void loadStatement(); } });
      pagerEl.querySelector("[data-st-next]")?.addEventListener("click", () => { if (pageNumber < totalPages) { pageNumber++; void loadStatement(); } });
    } catch (err) {
      showToast(formatApiError(err), "error");
    }
  }

  modeSel.addEventListener("change", () => {
    mode = modeSel.value as "customer" | "supplier";
    pageNumber = 1;
    populateParties();
    void loadStatement();
  });
  partySel.addEventListener("change", () => { selectedId = Number(partySel.value || 0); pageNumber = 1; void loadStatement(); });
  host.querySelector<HTMLInputElement>("[data-st-from]")!.addEventListener("change", (e) => { fromDate = (e.target as HTMLInputElement).value; pageNumber = 1; void loadStatement(); });
  host.querySelector<HTMLInputElement>("[data-st-to]")!.addEventListener("change", (e) => { toDate = (e.target as HTMLInputElement).value; pageNumber = 1; void loadStatement(); });
  host.querySelector("[data-st-reset]")?.addEventListener("click", () => {
    const fy = getFinancialYearRange(getRuntimeSettings());
    fromDate = fy.fromDate;
    toDate = fy.toDate;
    host.querySelector<HTMLInputElement>("[data-st-from]")!.value = fromDate;
    host.querySelector<HTMLInputElement>("[data-st-to]")!.value = toDate;
    pageNumber = 1;
    void loadStatement();
  });
  host.querySelector("[data-st-print]")?.addEventListener("click", () => {
    if (!selectedId || !currentStatement) return;
    const list = mode === "customer" ? customers : suppliers;
    const party = list.find((p) => p.id === selectedId);
    if (!party) return;

    const printHtmlContent = renderStatementPrintHtml({
      partyTypeAr: mode === "customer" ? "كشف حساب عميل" : "كشف حساب مورد",
      partyTypeEn: mode === "customer" ? "Customer Account Statement" : "Supplier Account Statement",
      partyName: localizedName(party.nameAr, party.nameEn),
      partyCode: party.code,
      fromDate: fromDate || undefined,
      toDate: toDate || undefined,
      openingBalance: currentStatement.openingBalance,
      totalDebits: currentStatement.totalDebits,
      totalCredits: currentStatement.totalCredits,
      totalReturns: currentStatement.totalReturns,
      closingBalance: currentStatement.closingBalance,
      lines: currentStatement.lines.items.map((l) => ({
        date: l.transactionDateUtc.slice(0, 10),
        typeLabel: l.transactionTypeLabel,
        reference: l.referenceNumber,
        debit: l.debit,
        credit: l.credit,
        balance: l.runningBalance,
        notes: l.notes,
        itemLines: l.itemLines ?? null
      }))
    });
    printHtml(printHtmlContent, `${party.code} - Statement`);
  });
  host.querySelector("[data-st-excel]")?.addEventListener("click", async () => {
    if (!selectedId) return;
    await bridge.exportFile(`api/v1/financial/statements/${mode}/export/excel${toQueryString({ partyId: selectedId, fromDate: fromDate || undefined, toDate: toDate || undefined, lang: getLang() })}`);
    showToast(t("exportedSuccess"));
  });
  host.querySelector("[data-st-pdf]")?.addEventListener("click", async () => {
    if (!selectedId) return;
    await bridge.exportFile(`api/v1/financial/statements/${mode}/export/pdf${toQueryString({ partyId: selectedId, fromDate: fromDate || undefined, toDate: toDate || undefined, lang: getLang() })}`);
    showToast(t("exportedSuccess"));
  });

  populateParties();
  await loadStatement();
}

async function renderSalariesTab(host: HTMLElement): Promise<void> {
  host.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;

  let category: "representative" | "employee" = "representative";
  let reps: SalesRepresentativeDto[] = [];
  let emps: EmployeeDto[] = [];
  let selectedRepId = 0;
  let selectedEmpId = 0;

  try {
    const [rItems, eItems] = await Promise.all([
      fetchAllPaged<SalesRepresentativeDto>("api/v1/sales-representatives?isActive=true").catch(() => [] as SalesRepresentativeDto[]),
      fetchAllPaged<EmployeeDto>("api/v1/employees?isActive=true").catch(() => [] as EmployeeDto[])
    ]);
    reps = rItems;
    emps = eItems;
    if (reps.length > 0) selectedRepId = reps[0].id;
    if (emps.length > 0) selectedEmpId = emps[0].id;
  } catch {
    reps = [];
    emps = [];
  }

  let repSalaries: SalesRepresentativeSalaryDto[] = [];
  let empSalaries: EmployeeSalaryDto[] = [];
  let repIncentives: SalesRepresentativeIncentiveDto[] = [];
  let empIncentives: EmployeeIncentiveDto[] = [];

  async function loadData(): Promise<void> {
    if (category === "representative") {
      if (selectedRepId > 0) {
        repSalaries = await bridge.get<SalesRepresentativeSalaryDto[]>(`api/v1/salaries/representatives?representativeId=${selectedRepId}`).catch(() => []);
        repIncentives = await bridge.get<SalesRepresentativeIncentiveDto[]>(`api/v1/incentives/representatives?representativeId=${selectedRepId}`).catch(() => []);
      } else {
        repSalaries = [];
        repIncentives = [];
      }
    } else {
      if (selectedEmpId > 0) {
        empSalaries = await bridge.get<EmployeeSalaryDto[]>(`api/v1/salaries/employees?employeeId=${selectedEmpId}`).catch(() => []);
        empIncentives = await bridge.get<EmployeeIncentiveDto[]>(`api/v1/incentives/employees?employeeId=${selectedEmpId}`).catch(() => []);
      } else {
        empSalaries = [];
        empIncentives = [];
      }
    }
    renderView();
  }

  function renderView(): void {
    host.innerHTML = `
      <div class="card p-5 space-y-6 bg-surface">
        <div class="flex flex-wrap items-center justify-between gap-4 border-b border-border pb-4">
          <div>
            <h2 class="text-base font-bold text-ink">${esc(t("salariesTitle"))}</h2>
            <p class="text-xs text-ink-secondary mt-0.5">${esc(t("salariesSubtitle"))}</p>
          </div>
          <div class="flex flex-wrap items-center gap-3">
            <div class="flex items-center gap-2 text-xs">
              <label class="font-medium text-ink-secondary">${esc(t("personCategory"))}:</label>
              <select data-cat-select class="input-field py-1 text-xs">
                <option value="representative" ${category === "representative" ? "selected" : ""}>${esc(t("salesRepCategory"))}</option>
                <option value="employee" ${category === "employee" ? "selected" : ""}>${esc(t("employeeCategory"))}</option>
              </select>
            </div>
            <div class="flex items-center gap-2 text-xs">
              <label class="font-medium text-ink-secondary">${category === "representative" ? esc(t("salesRepresentative")) : esc(t("employee"))}:</label>
              <select data-person-select class="input-field py-1 text-xs min-w-[200px]">
                ${category === "representative"
                  ? reps.map(r => `<option value="${r.id}" ${r.id === selectedRepId ? "selected" : ""}>${esc(localizedName(r.nameAr, r.nameEn))} (${r.code})</option>`).join("")
                  : emps.map(e => `<option value="${e.id}" ${e.id === selectedEmpId ? "selected" : ""}>${esc(localizedName(e.nameAr, e.nameEn))} (${e.code})</option>`).join("")}
              </select>
            </div>
          </div>
        </div>

        <div class="p-3 rounded-lg bg-surface-muted/50 border border-border text-xs text-ink-secondary flex items-center gap-2">
          <span>ℹ️</span>
          <span>${esc(t("compensationReadOnlyNotice"))}</span>
        </div>

        <!-- Section 1: Salaries History -->
        <div class="space-y-3">
          <div class="flex items-center justify-between">
            <h3 class="text-sm font-semibold text-ink">${esc(t("salaryRecordsTitle"))}</h3>
            ${category === "representative" && repSalaries.length > 0
              ? `<span class="badge-success">${esc(t("approved"))}: ${(repSalaries.find(s => s.isCurrent)?.monthlyBaseSalary ?? 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}</span>`
              : (category === "employee" && empSalaries.length > 0
                ? `<span class="badge-success">${esc(t("approved"))}: ${(empSalaries.find(s => s.isCurrent)?.monthlyBaseSalary ?? 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}</span>`
                : "")}
          </div>

          ${(category === "representative" ? repSalaries.length === 0 : empSalaries.length === 0)
            ? `<div class="p-6 text-center text-xs text-ink-muted border border-dashed border-border rounded-lg bg-surface-muted/20">${esc(t("noSalaryDataConfigured"))}</div>`
            : `
              <div class="overflow-x-auto border border-border rounded-lg">
                <table class="w-full text-start border-collapse text-xs">
                  <thead>
                    <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold uppercase">
                      <th class="p-2.5 text-start">${esc(t("effectiveFrom"))}</th>
                      <th class="p-2.5 text-start">${esc(t("effectiveTo"))}</th>
                      <th class="p-2.5 text-end">${esc(t("monthlyBaseSalary"))}</th>
                      <th class="p-2.5 text-center">${esc(t("status"))}</th>
                      <th class="p-2.5 text-start">${esc(t("notes"))}</th>
                    </tr>
                  </thead>
                  <tbody class="divide-y divide-border">
                    ${(category === "representative" ? repSalaries : empSalaries).map((s: any) => `
                      <tr class="hover:bg-surface-muted/40">
                        <td class="p-2.5 font-medium">${s.effectiveFromDate}</td>
                        <td class="p-2.5">${s.effectiveToDate ?? "-"}</td>
                        <td class="p-2.5 text-end font-bold text-primary">${Number(s.monthlyBaseSalary).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}</td>
                        <td class="p-2.5 text-center">${s.isCurrent ? `<span class="badge-success">${esc(t("approved"))}</span>` : `<span class="badge-warning">${esc(t("supersededAt"))}</span>`}</td>
                        <td class="p-2.5 text-ink-muted">${s.voucherNumber ? `<span class="font-semibold text-ink me-1">[${esc(s.voucherNumber)}]</span>` : ""}${esc(s.notes ?? "-")}</td>
                      </tr>
                    `).join("")}
                  </tbody>
                </table>
              </div>
            `}
        </div>

        <!-- Section 2: Incentives & Commissions -->
        <div class="space-y-3 pt-4 border-t border-border">
          <h3 class="text-sm font-semibold text-ink">${esc(t("incentivesRecordsTitle"))}</h3>
          ${(category === "representative" ? repIncentives.length === 0 : empIncentives.length === 0)
            ? `<div class="p-6 text-center text-xs text-ink-muted border border-dashed border-border rounded-lg bg-surface-muted/20">${esc(t("noIncentivesDataConfigured"))}</div>`
            : `
              <div class="overflow-x-auto border border-border rounded-lg">
                <table class="w-full text-start border-collapse text-xs">
                  <thead>
                    <tr class="border-b border-border bg-surface-muted text-ink-secondary font-semibold uppercase">
                      <th class="p-2.5 text-start">${esc(t("docDate"))}</th>
                      <th class="p-2.5 text-center">${esc(t("financialYear"))} / ${esc(t("month"))}</th>
                      <th class="p-2.5 text-end">${esc(t("amount"))}</th>
                      <th class="p-2.5 text-start">${esc(t("description"))}</th>
                      <th class="p-2.5 text-center">${esc(t("status"))}</th>
                    </tr>
                  </thead>
                  <tbody class="divide-y divide-border">
                    ${(category === "representative" ? repIncentives : empIncentives).map((inc: any) => `
                      <tr class="hover:bg-surface-muted/40">
                        <td class="p-2.5 font-medium">${inc.transactionDate}</td>
                        <td class="p-2.5 text-center">${inc.year} / ${inc.month}</td>
                        <td class="p-2.5 text-end font-bold text-success">${Number(inc.amount).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}</td>
                        <td class="p-2.5">${inc.voucherNumber ? `<span class="font-semibold text-ink me-1">[${esc(inc.voucherNumber)}]</span>` : ""}${esc(inc.description)}</td>
                        <td class="p-2.5 text-center"><span class="badge-success">${esc(inc.status)}</span></td>
                      </tr>
                    `).join("")}
                  </tbody>
                </table>
              </div>
            `}
        </div>
      </div>
    `;

    const catSelect = host.querySelector<HTMLSelectElement>("[data-cat-select]");
    const personSelect = host.querySelector<HTMLSelectElement>("[data-person-select]");

    catSelect?.addEventListener("change", () => {
      category = catSelect.value as any;
      if (category === "representative") {
        selectedRepId = reps.length > 0 ? reps[0].id : 0;
      } else {
        selectedEmpId = emps.length > 0 ? emps[0].id : 0;
      }
      void loadData();
    });

    personSelect?.addEventListener("change", () => {
      if (category === "representative") {
        selectedRepId = Number(personSelect.value);
      } else {
        selectedEmpId = Number(personSelect.value);
      }
      void loadData();
    });
  }

  await loadData();
}

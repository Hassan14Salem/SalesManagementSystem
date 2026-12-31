import { bridge, formatApiError, toQueryString } from "../bridge/apiClient";
import { confirmDelete, createDataTable, esc, openModal, showToast } from "../components/ui";
import { getLang, localizedName, t } from "../i18n/translations";
import { formatCurrencyPreview, getFinancialYearRange, getRuntimeSettings, toLocalIsoDate } from "../state/runtimeSettings";
import { formatExpensePaymentMethod, getExpenseSourceMeta } from "../utils/expenseReportHelpers";
function statusBadge(status) {
    if (status === 1)
        return `<span class="badge-warning">${esc(t("draft"))}</span>`;
    if (status === 2)
        return `<span class="badge-success">${esc(t("approved"))}</span>`;
    return `<span class="badge-danger">${esc(t("cancelled"))}</span>`;
}
function methodLabel(pm) {
    return formatExpensePaymentMethod(pm, {
        cash: t("methodCash"),
        bank: t("methodBankTransfer"),
        cheque: t("methodCheque"),
        card: t("methodCard"),
        unavailable: "-"
    });
}
export function renderExpensesPage(container) {
    let activeTab = "register";
    container.innerHTML = `
    <div class="space-y-4">
      <div class="flex flex-wrap gap-2 border-b border-border pb-3">
        <button type="button" data-etab="register" class="btn-primary min-h-[36px] text-xs sm:text-sm">${esc(t("expRegisterTab"))}</button>
        <button type="button" data-etab="categories" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("expCategoriesTab"))}</button>
        <button type="button" data-etab="report" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("expReportsTab"))}</button>
      </div>
      <div data-exp-host></div>
    </div>
  `;
    const host = container.querySelector("[data-exp-host]");
    function updateTabs() {
        container.querySelectorAll("[data-etab]").forEach((btn) => {
            const selected = btn.dataset.etab === activeTab;
            btn.className = `${selected ? "btn-primary" : "btn-secondary"} min-h-[36px] text-xs sm:text-sm`;
        });
        const wrapper = document.createElement("div");
        host.replaceChildren(wrapper);
        if (activeTab === "register")
            void renderRegisterTab(wrapper);
        else if (activeTab === "categories")
            void renderCategoriesTab(wrapper);
        else
            void renderReportTab(wrapper);
    }
    container.querySelectorAll("[data-etab]").forEach((btn) => {
        btn.addEventListener("click", () => {
            activeTab = btn.dataset.etab;
            updateTabs();
        });
    });
    updateTabs();
}
async function fetchCategories(onlyActive) {
    const qs = toQueryString({ isActive: onlyActive ? true : undefined, pageSize: 100 });
    const res = await bridge.get(`api/v1/expenses/categories${qs}`);
    return res.items;
}
async function fetchActiveBanks() {
    const res = await bridge.get("api/v1/financial/bank-accounts?isActive=true&pageSize=100");
    return res.items;
}
async function renderRegisterTab(host) {
    const categories = await fetchCategories(false);
    const initialFy = getFinancialYearRange(getRuntimeSettings());
    let fCat = "";
    let fStatus = "";
    let fMethod = "";
    let fFrom = initialFy.fromDate;
    let fTo = initialFy.toDate;
    const rowMap = new Map();
    let reloadFn = () => { };
    const catOptions = categories.map((c) => `<option value="${c.id}">${esc(localizedName(c.nameAr, c.nameEn))}</option>`).join("");
    const table = createDataTable({
        container: host,
        extraFiltersHtml: `
      <select data-ef-cat class="input-field text-xs">
        <option value="">${esc(t("allCategories"))}</option>${catOptions}
      </select>
      <select data-ef-st class="input-field text-xs">
        <option value="">${esc(t("allStatuses"))}</option>
        <option value="1">${esc(t("draft"))}</option>
        <option value="2">${esc(t("approved"))}</option>
        <option value="3">${esc(t("cancelled"))}</option>
      </select>
      <select data-ef-pm class="input-field text-xs">
        <option value="">${esc(t("allMethods"))}</option>
        <option value="1">${esc(t("methodCash"))}</option>
        <option value="2">${esc(t("methodBankTransfer"))}</option>
        <option value="3">${esc(t("methodCheque"))}</option>
        <option value="4">${esc(t("methodCard"))}</option>
      </select>
      <input type="date" data-ef-from value="${esc(fFrom)}" class="input-field text-xs" />
      <input type="date" data-ef-to value="${esc(fTo)}" class="input-field text-xs" />
      <button type="button" data-ef-reset class="btn-secondary text-xs">${esc(t("reset"))}</button>
    `,
        bindExtraFilters: (el, triggerReload) => {
            const fromEl = el.querySelector("[data-ef-from]");
            const toEl = el.querySelector("[data-ef-to]");
            el.querySelector("[data-ef-cat]").addEventListener("change", (e) => { fCat = e.target.value; triggerReload(); });
            el.querySelector("[data-ef-st]").addEventListener("change", (e) => { fStatus = e.target.value; triggerReload(); });
            el.querySelector("[data-ef-pm]").addEventListener("change", (e) => { fMethod = e.target.value; triggerReload(); });
            fromEl.addEventListener("change", (e) => { fFrom = e.target.value; triggerReload(); });
            toEl.addEventListener("change", (e) => { fTo = e.target.value; triggerReload(); });
            el.querySelector("[data-ef-reset]").addEventListener("click", () => {
                const fy = getFinancialYearRange(getRuntimeSettings());
                fFrom = fy.fromDate;
                fTo = fy.toDate;
                fromEl.value = fFrom;
                toEl.value = fTo;
                triggerReload();
            });
        },
        columns: [
            { key: "num", label: t("expenseNumber"), sortKey: "number", render: (r) => `<span class="font-mono text-xs">${esc(r.expenseNumber)}</span>` },
            { key: "dt", label: t("docDate"), sortKey: "date", render: (r) => esc(r.expenseDate) },
            { key: "cat", label: t("expenseCategory"), render: (r) => esc(localizedName(r.categoryNameAr, r.categoryNameEn)) },
            { key: "ben", label: t("beneficiary"), render: (r) => esc(r.beneficiary) },
            {
                key: "acc",
                label: t("paymentAccount"),
                render: (r) => {
                    const acc = r.accountType === 2 ? localizedName(r.bankAccountNameAr ?? "", r.bankAccountNameEn ?? "") : t("mainCashTreasury");
                    return `<div class="text-xs">${esc(acc)}<div class="text-[11px] text-ink-muted">${esc(methodLabel(r.paymentMethod))}</div></div>`;
                }
            },
            { key: "amt", label: t("amount"), sortKey: "amount", render: (r) => `<span class="font-semibold">${esc(formatCurrencyPreview(r.amount))}</span>` },
            { key: "st", label: t("status"), render: (r) => statusBadge(r.status) },
            {
                key: "act",
                label: t("actions"),
                render: (r) => {
                    rowMap.set(r.id, r);
                    const btns = [];
                    if (r.status === 1) {
                        btns.push(`<button type="button" data-e-approve="${r.id}" class="text-xs font-medium text-success hover:underline">${esc(t("approve"))}</button>`);
                        btns.push(`<button type="button" data-e-edit="${r.id}" class="text-xs font-medium text-primary hover:underline">${esc(t("edit"))}</button>`);
                        btns.push(`<button type="button" data-e-del="${r.id}" class="text-xs font-medium text-danger hover:underline">${esc(t("delete"))}</button>`);
                    }
                    else if (r.status === 2) {
                        btns.push(`<button type="button" data-e-cancel="${r.id}" class="text-xs font-medium text-danger hover:underline">${esc(t("cancelDoc"))}</button>`);
                    }
                    return `<div class="flex gap-2">${btns.join("") || "-"}</div>`;
                }
            }
        ],
        fetchPage: (q) => bridge.get(`api/v1/expenses${toQueryString({
            pageNumber: q.pageNumber,
            pageSize: q.pageSize,
            search: q.search,
            expenseCategoryId: fCat || undefined,
            status: fStatus || undefined,
            paymentMethod: fMethod || undefined,
            fromDate: fFrom || undefined,
            toDate: fTo || undefined,
            sortBy: q.sortBy,
            sortDescending: q.sortDescending
        })}`),
        onAdd: () => void openExpenseModal(null, () => reloadFn()),
        onExportExcel: async (search) => {
            await bridge.exportFile(`api/v1/expenses/export/excel${toQueryString({ search, expenseCategoryId: fCat || undefined, status: fStatus || undefined, paymentMethod: fMethod || undefined, fromDate: fFrom || undefined, toDate: fTo || undefined, lang: getLang() })}`);
            showToast(t("exportedSuccess"));
        },
        onExportPdf: async (search) => {
            await bridge.exportFile(`api/v1/expenses/export/pdf${toQueryString({ search, expenseCategoryId: fCat || undefined, status: fStatus || undefined, paymentMethod: fMethod || undefined, fromDate: fFrom || undefined, toDate: fTo || undefined, lang: getLang() })}`);
            showToast(t("exportedSuccess"));
        }
    });
    reloadFn = table.reload;
    host.addEventListener("click", async (ev) => {
        const target = ev.target;
        const appBtn = target.closest("[data-e-approve]");
        if (appBtn) {
            const row = rowMap.get(Number(appBtn.dataset.eApprove));
            if (!row)
                return;
            try {
                await bridge.post(`api/v1/expenses/${row.id}/approve`, { rowVersion: row.rowVersion });
                showToast(t("approvedSuccess"));
                reloadFn();
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
            return;
        }
        const editBtn = target.closest("[data-e-edit]");
        if (editBtn) {
            const row = rowMap.get(Number(editBtn.dataset.eEdit));
            if (row)
                void openExpenseModal(row, () => reloadFn());
            return;
        }
        const delBtn = target.closest("[data-e-del]");
        if (delBtn) {
            const id = Number(delBtn.dataset.eDel);
            confirmDelete(async () => {
                await bridge.delete(`api/v1/expenses/${id}`);
                showToast(t("deletedSuccess"));
                reloadFn();
            });
            return;
        }
        const canBtn = target.closest("[data-e-cancel]");
        if (canBtn) {
            const row = rowMap.get(Number(canBtn.dataset.eCancel));
            if (row)
                openCancelExpenseModal(row, () => reloadFn());
        }
    });
}
function openCancelExpenseModal(row, onCancelled) {
    openModal({
        title: `${t("cancelDoc")} - ${row.expenseNumber}`,
        bodyHtml: `
      <form data-ec-form class="space-y-4">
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
            body.querySelector("[data-ec-form]").addEventListener("submit", async (e) => {
                e.preventDefault();
                const reason = String(new FormData(e.currentTarget).get("reason") ?? "").trim();
                try {
                    await bridge.post(`api/v1/expenses/${row.id}/cancel`, { rowVersion: row.rowVersion, reason });
                    showToast(t("cancelledSuccess"));
                    close();
                    onCancelled();
                }
                catch (err) {
                    showToast(formatApiError(err), "error");
                }
            });
        }
    });
}
async function openExpenseModal(existing, onSaved) {
    const [categories, banks] = await Promise.all([fetchCategories(true), fetchActiveBanks()]);
    const today = toLocalIsoDate();
    const catOptions = categories.map((c) => `<option value="${c.id}" ${c.id === (existing?.expenseCategoryId ?? categories[0]?.id) ? "selected" : ""}>${esc(localizedName(c.nameAr, c.nameEn))}</option>`).join("");
    const bankOptions = banks.map((b) => `<option value="${b.id}" ${b.id === (existing?.bankAccountId ?? 0) ? "selected" : ""}>${esc(localizedName(b.bankNameAr, b.bankNameEn))} (${esc(b.accountNumber)})</option>`).join("");
    openModal({
        title: `${existing ? t("edit") : t("addNew")} - ${t("expRegisterTab")}`,
        maxWidthClass: "max-w-xl",
        bodyHtml: `
      <form data-exp-form class="space-y-3">
        <div class="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("expenseCategory"))} *</label>
            <select name="expenseCategoryId" required class="input-field text-sm">${catOptions}</select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("docDate"))} *</label>
            <input type="date" name="expenseDate" required class="input-field text-sm" value="${esc(existing?.expenseDate ?? today)}" />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("amount"))} *</label>
            <input type="number" name="amount" step="0.01" min="0.01" required class="input-field text-sm" value="${existing?.amount ?? ""}" />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("paymentMethod"))} *</label>
            <select name="paymentMethod" class="input-field text-sm">
              <option value="1" ${(existing?.paymentMethod ?? 1) === 1 ? "selected" : ""}>${esc(t("methodCash"))}</option>
              <option value="2" ${existing?.paymentMethod === 2 ? "selected" : ""}>${esc(t("methodBankTransfer"))}</option>
              <option value="3" ${existing?.paymentMethod === 3 ? "selected" : ""}>${esc(t("methodCheque"))}</option>
              <option value="4" ${existing?.paymentMethod === 4 ? "selected" : ""}>${esc(t("methodCard"))}</option>
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("paymentAccount"))} *</label>
            <select name="accountType" data-e-acc class="input-field text-sm">
              <option value="1" ${(existing?.accountType ?? 1) === 1 ? "selected" : ""}>${esc(t("mainCashTreasury"))}</option>
              <option value="2" ${existing?.accountType === 2 ? "selected" : ""}>${esc(t("bankAccount"))}</option>
            </select>
          </div>
          <div data-e-bank-wrap class="${existing?.accountType === 2 ? "" : "hidden"}">
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("bankAccount"))} *</label>
            <select name="bankAccountId" class="input-field text-sm">${bankOptions}</select>
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("beneficiary"))} *</label>
            <input name="beneficiary" required class="input-field text-sm" value="${esc(existing?.beneficiary ?? "")}" />
          </div>
          <div>
            <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("paymentReference"))}</label>
            <input name="referenceNumber" class="input-field text-sm" value="${esc(existing?.referenceNumber ?? "")}" />
          </div>
        </div>
        <div>
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("notes"))}</label>
          <textarea name="notes" rows="2" class="input-field text-sm">${esc(existing?.notes ?? "")}</textarea>
        </div>
        <div class="flex justify-end gap-2 pt-2">
          <button type="button" data-close-modal class="btn-secondary">${esc(t("cancel"))}</button>
          <button type="submit" class="btn-primary">${esc(t("save"))}</button>
        </div>
      </form>
    `,
        onMount: (body, close) => {
            const accSel = body.querySelector("[data-e-acc]");
            const bankWrap = body.querySelector("[data-e-bank-wrap]");
            accSel.addEventListener("change", () => bankWrap.classList.toggle("hidden", Number(accSel.value) !== 2));
            body.querySelector("[data-close-modal]")?.addEventListener("click", close);
            body.querySelector("[data-exp-form]").addEventListener("submit", async (e) => {
                e.preventDefault();
                const fd = new FormData(e.currentTarget);
                const accType = Number(fd.get("accountType"));
                const payload = {
                    expenseCategoryId: Number(fd.get("expenseCategoryId")),
                    expenseNumber: existing ? undefined : null,
                    expenseDate: String(fd.get("expenseDate") ?? today),
                    amount: Number(fd.get("amount")),
                    paymentMethod: Number(fd.get("paymentMethod")),
                    accountType: accType,
                    bankAccountId: accType === 2 ? Number(fd.get("bankAccountId") || 0) || null : null,
                    beneficiary: String(fd.get("beneficiary") ?? "").trim(),
                    referenceNumber: String(fd.get("referenceNumber") ?? "").trim() || null,
                    notes: String(fd.get("notes") ?? "").trim() || null,
                    rowVersion: existing?.rowVersion
                };
                try {
                    if (existing)
                        await bridge.put(`api/v1/expenses/${existing.id}`, payload);
                    else
                        await bridge.post("api/v1/expenses", payload);
                    showToast(t("savedSuccess"));
                    close();
                    onSaved();
                }
                catch (err) {
                    showToast(formatApiError(err), "error");
                }
            });
        }
    });
}
async function renderCategoriesTab(host) {
    const rowMap = new Map();
    let reloadFn = () => { };
    const table = createDataTable({
        container: host,
        columns: [
            { key: "code", label: t("code"), sortKey: "code", render: (r) => `<span class="font-mono text-xs">${esc(r.code)}</span>` },
            { key: "ar", label: t("nameAr"), sortKey: "namear", render: (r) => esc(r.nameAr) },
            { key: "en", label: t("nameEn"), sortKey: "nameen", render: (r) => esc(r.nameEn) },
            { key: "st", label: t("status"), render: (r) => (r.isActive ? `<span class="badge-success">${esc(t("active"))}</span>` : `<span class="badge-danger">${esc(t("inactive"))}</span>`) },
            {
                key: "act",
                label: t("actions"),
                render: (r) => {
                    rowMap.set(r.id, r);
                    return `<div class="flex gap-2">
            <button type="button" data-ec-edit="${r.id}" class="text-xs font-medium text-primary hover:underline">${esc(t("edit"))}</button>
            <button type="button" data-ec-del="${r.id}" class="text-xs font-medium text-danger hover:underline">${esc(t("delete"))}</button>
          </div>`;
                }
            }
        ],
        fetchPage: (q) => bridge.get(`api/v1/expenses/categories${toQueryString({ pageNumber: q.pageNumber, pageSize: q.pageSize, search: q.search, isActive: q.isActive || undefined, sortBy: q.sortBy, sortDescending: q.sortDescending })}`),
        onAdd: () => openCategoryModal(null, () => reloadFn())
    });
    reloadFn = table.reload;
    host.addEventListener("click", (ev) => {
        const target = ev.target;
        const editBtn = target.closest("[data-ec-edit]");
        if (editBtn) {
            const row = rowMap.get(Number(editBtn.dataset.ecEdit));
            if (row)
                openCategoryModal(row, () => reloadFn());
            return;
        }
        const delBtn = target.closest("[data-ec-del]");
        if (delBtn) {
            const id = Number(delBtn.dataset.ecDel);
            confirmDelete(async () => {
                await bridge.delete(`api/v1/expenses/categories/${id}`);
                showToast(t("deletedSuccess"));
                reloadFn();
            });
        }
    });
}
function openCategoryModal(existing, onSaved) {
    openModal({
        title: `${existing ? t("edit") : t("addNew")} - ${t("expCategoriesTab")}`,
        bodyHtml: `
      <form data-ecat-form class="space-y-3">
        <div>
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("code"))} *</label>
          <input name="code" required class="input-field" value="${esc(existing?.code ?? "")}" />
        </div>
        <div>
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("nameAr"))} *</label>
          <input name="nameAr" required class="input-field" value="${esc(existing?.nameAr ?? "")}" />
        </div>
        <div>
          <label class="mb-1 block text-xs font-medium text-ink-secondary">${esc(t("nameEn"))} *</label>
          <input name="nameEn" required class="input-field" value="${esc(existing?.nameEn ?? "")}" />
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
            body.querySelector("[data-ecat-form]").addEventListener("submit", async (e) => {
                e.preventDefault();
                const fd = new FormData(e.currentTarget);
                const payload = {
                    code: String(fd.get("code") ?? "").trim(),
                    nameAr: String(fd.get("nameAr") ?? "").trim(),
                    nameEn: String(fd.get("nameEn") ?? "").trim(),
                    isActive: fd.get("isActive") === "on",
                    rowVersion: existing?.rowVersion
                };
                try {
                    if (existing)
                        await bridge.put(`api/v1/expenses/categories/${existing.id}`, payload);
                    else
                        await bridge.post("api/v1/expenses/categories", payload);
                    showToast(t("savedSuccess"));
                    close();
                    onSaved();
                }
                catch (err) {
                    showToast(formatApiError(err), "error");
                }
            });
        }
    });
}
async function renderReportTab(host) {
    const [categories, banks] = await Promise.all([fetchCategories(false), fetchActiveBanks()]);
    const initialFy = getFinancialYearRange(getRuntimeSettings());
    let fromDate = initialFy.fromDate;
    let toDate = initialFy.toDate;
    let srcType = "";
    let catId = "";
    let pm = "";
    let bankId = "";
    let beneficiary = "";
    let includePurchase = true;
    let pageNumber = 1;
    host.innerHTML = `
    <div class="space-y-4">
      <div class="rounded-card border border-border bg-surface p-4 space-y-3">
        <div class="grid grid-cols-1 gap-3 sm:grid-cols-7">
          <div><label class="mb-1 block text-xs text-ink-secondary">${esc(t("fromDate"))}</label><input type="date" data-er-from value="${esc(fromDate)}" class="input-field text-xs" /></div>
          <div><label class="mb-1 block text-xs text-ink-secondary">${esc(t("toDate"))}</label><input type="date" data-er-to value="${esc(toDate)}" class="input-field text-xs" /></div>
          <div>
            <label class="mb-1 block text-xs text-ink-secondary">${esc(t("expenseSourceType"))}</label>
            <select data-er-src class="input-field text-xs">
              <option value="">${esc(t("allSources"))}</option>
              <option value="1">${esc(t("srcOperatingExpense"))}</option>
              <option value="2">${esc(t("srcExpenseVoucher"))}</option>
              <option value="3">${esc(t("srcVehicleExpense"))}</option>
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs text-ink-secondary">${esc(t("expenseCategory"))}</label>
            <select data-er-cat class="input-field text-xs">
              <option value="">${esc(t("allCategories"))}</option>
              ${categories.map((c) => `<option value="${c.id}">${esc(localizedName(c.nameAr, c.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs text-ink-secondary">${esc(t("paymentMethod"))}</label>
            <select data-er-pm class="input-field text-xs">
              <option value="">${esc(t("allMethods"))}</option>
              <option value="1">${esc(t("methodCash"))}</option>
              <option value="2">${esc(t("methodBankTransfer"))}</option>
              <option value="3">${esc(t("methodCheque"))}</option>
              <option value="4">${esc(t("methodCard"))}</option>
            </select>
          </div>
          <div>
            <label class="mb-1 block text-xs text-ink-secondary">${esc(t("bankAccount"))}</label>
            <select data-er-bank class="input-field text-xs">
              <option value="">--</option>
              ${banks.map((b) => `<option value="${b.id}">${esc(localizedName(b.bankNameAr, b.bankNameEn))}</option>`).join("")}
            </select>
          </div>
          <div><label class="mb-1 block text-xs text-ink-secondary">${esc(t("beneficiary"))}</label><input type="text" data-er-ben class="input-field text-xs" /></div>
        </div>
        <div class="flex flex-wrap items-center justify-between gap-3">
          <label class="inline-flex items-center gap-2 text-xs text-ink">
            <input type="checkbox" data-er-inc checked />
            <span>${esc(t("includePurchaseExpenses"))}</span>
          </label>
          <div class="flex gap-2">
            <button type="button" data-er-apply class="btn-primary min-h-[34px] text-xs">${esc(t("filterBtn"))}</button>
            <button type="button" data-er-reset class="btn-secondary min-h-[34px] text-xs">${esc(t("reset"))}</button>
            <button type="button" data-er-excel class="btn-secondary min-h-[34px] text-xs">${esc(t("exportExcel"))}</button>
            <button type="button" data-er-pdf class="btn-secondary min-h-[34px] text-xs">${esc(t("exportPdf"))}</button>
          </div>
        </div>
        <p class="text-[11px] text-ink-muted">${esc(t("nonDuplicationNote"))}</p>
      </div>

      <div data-er-kpis class="grid grid-cols-1 gap-3 sm:grid-cols-3"></div>
      <div data-er-body class="space-y-4"></div>
    </div>
  `;
    const kpisEl = host.querySelector("[data-er-kpis]");
    const bodyEl = host.querySelector("[data-er-body]");
    function buildParams(extra = {}) {
        return toQueryString({
            fromDate: fromDate || undefined,
            toDate: toDate || undefined,
            sourceType: srcType || undefined,
            expenseCategoryId: catId || undefined,
            paymentMethod: pm || undefined,
            bankAccountId: bankId || undefined,
            beneficiary: beneficiary || undefined,
            includePurchaseExpenses: includePurchase,
            pageNumber,
            pageSize: 20,
            ...extra
        });
    }
    async function loadReport() {
        try {
            const rpt = await bridge.get(`api/v1/expenses/report${buildParams()}`);
            kpisEl.innerHTML = `
        <div class="rounded-card border border-border bg-surface p-3"><div class="text-[11px] text-ink-muted">${esc(t("operatingExpenses"))}</div><div class="text-lg font-bold text-primary">${esc(formatCurrencyPreview(rpt.totalOperatingExpenses))}</div></div>
        <div class="rounded-card border border-border bg-surface p-3"><div class="text-[11px] text-ink-muted">${esc(t("purchaseInventoryExpenses"))}</div><div class="text-lg font-bold text-ink">${esc(formatCurrencyPreview(rpt.totalPurchaseInventoryCostExpenses))}</div></div>
        <div class="rounded-card border border-border bg-surface p-3"><div class="text-[11px] text-ink-muted">${esc(t("purchaseNonInventoryExpenses"))}</div><div class="text-lg font-bold text-ink">${esc(formatCurrencyPreview(rpt.totalPurchaseNonInventoryExpenses))}</div></div>
      `;
            bodyEl.innerHTML = `
        <div class="rounded-card border border-border bg-surface overflow-hidden">
          <div class="border-b border-border bg-surface-muted/50 px-4 py-2.5 text-xs font-semibold text-ink">${esc(t("categoryBreakdown"))}</div>
          <table class="w-full text-sm">
            <thead class="bg-surface-muted text-xs text-ink-secondary">
              <tr>
                <th class="px-4 py-2 text-start">${esc(t("expenseCategory"))}</th>
                <th class="px-4 py-2 text-end">#</th>
                <th class="px-4 py-2 text-end">${esc(t("amount"))}</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-border">
              ${rpt.categoryBreakdown.length === 0 ? `<tr><td colspan="3" class="px-4 py-4 text-center text-xs text-ink-muted">${esc(t("empty"))}</td></tr>` :
                rpt.categoryBreakdown.map((b) => `<tr><td class="px-4 py-2 text-xs">${esc(localizedName(b.categoryNameAr, b.categoryNameEn))}</td><td class="px-4 py-2 text-end text-xs">${b.count}</td><td class="px-4 py-2 text-end text-xs font-semibold">${esc(formatCurrencyPreview(b.totalAmount))}</td></tr>`).join("")}
            </tbody>
          </table>
        </div>

        <div class="rounded-card border border-border bg-surface overflow-hidden">
          <div class="border-b border-border bg-surface-muted/50 px-4 py-2.5 text-xs font-semibold text-ink">${esc(t("operatingExpenses"))} (${rpt.operatingExpenses.totalCount})</div>
          <table class="w-full text-sm">
            <thead class="bg-surface-muted text-xs text-ink-secondary">
              <tr>
                <th class="px-4 py-2 text-start">${esc(t("expenseSourceType"))}</th>
                <th class="px-4 py-2 text-start">${esc(t("expenseNumber"))}</th>
                <th class="px-4 py-2 text-start">${esc(t("docDate"))}</th>
                <th class="px-4 py-2 text-start">${esc(t("expenseCategory"))}</th>
                <th class="px-4 py-2 text-start">${esc(t("paymentAccount"))}</th>
                <th class="px-4 py-2 text-start">${esc(t("beneficiary"))}</th>
                <th class="px-4 py-2 text-end">${esc(t("amount"))}</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-border">
              ${rpt.operatingExpenses.items.length === 0 ? `<tr><td colspan="7" class="px-4 py-4 text-center text-xs text-ink-muted">${esc(t("empty"))}</td></tr>` :
                rpt.operatingExpenses.items.map((x) => {
                    const src = getExpenseSourceMeta(x.sourceType, {
                        exp: t("srcOperatingExpense"),
                        voucher: t("srcExpenseVoucher"),
                        vehicle: t("srcVehicleExpense")
                    });
                    const acc = localizedName(x.sourceAccountLabelAr ?? (x.accountType === 2 ? x.bankAccountNameAr ?? "" : x.accountType === 1 ? t("mainCashTreasury") : "-"), x.sourceAccountLabelEn ?? (x.accountType === 2 ? x.bankAccountNameEn ?? "" : x.accountType === 1 ? t("mainCashTreasury") : "-"));
                    return `<tr>
                    <td class="px-4 py-2 text-xs"><span class="inline-flex rounded px-1.5 py-0.5 text-[10px] font-semibold ${src.badgeClass}">${esc(src.label)}</span></td>
                    <td class="px-4 py-2 font-mono text-xs">${esc(x.expenseNumber)}</td>
                    <td class="px-4 py-2 text-xs">${esc(x.expenseDate)}</td>
                    <td class="px-4 py-2 text-xs">${esc(localizedName(x.categoryNameAr, x.categoryNameEn))}</td>
                    <td class="px-4 py-2 text-xs text-ink-muted">${esc(acc)} (${esc(methodLabel(x.paymentMethod))})</td>
                    <td class="px-4 py-2 text-xs">${esc(x.beneficiary)}</td>
                    <td class="px-4 py-2 text-end text-xs font-semibold">${esc(formatCurrencyPreview(x.amount))}</td>
                  </tr>`;
                }).join("")}
            </tbody>
          </table>
        </div>

        ${rpt.purchaseInvoiceExpenses.length > 0 ? `
        <div class="rounded-card border border-border bg-surface overflow-hidden">
          <div class="border-b border-border bg-surface-muted/50 px-4 py-2.5 text-xs font-semibold text-ink">${esc(t("purchaseCostSection"))}</div>
          <table class="w-full text-sm">
            <thead class="bg-surface-muted text-xs text-ink-secondary">
              <tr>
                <th class="px-4 py-2 text-start">${esc(t("invoiceNumber"))}</th>
                <th class="px-4 py-2 text-start">${esc(t("docDate"))}</th>
                <th class="px-4 py-2 text-start">${esc(t("suppliers"))}</th>
                <th class="px-4 py-2 text-start">${esc(t("description"))}</th>
                <th class="px-4 py-2 text-end">${esc(t("amount"))}</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-border">
              ${rpt.purchaseInvoiceExpenses.map((p) => `<tr><td class="px-4 py-2 font-mono text-xs">${esc(p.purchaseInvoiceNumber)}</td><td class="px-4 py-2 text-xs">${esc(p.invoiceDate)}</td><td class="px-4 py-2 text-xs">${esc(localizedName(p.supplierNameAr, p.supplierNameEn))}</td><td class="px-4 py-2 text-xs">${esc(p.description)}</td><td class="px-4 py-2 text-end text-xs font-semibold">${esc(formatCurrencyPreview(p.amount))}</td></tr>`).join("")}
            </tbody>
          </table>
        </div>` : ""}
      `;
        }
        catch (err) {
            showToast(formatApiError(err), "error");
        }
    }
    host.querySelector("[data-er-apply]")?.addEventListener("click", () => {
        fromDate = host.querySelector("[data-er-from]").value;
        toDate = host.querySelector("[data-er-to]").value;
        srcType = host.querySelector("[data-er-src]").value;
        catId = host.querySelector("[data-er-cat]").value;
        pm = host.querySelector("[data-er-pm]").value;
        bankId = host.querySelector("[data-er-bank]").value;
        beneficiary = host.querySelector("[data-er-ben]").value.trim();
        includePurchase = host.querySelector("[data-er-inc]").checked;
        pageNumber = 1;
        void loadReport();
    });
    host.querySelector("[data-er-reset]")?.addEventListener("click", () => {
        const fy = getFinancialYearRange(getRuntimeSettings());
        fromDate = fy.fromDate;
        toDate = fy.toDate;
        host.querySelector("[data-er-from]").value = fromDate;
        host.querySelector("[data-er-to]").value = toDate;
        pageNumber = 1;
        void loadReport();
    });
    host.querySelector("[data-er-excel]")?.addEventListener("click", async () => {
        await bridge.exportFile(`api/v1/expenses/report/export/excel${buildParams({ lang: getLang() })}`);
        showToast(t("exportedSuccess"));
    });
    host.querySelector("[data-er-pdf]")?.addEventListener("click", async () => {
        await bridge.exportFile(`api/v1/expenses/report/export/pdf${buildParams({ lang: getLang() })}`);
        showToast(t("exportedSuccess"));
    });
    await loadReport();
}

import { bridge, formatApiError, toQueryString } from "../bridge/apiClient";
import { bindAllIntegerQuantityInputs, createDataTable, esc, openModal, showToast } from "../components/ui";
import { getLang, localizedName, t } from "../i18n/translations";
import { formatCurrencyPreview } from "../state/runtimeSettings";
import { formatInventoryQuantity } from "../utils/quantityFormat";
const IMPORT_TYPE_NAMES = {
    1: { ar: "تصنيفات المنتجات (Categories)", en: "Product Categories" },
    2: { ar: "وحدات القياس (Units)", en: "Product Units" },
    3: { ar: "المستودعات والسيارات (Warehouses)", en: "Warehouses & Mobile Vans" },
    4: { ar: "كتالوج الأصناف والمنتجات (Products)", en: "Products Catalog" },
    5: { ar: "العملاء وبياناتهم (Customers)", en: "Customers & Receivables" },
    6: { ar: "الموردين وبياناتهم (Suppliers)", en: "Suppliers & Payables" },
    7: { ar: "أرصدة بضاعة أول المدة (Inventory Stock)", en: "Inventory Opening Stock" },
    8: { ar: "الأرصدة الافتتاحية المالية (Financial Balances)", en: "Financial Opening Balances" }
};
function importStatusBadge(status) {
    switch (status) {
        case 1:
            return `<span class="inline-flex rounded-full bg-success-soft px-2.5 py-0.5 text-xs font-medium text-success">${esc(t("statusCompleted"))}</span>`;
        case 2:
            return `<span class="inline-flex rounded-full bg-amber-50 px-2.5 py-0.5 text-xs font-medium text-amber-700">${esc(t("statusPartial"))}</span>`;
        case 3:
            return `<span class="inline-flex rounded-full bg-danger-soft px-2.5 py-0.5 text-xs font-medium text-danger">${esc(t("statusFailed"))}</span>`;
        default:
            return `<span class="inline-flex rounded-full bg-surface-muted px-2.5 py-0.5 text-xs font-medium text-ink-secondary">${esc(t("statusPending"))}</span>`;
    }
}
function docStatusBadge(status) {
    if (status === 1)
        return `<span class="inline-flex rounded-full bg-surface-muted px-2.5 py-0.5 text-xs font-medium text-ink-secondary">${esc(t("draft"))}</span>`;
    if (status === 2)
        return `<span class="inline-flex rounded-full bg-success-soft px-2.5 py-0.5 text-xs font-medium text-success">${esc(t("approved"))}</span>`;
    return `<span class="inline-flex rounded-full bg-danger-soft px-2.5 py-0.5 text-xs font-medium text-danger">${esc(t("cancelled"))}</span>`;
}
export function renderOpeningBalancesPage(container) {
    let activeTab = "dashboard";
    container.innerHTML = `
    <div class="space-y-4">
      <div class="flex flex-wrap items-center justify-between gap-3 border-b border-border pb-3">
        <div>
          <h2 class="text-lg font-bold text-ink">${esc(t("openingBalancesTitle"))}</h2>
          <p class="text-xs text-ink-muted mt-0.5">${esc(t("selectImportTypeHelp"))}</p>
        </div>
        <div class="flex flex-wrap gap-2">
          <button type="button" data-otab="dashboard" class="btn-primary min-h-[36px] text-xs sm:text-sm">${esc(t("openingDashboardTab"))}</button>
          <button type="button" data-otab="excelImport" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("excelImportTab"))}</button>
          <button type="button" data-otab="inventoryOpening" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("inventoryOpeningTab"))}</button>
          <button type="button" data-otab="financialOpening" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("financialOpeningTab"))}</button>
          <button type="button" data-otab="history" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("importHistoryTab"))}</button>
        </div>
      </div>
      <div data-otab-content></div>
    </div>
  `;
    const host = container.querySelector("[data-otab-content]");
    function updateTabs() {
        container.querySelectorAll("[data-otab]").forEach((btn) => {
            const selected = btn.dataset.otab === activeTab;
            btn.className = `${selected ? "btn-primary" : "btn-secondary"} min-h-[36px] text-xs sm:text-sm`;
        });
        if (activeTab === "dashboard")
            void renderDashboardTab(host, switchTab);
        else if (activeTab === "excelImport")
            void renderExcelImportTab(host);
        else if (activeTab === "inventoryOpening")
            void renderInventoryOpeningTab(host);
        else if (activeTab === "financialOpening")
            void renderFinancialOpeningTab(host);
        else
            void renderHistoryTab(host);
    }
    function switchTab(tab) {
        activeTab = tab;
        updateTabs();
    }
    container.querySelectorAll("[data-otab]").forEach((btn) => {
        btn.addEventListener("click", () => {
            activeTab = btn.dataset.otab;
            updateTabs();
        });
    });
    updateTabs();
}
async function renderDashboardTab(host, switchTab) {
    host.innerHTML = `<div class="p-10 text-center text-sm text-ink-muted">${esc(t("loading"))}</div>`;
    try {
        const summary = await bridge.get("api/v1/opening-balances/summary");
        host.innerHTML = `
      <div class="space-y-6">
        <div class="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
          <!-- Main Warehouse Stock -->
          <div class="card p-5 border-l-4 border-l-primary bg-surface flex flex-col justify-between shadow-sm">
            <div class="flex items-center justify-between">
              <span class="text-xs font-semibold uppercase tracking-wider text-ink-muted">${esc(t("mainWhStockVal"))}</span>
              <span class="rounded bg-primary-soft px-2 py-1 text-xs font-bold text-primary">${summary.inventoryMainProductCount} ${esc(t("products"))}</span>
            </div>
            <div class="mt-4">
              <div class="text-2xl font-bold text-ink">${esc(formatCurrencyPreview(summary.inventoryMainTotalValue))}</div>
              <p class="text-xs text-ink-muted mt-1">${getLang() === "ar" ? "قيمة المخزون المقيم بمتوسط التكلفة المرجح" : "Evaluated stock at moving weighted average cost"}</p>
            </div>
          </div>

          <!-- Sub Warehouses Stock -->
          <div class="card p-5 border-l-4 border-l-indigo-500 bg-surface flex flex-col justify-between shadow-sm">
            <div class="flex items-center justify-between">
              <span class="text-xs font-semibold uppercase tracking-wider text-ink-muted">${esc(t("subWhStockVal"))}</span>
              <span class="rounded bg-indigo-50 px-2 py-1 text-xs font-bold text-indigo-700">${summary.inventorySubProductCount} ${esc(t("products"))}</span>
            </div>
            <div class="mt-4">
              <div class="text-2xl font-bold text-ink">${esc(formatCurrencyPreview(summary.inventorySubTotalValue))}</div>
              <p class="text-xs text-ink-muted mt-1">${getLang() === "ar" ? "المستودعات الفرعية وسيارات التوزيع" : "Branch warehouses and mobile van floats"}</p>
            </div>
          </div>

          <!-- Customer Receivables -->
          <div class="card p-5 border-l-4 border-l-emerald-500 bg-surface flex flex-col justify-between shadow-sm">
            <div class="flex items-center justify-between">
              <span class="text-xs font-semibold uppercase tracking-wider text-ink-muted">${esc(t("custOpeningReceivables"))}</span>
              <span class="rounded bg-emerald-50 px-2 py-1 text-xs font-bold text-emerald-700">${summary.customerReceivableCount} ${esc(t("customers"))}</span>
            </div>
            <div class="mt-4">
              <div class="text-2xl font-bold text-ink">${esc(formatCurrencyPreview(summary.customerReceivableTotal))}</div>
              <p class="text-xs text-ink-muted mt-1">${getLang() === "ar" ? "إجمالي الأرصدة المدينة للعملاء أول المدة" : "Total opening receivables due from customers"}</p>
            </div>
          </div>

          <!-- Supplier Payables -->
          <div class="card p-5 border-l-4 border-l-amber-500 bg-surface flex flex-col justify-between shadow-sm">
            <div class="flex items-center justify-between">
              <span class="text-xs font-semibold uppercase tracking-wider text-ink-muted">${esc(t("suppOpeningPayables"))}</span>
              <span class="rounded bg-amber-50 px-2 py-1 text-xs font-bold text-amber-700">${summary.supplierPayableCount} ${esc(t("suppliers"))}</span>
            </div>
            <div class="mt-4">
              <div class="text-2xl font-bold text-ink">${esc(formatCurrencyPreview(summary.supplierPayableTotal))}</div>
              <p class="text-xs text-ink-muted mt-1">${getLang() === "ar" ? "إجمالي الأرصدة الدائنة للموردين أول المدة" : "Total opening payables due to suppliers"}</p>
            </div>
          </div>

          <!-- Cash Treasury -->
          <div class="card p-5 border-l-4 border-l-teal-500 bg-surface flex flex-col justify-between shadow-sm">
            <div class="flex items-center justify-between">
              <span class="text-xs font-semibold uppercase tracking-wider text-ink-muted">${esc(t("treasuryOpeningFloat"))}</span>
              <span class="rounded bg-teal-50 px-2 py-1 text-xs font-bold text-teal-700">${esc(t("cashTreasury"))}</span>
            </div>
            <div class="mt-4">
              <div class="text-2xl font-bold text-ink">${esc(formatCurrencyPreview(summary.cashTreasuryTotal))}</div>
              <p class="text-xs text-ink-muted mt-1">${getLang() === "ar" ? "رصيد نقدية الخزينة الرئيسية في بدء التشغيل" : "Cash in safe opening balance"}</p>
            </div>
          </div>

          <!-- Bank Accounts -->
          <div class="card p-5 border-l-4 border-l-cyan-500 bg-surface flex flex-col justify-between shadow-sm">
            <div class="flex items-center justify-between">
              <span class="text-xs font-semibold uppercase tracking-wider text-ink-muted">${esc(t("bankOpeningTotal"))}</span>
              <span class="rounded bg-cyan-50 px-2 py-1 text-xs font-bold text-cyan-700">${summary.bankAccountCount} ${esc(t("bankAccount"))}</span>
            </div>
            <div class="mt-4">
              <div class="text-2xl font-bold text-ink">${esc(formatCurrencyPreview(summary.bankAccountTotal))}</div>
              <p class="text-xs text-ink-muted mt-1">${getLang() === "ar" ? "إجمالي الأرصدة الافتتاحية بالحسابات البنكية" : "Total opening bank account deposits"}</p>
            </div>
          </div>
        </div>

        <!-- Quick Action Shortcuts -->
        <div class="card p-6 bg-surface space-y-4">
          <h3 class="text-sm font-bold text-ink">${getLang() === "ar" ? "إجراءات التجهيز والبدء السريع" : "Quick Setup Actions"}</h3>
          <div class="grid grid-cols-1 sm:grid-cols-3 gap-3">
            <button type="button" data-act="import" class="rounded-card border border-border p-4 text-start hover:border-primary hover:bg-primary-soft/10 transition-all flex flex-col gap-1">
              <div class="font-bold text-sm text-primary">📥 ${esc(t("excelImportTab"))}</div>
              <p class="text-xs text-ink-muted">${getLang() === "ar" ? "تحميل القوالب واستيراد ملفات إكسل للأصناف والعملاء والمخزون" : "Download templates and import master data & opening balances"}</p>
            </button>
            <button type="button" data-act="inv-opening" class="rounded-card border border-border p-4 text-start hover:border-primary hover:bg-primary-soft/10 transition-all flex flex-col gap-1">
              <div class="font-bold text-sm text-ink">📦 ${esc(t("inventoryOpeningTab"))}</div>
              <p class="text-xs text-ink-muted">${getLang() === "ar" ? "تسجيل بضاعة أول المدة لمستودع رئيسي أو سيارة مندوب يدوياً" : "Enter opening stock quantities and costs per warehouse manually"}</p>
            </button>
            <button type="button" data-act="fin-opening" class="rounded-card border border-border p-4 text-start hover:border-primary hover:bg-primary-soft/10 transition-all flex flex-col gap-1">
              <div class="font-bold text-sm text-ink">💵 ${esc(t("financialOpeningTab"))}</div>
              <p class="text-xs text-ink-muted">${getLang() === "ar" ? "تسجيل رصيد افتتاحي لعميل أو مورد أو خزينة أو بنك" : "Enter customer receivables, supplier payables, safe float, or bank balance"}</p>
            </button>
          </div>
        </div>
      </div>
    `;
        host.querySelector("[data-act='import']")?.addEventListener("click", () => switchTab("excelImport"));
        host.querySelector("[data-act='inv-opening']")?.addEventListener("click", () => switchTab("inventoryOpening"));
        host.querySelector("[data-act='fin-opening']")?.addEventListener("click", () => switchTab("financialOpening"));
    }
    catch (err) {
        host.innerHTML = `<div class="card p-6 text-center text-danger text-sm">${esc(formatApiError(err))}</div>`;
    }
}
async function renderExcelImportTab(host) {
    let selectedType = 4; // Default: Products Catalog
    let selectedFile = null;
    let fileBase64 = "";
    let previewData = null;
    let isValidating = false;
    let isCommitting = false;
    function renderView() {
        host.innerHTML = `
      <div class="space-y-6">
        <!-- Step 1: Dataset Selection & Template Download -->
        <div class="card p-5 bg-surface space-y-4">
          <div class="flex flex-wrap items-center justify-between gap-4">
            <div>
              <label class="block text-xs font-semibold uppercase text-ink-muted mb-1">${esc(t("chooseImportType"))}</label>
              <select data-type-select class="input-field min-w-[280px]">
                ${[1, 2, 3, 4, 5, 6, 7, 8]
            .map((type) => `
                    <option value="${type}" ${type === selectedType ? "selected" : ""}>
                      ${esc(getLang() === "ar" ? IMPORT_TYPE_NAMES[type].ar : IMPORT_TYPE_NAMES[type].en)}
                    </option>`)
            .join("")}
              </select>
            </div>
            <div class="flex items-end">
              <button type="button" data-download-template class="btn-secondary min-h-[38px] flex items-center gap-2">
                <span>⬇</span>
                <span>${esc(t("downloadTemplate"))}</span>
              </button>
            </div>
          </div>
          <p class="text-xs text-ink-muted bg-surface-muted/50 p-3 rounded-control border border-border">
            ℹ️ ${esc(t("selectImportTypeHelp"))}
          </p>
        </div>

        <!-- Step 2: Upload File & Preview Validation -->
        <div class="card p-5 bg-surface space-y-4">
          <h3 class="text-sm font-bold text-ink">${esc(t("uploadExcelFile"))}</h3>
          
          <div class="border-2 border-dashed border-border rounded-control p-6 text-center bg-surface-muted/20 hover:border-primary transition-colors cursor-pointer" data-drop-zone>
            <input type="file" data-file-input accept=".xlsx" class="hidden" />
            <div class="flex flex-col items-center gap-2 pointer-events-none">
              <div class="text-3xl">📊</div>
              <div class="text-sm font-medium text-ink">
                ${selectedFile ? esc(selectedFile.name) : (getLang() === "ar" ? "اضغط هنا لاختيار ملف إكسل (.xlsx) أو اسحبه إلى هنا" : "Click to select an Excel file (.xlsx) or drag & drop")}
              </div>
              <div class="text-xs text-ink-muted">
                ${selectedFile ? `${(selectedFile.size / 1024).toFixed(1)} KB` : (getLang() === "ar" ? "يدعم ملفات .xlsx القياسية فقط" : "Standard .xlsx format only")}
              </div>
            </div>
          </div>

          <div class="flex justify-end gap-3">
            <button type="button" data-validate-btn class="btn-primary" ${!selectedFile || isValidating ? "disabled" : ""}>
              ${isValidating ? esc(t("loading")) : esc(t("previewAndValidate"))}
            </button>
          </div>
        </div>

        <!-- Step 3: Preview Grid & Commit -->
        ${previewData
            ? `
          <div class="card overflow-hidden bg-surface space-y-4 p-5">
            <div class="flex flex-wrap items-center justify-between gap-3 border-b border-border pb-4">
              <div>
                <h3 class="text-base font-bold text-ink">${esc(t("validationStatus"))}</h3>
                <div class="flex items-center gap-2 mt-1">
                  <span class="rounded bg-surface-muted px-2.5 py-0.5 text-xs font-semibold text-ink-secondary">${esc(t("totalRows"))}: ${previewData.totalRows}</span>
                  <span class="rounded bg-success-soft px-2.5 py-0.5 text-xs font-semibold text-success">${esc(t("validRows"))}: ${previewData.validRows}</span>
                  <span class="rounded ${previewData.errorRows > 0 ? "bg-danger-soft text-danger" : "bg-surface-muted text-ink-secondary"} px-2.5 py-0.5 text-xs font-semibold">${esc(t("invalidRows"))}: ${previewData.errorRows}</span>
                </div>
              </div>
              <div>
                <button type="button" data-commit-btn class="btn-primary flex items-center gap-2" ${!previewData.canCommit || isCommitting ? "disabled" : ""}>
                  <span>✓</span>
                  <span>${isCommitting ? esc(t("loading")) : esc(t("confirmCommit"))}</span>
                </button>
              </div>
            </div>

            ${!previewData.canCommit
                ? `
              <div class="rounded-control bg-danger-soft border border-red-200 p-3 text-xs font-medium text-danger">
                ⚠️ ${getLang() === "ar" ? "يوجد أخطاء في بعض الصفوف. يجب تصحيح الأخطاء في ملف الإكسل ثم إعادة رفعه للمتابعة." : "Errors detected in one or more rows. Please fix them in Excel and re-upload before committing."}
              </div>`
                : `
              <div class="rounded-control bg-success-soft border border-emerald-200 p-3 text-xs font-medium text-success">
                ✅ ${getLang() === "ar" ? "تم التحقق بنجاح من جميع الصفوف! يمكنك الآن اعتماد وحفظ البيانات آلياً." : "All rows passed validation! You can now commit and create records atomically."}
              </div>`}

            <div class="overflow-x-auto max-h-[500px]">
              <table class="w-full text-start border-collapse text-xs">
                <thead class="sticky top-0 bg-surface-muted border-b border-border text-ink-secondary uppercase">
                  <tr>
                    <th class="px-3 py-2 text-start">${esc(t("rowNumber"))}</th>
                    <th class="px-3 py-2 text-start">${esc(t("validationStatus"))}</th>
                    <th class="px-3 py-2 text-start">${esc(t("errors"))}</th>
                    <th class="px-3 py-2 text-start">${getLang() === "ar" ? "بيانات الصف" : "Row Data"}</th>
                  </tr>
                </thead>
                <tbody class="divide-y divide-border">
                  ${previewData.rows
                .map((r) => `
                    <tr class="hover:bg-surface-muted/30 ${r.isValid ? "" : "bg-red-50/30"}">
                      <td class="px-3 py-2 font-mono font-medium align-top">${r.rowNumber}</td>
                      <td class="px-3 py-2 align-top">
                        ${r.isValid ? `<span class="inline-flex rounded-full bg-success-soft px-2 py-0.5 text-[11px] font-bold text-success">✓ ${esc(t("statusCompleted"))}</span>` : `<span class="inline-flex rounded-full bg-danger-soft px-2 py-0.5 text-[11px] font-bold text-danger">✕ ${esc(t("statusFailed"))}</span>`}
                      </td>
                      <td class="px-3 py-2 align-top">
                        ${r.errors.length > 0
                ? `<div class="space-y-1">
                                ${r.errors.map((e) => `<div class="text-danger font-medium"><span class="font-bold underline">${esc(e.column)}:</span> ${esc(e.message)}</div>`).join("")}
                              </div>`
                : `<span class="text-ink-muted">-</span>`}
                      </td>
                      <td class="px-3 py-2 align-top text-ink-secondary">
                        <div class="font-mono text-[11px] max-w-xl truncate" title="${esc(JSON.stringify(r.data))}">
                          ${esc(formatRowDataPreview(r.data))}
                        </div>
                      </td>
                    </tr>`)
                .join("")}
                </tbody>
              </table>
            </div>
          </div>`
            : ""}
      </div>
    `;
        // Bind event handlers
        const typeSelect = host.querySelector("[data-type-select]");
        typeSelect?.addEventListener("change", () => {
            selectedType = Number(typeSelect.value);
            selectedFile = null;
            fileBase64 = "";
            previewData = null;
            renderView();
        });
        host.querySelector("[data-download-template]")?.addEventListener("click", async () => {
            try {
                await bridge.exportFile(`api/v1/import/template/${selectedType}`);
                showToast(t("exportedSuccess"));
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        });
        const dropZone = host.querySelector("[data-drop-zone]");
        const fileInput = host.querySelector("[data-file-input]");
        dropZone?.addEventListener("click", () => fileInput?.click());
        dropZone?.addEventListener("dragover", (e) => {
            e.preventDefault();
            dropZone.classList.add("border-primary");
        });
        dropZone?.addEventListener("dragleave", () => {
            dropZone.classList.remove("border-primary");
        });
        dropZone?.addEventListener("drop", (e) => {
            e.preventDefault();
            dropZone.classList.remove("border-primary");
            if (e.dataTransfer?.files?.[0]) {
                handleFileSelect(e.dataTransfer.files[0]);
            }
        });
        fileInput?.addEventListener("change", () => {
            if (fileInput.files?.[0]) {
                handleFileSelect(fileInput.files[0]);
            }
        });
        host.querySelector("[data-validate-btn]")?.addEventListener("click", async () => {
            if (!selectedFile || !fileBase64)
                return;
            isValidating = true;
            renderView();
            try {
                const resp = await bridge.post(`api/v1/import/preview-json/${selectedType}`, {
                    fileName: selectedFile.name,
                    base64Content: fileBase64
                });
                previewData = resp;
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
            finally {
                isValidating = false;
                renderView();
            }
        });
        host.querySelector("[data-commit-btn]")?.addEventListener("click", () => {
            if (!previewData || !previewData.canCommit || !selectedFile)
                return;
            openModal({
                title: t("confirmCommit"),
                maxWidthClass: "max-w-md",
                bodyHtml: `
          <div class="space-y-4">
            <p class="text-sm text-ink-secondary leading-relaxed">${esc(t("commitConfirmationPrompt"))}</p>
            <div class="p-3 bg-surface-muted rounded-control border border-border text-xs space-y-1">
              <div><strong>${esc(t("chooseImportType"))}:</strong> ${esc(getLang() === "ar" ? IMPORT_TYPE_NAMES[selectedType].ar : IMPORT_TYPE_NAMES[selectedType].en)}</div>
              <div><strong>${esc(t("fileName"))}:</strong> ${esc(selectedFile.name)}</div>
              <div><strong>${esc(t("validRows"))}:</strong> ${previewData.validRows}</div>
            </div>
            <div class="flex justify-end gap-3 pt-2">
              <button type="button" data-cancel class="btn-secondary">${esc(t("cancel"))}</button>
              <button type="button" data-do-commit class="btn-primary">${esc(t("confirmCommit"))}</button>
            </div>
          </div>
        `,
                onMount: (modalEl, closeModal) => {
                    modalEl.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
                    const btn = modalEl.querySelector("[data-do-commit]");
                    btn?.addEventListener("click", async () => {
                        btn.disabled = true;
                        try {
                            const rowsToCommit = previewData.rows.map((r) => r.data);
                            const payload = {
                                importType: selectedType,
                                fileName: selectedFile.name,
                                rowsJson: JSON.stringify(rowsToCommit)
                            };
                            const result = await bridge.post("api/v1/import/commit", payload);
                            closeModal();
                            showToast(result.message || t("savedSuccess"));
                            selectedFile = null;
                            fileBase64 = "";
                            previewData = null;
                            renderView();
                        }
                        catch (err) {
                            showToast(formatApiError(err), "error");
                            btn.disabled = false;
                        }
                    });
                }
            });
        });
    }
    function handleFileSelect(file) {
        if (!file.name.toLowerCase().endsWith(".xlsx")) {
            showToast("Only .xlsx files are supported.", "error");
            return;
        }
        selectedFile = file;
        const reader = new FileReader();
        reader.onload = () => {
            const dataUrl = String(reader.result ?? "");
            const comma = dataUrl.indexOf(",");
            fileBase64 = comma >= 0 ? dataUrl.slice(comma + 1) : dataUrl;
            previewData = null;
            renderView();
        };
        reader.readAsDataURL(file);
    }
    function formatRowDataPreview(data) {
        if (!data || typeof data !== "object")
            return String(data ?? "");
        const parts = [];
        for (const [k, v] of Object.entries(data)) {
            if (v !== undefined && v !== null && v !== "") {
                parts.push(`${k}: ${v}`);
            }
        }
        return parts.slice(0, 5).join(" | ");
    }
    renderView();
}
async function renderInventoryOpeningTab(host) {
    host.innerHTML = `
    <div class="space-y-4">
      <div class="flex items-center justify-between">
        <div>
          <h3 class="text-base font-bold text-ink">${esc(t("inventoryOpeningTab"))}</h3>
          <p class="text-xs text-ink-muted">${getLang() === "ar" ? "سندات بضاعة أول المدة المعتمدة للمستودعات والسيارات" : "Approved inventory opening stock documents"}</p>
        </div>
        <button type="button" data-add-inv-opening class="btn-primary">+ ${esc(t("addNew"))}</button>
      </div>
      <div data-inv-table></div>
    </div>
  `;
    const tableContainer = host.querySelector("[data-inv-table]");
    const addBtn = host.querySelector("[data-add-inv-opening]");
    const dataTable = createDataTable({
        container: tableContainer,
        columns: [
            { key: "num", label: t("docNumber"), render: (r) => `<span class="font-mono font-bold text-primary">${esc(r.documentNumber)}</span>` },
            { key: "date", label: t("docDate"), render: (r) => esc(r.documentDate.slice(0, 10)) },
            { key: "wh", label: t("warehouse"), render: (r) => esc(localizedName(r.warehouseNameAr, r.warehouseNameEn)) },
            { key: "lines", label: t("lineCount"), render: (r) => esc(r.lineCount) },
            { key: "status", label: t("status"), render: (r) => docStatusBadge(r.status) },
            { key: "user", label: t("createdBy"), render: (r) => esc(r.createdBy ?? "-") }
        ],
        fetchPage: (p) => bridge.get(`api/v1/inventory/documents${toQueryString({
            ...p,
            documentType: 5 // OpeningBalance
        })}`),
        onEdit: (row) => void showInventoryOpeningDetail(row.id)
    });
    addBtn?.addEventListener("click", async () => {
        await openCreateInventoryOpeningModal(() => dataTable.reload());
    });
}
async function showInventoryOpeningDetail(docId) {
    try {
        const doc = await bridge.get(`api/v1/inventory/documents/${docId}`);
        openModal({
            title: `${esc(t("inventoryOpeningTab"))} - ${esc(doc.documentNumber)}`,
            maxWidthClass: "max-w-3xl",
            bodyHtml: `
        <div class="space-y-4 text-xs">
          <div class="grid grid-cols-2 sm:grid-cols-4 gap-3 bg-surface-muted/50 p-4 rounded-control border border-border">
            <div><span class="text-ink-muted">${esc(t("warehouse"))}:</span> <strong class="text-ink">${esc(localizedName(doc.warehouseNameAr, doc.warehouseNameEn))}</strong></div>
            <div><span class="text-ink-muted">${esc(t("docDate"))}:</span> <strong class="text-ink">${esc(doc.documentDate.slice(0, 10))}</strong></div>
            <div><span class="text-ink-muted">${esc(t("status"))}:</span> ${docStatusBadge(doc.status)}</div>
            <div><span class="text-ink-muted">${esc(t("createdBy"))}:</span> <strong class="text-ink">${esc(doc.createdBy ?? "-")}</strong></div>
          </div>
          ${doc.notes ? `<div class="p-2 bg-surface rounded text-ink-secondary border border-border"><strong>${esc(t("notes"))}:</strong> ${esc(doc.notes)}</div>` : ""}
          <div class="overflow-x-auto border border-border rounded-control">
            <table class="w-full text-start border-collapse text-xs">
              <thead class="bg-surface-muted border-b border-border text-ink-secondary">
                <tr>
                  <th class="p-2 text-start">${esc(t("product"))}</th>
                  <th class="p-2 text-start">${esc(t("unit"))}</th>
                  <th class="p-2 text-start">${esc(t("batchNumber"))}</th>
                  <th class="p-2 text-end">${esc(t("quantity"))}</th>
                  <th class="p-2 text-end">${esc(t("unitCost"))}</th>
                  <th class="p-2 text-end">${esc(t("total"))}</th>
                </tr>
              </thead>
              <tbody class="divide-y divide-border">
                ${doc.lines
                .map((l) => `
                  <tr>
                    <td class="p-2 font-medium">${esc(localizedName(l.productNameAr, l.productNameEn))}</td>
                    <td class="p-2">${esc(localizedName(l.unitNameAr, l.unitNameEn))}</td>
                    <td class="p-2 font-mono">${esc(l.batchNumber ?? "-")}</td>
                    <td class="p-2 text-end font-mono">${formatInventoryQuantity(l.quantity)}</td>
                    <td class="p-2 text-end font-mono">${formatCurrencyPreview(l.unitCost)}</td>
                    <td class="p-2 text-end font-mono font-bold">${formatCurrencyPreview(l.lineTotal)}</td>
                  </tr>`)
                .join("")}
              </tbody>
            </table>
          </div>
        </div>
      `
        });
    }
    catch (err) {
        showToast(formatApiError(err), "error");
    }
}
async function openCreateInventoryOpeningModal(onSuccess) {
    let warehouses = [];
    let products = [];
    try {
        const [whRes, prodRes] = await Promise.all([
            bridge.get("api/v1/warehouses?pageSize=100&isActive=true"),
            bridge.get("api/v1/products?pageSize=100&isActive=true")
        ]);
        warehouses = whRes.items;
        products = prodRes.items;
    }
    catch (err) {
        showToast(formatApiError(err), "error");
        return;
    }
    if (warehouses.length === 0 || products.length === 0) {
        showToast("Please ensure active warehouses and products exist first.", "error");
        return;
    }
    const lines = [];
    function addEmptyLine() {
        const p = products[0];
        lines.push({
            productId: p.id,
            unitId: p.baseUnitId,
            units: [{ id: p.baseUnitId, name: localizedName(p.baseUnitNameAr, p.baseUnitNameEn) }],
            batchNumber: "",
            expiryDate: "",
            quantity: 1,
            unitCost: 10
        });
    }
    addEmptyLine();
    openModal({
        title: t("inventoryOpeningTab"),
        maxWidthClass: "max-w-4xl",
        bodyHtml: `
      <form data-opening-inv-form class="space-y-4">
        <div class="grid grid-cols-1 sm:grid-cols-3 gap-3">
          <div>
            <label class="block text-xs font-semibold text-ink-muted mb-1">${esc(t("warehouse"))} *</label>
            <select name="warehouseId" class="input-field" required>
              ${warehouses.map((w) => `<option value="${w.id}">${esc(localizedName(w.nameAr, w.nameEn))}</option>`).join("")}
            </select>
          </div>
          <div>
            <label class="block text-xs font-semibold text-ink-muted mb-1">${esc(t("docDate"))} *</label>
            <input type="date" name="documentDate" class="input-field" value="${new Date().toISOString().slice(0, 10)}" required />
          </div>
          <div>
            <label class="block text-xs font-semibold text-ink-muted mb-1">${esc(t("notes"))}</label>
            <input type="text" name="notes" class="input-field" placeholder="${esc(t("openingBalance"))}" />
          </div>
        </div>

        <div class="border-t border-border pt-3">
          <div class="flex items-center justify-between mb-2">
            <span class="text-xs font-bold text-ink uppercase">${esc(t("products"))}</span>
            <button type="button" data-add-line class="btn-secondary text-xs">+ ${esc(t("addNew"))}</button>
          </div>

          <div class="overflow-x-auto max-h-[300px] border border-border rounded-control">
            <table class="w-full text-start border-collapse text-xs">
              <thead class="bg-surface-muted border-b border-border text-ink-secondary">
                <tr>
                  <th class="p-2 text-start">${esc(t("product"))}</th>
                  <th class="p-2 text-start">${esc(t("unit"))}</th>
                  <th class="p-2 text-start">${esc(t("batchNumber"))}</th>
                  <th class="p-2 text-start">${esc(t("expirationDate"))}</th>
                  <th class="p-2 text-end w-24">${esc(t("quantity"))}</th>
                  <th class="p-2 text-end w-28">${esc(t("unitCost"))}</th>
                  <th class="p-2 text-end w-28">${esc(t("total"))}</th>
                  <th class="p-2 text-center w-12">✕</th>
                </tr>
              </thead>
              <tbody data-lines-body class="divide-y divide-border"></tbody>
            </table>
          </div>
        </div>

        <div class="flex items-center justify-between border-t border-border pt-4">
          <div class="text-sm font-bold text-ink">
            <span>${esc(t("total"))}: </span>
            <span data-inv-total class="text-primary font-mono">0.00</span>
          </div>
          <div class="flex gap-2">
            <button type="button" data-cancel class="btn-secondary">${esc(t("cancel"))}</button>
            <button type="submit" data-submit class="btn-primary">${esc(t("saveAndPostOpening"))}</button>
          </div>
        </div>
      </form>
    `,
        onMount: (modalEl, closeModal) => {
            const linesBody = modalEl.querySelector("[data-lines-body]");
            const totalEl = modalEl.querySelector("[data-inv-total]");
            const form = modalEl.querySelector("[data-opening-inv-form]");
            async function updateLineProduct(idx, prodId) {
                lines[idx].productId = prodId;
                try {
                    const detail = await bridge.get(`api/v1/products/${prodId}`);
                    lines[idx].units = [
                        { id: detail.baseUnitId, name: localizedName(detail.baseUnitNameAr, detail.baseUnitNameEn) },
                        ...detail.additionalUnits.map((u) => ({ id: u.unitId, name: localizedName(u.unitNameAr, u.unitNameEn) }))
                    ];
                    lines[idx].unitId = lines[idx].units[0]?.id ?? detail.baseUnitId;
                }
                catch {
                    // Keep base unit fallback
                }
                renderTable();
            }
            function renderTable() {
                linesBody.innerHTML = lines
                    .map((l, idx) => `
            <tr>
              <td class="p-2">
                <select data-prod="${idx}" class="input-field py-1 text-xs">
                  ${products.map((p) => `<option value="${p.id}" ${p.id === l.productId ? "selected" : ""}>${esc(p.code)} - ${esc(localizedName(p.nameAr, p.nameEn))}</option>`).join("")}
                </select>
              </td>
              <td class="p-2">
                <select data-unit="${idx}" class="input-field py-1 text-xs">
                  ${l.units.map((u) => `<option value="${u.id}" ${u.id === l.unitId ? "selected" : ""}>${esc(u.name)}</option>`).join("")}
                </select>
              </td>
              <td class="p-2">
                <input type="text" data-batch="${idx}" class="input-field py-1 text-xs font-mono" value="${esc(l.batchNumber)}" placeholder="Optional" />
              </td>
              <td class="p-2">
                <input type="date" data-exp="${idx}" class="input-field py-1 text-xs" value="${esc(l.expiryDate)}" />
              </td>
              <td class="p-2">
                <input type="number" step="1" min="1" inputmode="numeric" pattern="[0-9]*" data-qty="${idx}" class="input-field py-1 text-xs text-end font-mono" value="${Math.floor(l.quantity) || 1}" />
              </td>
              <td class="p-2">
                <input type="number" step="0.01" min="0" data-cost="${idx}" class="input-field py-1 text-xs text-end font-mono" value="${l.unitCost}" />
              </td>
              <td class="p-2 text-end font-mono font-bold align-middle">
                ${formatCurrencyPreview(l.quantity * l.unitCost)}
              </td>
              <td class="p-2 text-center align-middle">
                <button type="button" data-del-line="${idx}" class="text-danger hover:opacity-75 font-bold">✕</button>
              </td>
            </tr>`)
                    .join("");
                let grandTotal = 0;
                lines.forEach((l) => (grandTotal += l.quantity * l.unitCost));
                totalEl.textContent = formatCurrencyPreview(grandTotal);
                // Bind line events
                linesBody.querySelectorAll("[data-prod]").forEach((sel) => {
                    sel.addEventListener("change", () => void updateLineProduct(Number(sel.dataset.prod), Number(sel.value)));
                });
                linesBody.querySelectorAll("[data-unit]").forEach((sel) => {
                    sel.addEventListener("change", () => {
                        lines[Number(sel.dataset.unit)].unitId = Number(sel.value);
                    });
                });
                linesBody.querySelectorAll("[data-batch]").forEach((inp) => {
                    inp.addEventListener("input", () => {
                        lines[Number(inp.dataset.batch)].batchNumber = inp.value;
                    });
                });
                linesBody.querySelectorAll("[data-exp]").forEach((inp) => {
                    inp.addEventListener("change", () => {
                        lines[Number(inp.dataset.exp)].expiryDate = inp.value;
                    });
                });
                linesBody.querySelectorAll("[data-qty]").forEach((inp) => {
                    inp.addEventListener("input", () => {
                        const val = Math.floor(Number(inp.value) || 0);
                        if (val > 0) {
                            lines[Number(inp.dataset.qty)].quantity = val;
                            renderTable();
                        }
                    });
                    inp.addEventListener("change", () => {
                        const raw = Math.floor(Number(inp.value) || 0);
                        const val = Math.max(1, raw);
                        inp.value = String(val);
                        lines[Number(inp.dataset.qty)].quantity = val;
                        renderTable();
                    });
                });
                linesBody.querySelectorAll("[data-cost]").forEach((inp) => {
                    inp.addEventListener("input", () => {
                        lines[Number(inp.dataset.cost)].unitCost = Number(inp.value) || 0;
                        renderTable();
                    });
                });
                linesBody.querySelectorAll("[data-del-line]").forEach((btn) => {
                    btn.addEventListener("click", () => {
                        const idx = Number(btn.dataset.delLine);
                        if (lines.length > 1) {
                            lines.splice(idx, 1);
                            renderTable();
                        }
                    });
                });
                bindAllIntegerQuantityInputs(linesBody);
            }
            modalEl.querySelector("[data-add-line]")?.addEventListener("click", () => {
                addEmptyLine();
                renderTable();
            });
            modalEl.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
            form.addEventListener("submit", async (e) => {
                e.preventDefault();
                const submitBtn = modalEl.querySelector("[data-submit]");
                submitBtn.disabled = true;
                try {
                    for (const l of lines) {
                        if (l.quantity <= 0 || l.quantity !== Math.floor(l.quantity)) {
                            showToast(t("quantityMustBePositiveInteger") || "الكمية يجب أن تكون عدداً صحيحاً موجباً", "error");
                            submitBtn.disabled = false;
                            return;
                        }
                    }
                    const formData = new FormData(form);
                    const reqLines = lines.map((l) => ({
                        productId: l.productId,
                        unitId: l.unitId,
                        batchNumber: l.batchNumber ? l.batchNumber : null,
                        expiryDate: l.expiryDate ? l.expiryDate : null,
                        quantity: l.quantity,
                        unitCost: l.unitCost,
                        stockStatus: 1 // Available
                    }));
                    const payload = {
                        warehouseId: Number(formData.get("warehouseId")),
                        documentDate: String(formData.get("documentDate")),
                        notes: formData.get("notes") ? String(formData.get("notes")) : null,
                        lines: reqLines
                    };
                    await bridge.post("api/v1/opening-balances/inventory", payload);
                    showToast(t("savedSuccess"));
                    closeModal();
                    onSuccess();
                }
                catch (err) {
                    showToast(formatApiError(err), "error");
                    submitBtn.disabled = false;
                }
            });
            renderTable();
        }
    });
}
async function renderFinancialOpeningTab(host) {
    host.innerHTML = `
    <div class="space-y-4">
      <div class="flex items-center justify-between">
        <div>
          <h3 class="text-base font-bold text-ink">${esc(t("financialOpeningTab"))}</h3>
          <p class="text-xs text-ink-muted">${getLang() === "ar" ? "تسجيل واعتماد الأرصدة الافتتاحية للعملاء، الموردين، الخزينة، والبنوك" : "Approved opening financial vouchers"}</p>
        </div>
        <button type="button" data-add-fin-opening class="btn-primary">+ ${esc(t("addNew"))}</button>
      </div>
      <div data-fin-table></div>
    </div>
  `;
    const tableContainer = host.querySelector("[data-fin-table]");
    const addBtn = host.querySelector("[data-add-fin-opening]");
    const dataTable = createDataTable({
        container: tableContainer,
        columns: [
            { key: "num", label: t("docNumber"), render: (r) => `<span class="font-mono font-bold text-primary">${esc(r.voucherNumber)}</span>` },
            { key: "date", label: t("docDate"), render: (r) => esc(r.voucherDate.slice(0, 10)) },
            {
                key: "type",
                label: t("openingType"),
                render: (r) => {
                    if (r.customerId)
                        return `<span class="font-medium">${esc(t("customerReceivable"))} (${esc(localizedName(r.customerNameAr ?? "", r.customerNameEn ?? ""))})</span>`;
                    if (r.supplierId)
                        return `<span class="font-medium">${esc(t("supplierPayable"))} (${esc(localizedName(r.supplierNameAr ?? "", r.supplierNameEn ?? ""))})</span>`;
                    if (r.bankAccountId)
                        return `<span class="font-medium">${esc(t("bankAccount"))} (${esc(localizedName(r.bankAccountNameAr ?? "", r.bankAccountNameEn ?? ""))})</span>`;
                    return `<span class="font-medium">${esc(t("cashTreasury"))}</span>`;
                }
            },
            { key: "amount", label: t("amount"), render: (r) => `<span class="font-mono font-bold text-ink">${formatCurrencyPreview(r.amount)}</span>` },
            { key: "status", label: t("status"), render: (r) => docStatusBadge(r.status) },
            { key: "notes", label: t("notes"), render: (r) => esc(r.notes ?? "-") }
        ],
        fetchPage: (p) => bridge.get(`api/v1/financial/vouchers${toQueryString({
            ...p,
            search: p.search ? p.search : "Opening"
        })}`),
        onEdit: (row) => void showFinancialVoucherDetail(row.id)
    });
    addBtn?.addEventListener("click", async () => {
        await openCreateFinancialOpeningModal(() => dataTable.reload());
    });
}
async function showFinancialVoucherDetail(voucherId) {
    try {
        const v = await bridge.get(`api/v1/financial/vouchers/${voucherId}`);
        openModal({
            title: `${esc(t("financialOpeningTab"))} - ${esc(v.voucherNumber)}`,
            maxWidthClass: "max-w-lg",
            bodyHtml: `
        <div class="space-y-4 text-xs">
          <div class="bg-surface-muted/50 p-4 rounded-control border border-border space-y-2">
            <div><span class="text-ink-muted">${esc(t("docDate"))}:</span> <strong class="text-ink">${esc(v.voucherDate.slice(0, 10))}</strong></div>
            <div><span class="text-ink-muted">${esc(t("amount"))}:</span> <strong class="text-primary font-mono text-sm">${formatCurrencyPreview(v.amount)}</strong></div>
            <div><span class="text-ink-muted">${esc(t("status"))}:</span> ${docStatusBadge(v.status)}</div>
            ${v.customerNameAr ? `<div><span class="text-ink-muted">${esc(t("customers"))}:</span> <strong>${esc(localizedName(v.customerNameAr, v.customerNameEn ?? ""))}</strong></div>` : ""}
            ${v.supplierNameAr ? `<div><span class="text-ink-muted">${esc(t("suppliers"))}:</span> <strong>${esc(localizedName(v.supplierNameAr, v.supplierNameEn ?? ""))}</strong></div>` : ""}
            ${v.bankAccountNameAr ? `<div><span class="text-ink-muted">${esc(t("bankAccount"))}:</span> <strong>${esc(localizedName(v.bankAccountNameAr, v.bankAccountNameEn ?? ""))}</strong></div>` : ""}
            ${v.notes ? `<div><span class="text-ink-muted">${esc(t("notes"))}:</span> ${esc(v.notes)}</div>` : ""}
          </div>
        </div>
      `
        });
    }
    catch (err) {
        showToast(formatApiError(err), "error");
    }
}
async function openCreateFinancialOpeningModal(onSuccess) {
    let customers = [];
    let suppliers = [];
    let bankAccounts = [];
    try {
        const [cRes, sRes, bRes] = await Promise.all([
            bridge.get("api/v1/customers?pageSize=100&isActive=true"),
            bridge.get("api/v1/suppliers?pageSize=100&isActive=true"),
            bridge.get("api/v1/financial/bank-accounts?pageSize=100&isActive=true")
        ]);
        customers = cRes.items;
        suppliers = sRes.items;
        bankAccounts = bRes.items;
    }
    catch (err) {
        showToast(formatApiError(err), "error");
        return;
    }
    let selectedOpeningType = 1; // Customer Receivable
    openModal({
        title: t("financialOpeningTab"),
        maxWidthClass: "max-w-md",
        bodyHtml: `
      <form data-opening-fin-form class="space-y-4">
        <div>
          <label class="block text-xs font-semibold text-ink-muted mb-1">${esc(t("openingType"))} *</label>
          <select name="openingType" class="input-field" required>
            <option value="1">${esc(t("customerReceivable"))}</option>
            <option value="2">${esc(t("supplierPayable"))}</option>
            <option value="3">${esc(t("cashTreasury"))}</option>
            <option value="4">${esc(t("bankAccount"))}</option>
          </select>
        </div>

        <div data-target-group></div>

        <div class="grid grid-cols-2 gap-3">
          <div>
            <label class="block text-xs font-semibold text-ink-muted mb-1">${esc(t("amount"))} *</label>
            <input type="number" step="0.01" min="0.01" name="amount" class="input-field font-mono" required />
          </div>
          <div>
            <label class="block text-xs font-semibold text-ink-muted mb-1">${esc(t("docDate"))} *</label>
            <input type="date" name="documentDate" class="input-field" value="${new Date().toISOString().slice(0, 10)}" required />
          </div>
        </div>

        <div>
          <label class="block text-xs font-semibold text-ink-muted mb-1">${esc(t("notes"))}</label>
          <input type="text" name="notes" class="input-field" placeholder="${esc(t("openingBalance"))}" />
        </div>

        <div class="flex justify-end gap-3 pt-4 border-t border-border">
          <button type="button" data-cancel class="btn-secondary">${esc(t("cancel"))}</button>
          <button type="submit" data-submit class="btn-primary">${esc(t("saveAndPostOpening"))}</button>
        </div>
      </form>
    `,
        onMount: (modalEl, closeModal) => {
            const form = modalEl.querySelector("[data-opening-fin-form]");
            const typeSelect = modalEl.querySelector('[name="openingType"]');
            const targetGroup = modalEl.querySelector("[data-target-group]");
            function updateTargetFields() {
                if (selectedOpeningType === 1) {
                    targetGroup.innerHTML = `
            <label class="block text-xs font-semibold text-ink-muted mb-1">${esc(t("customers"))} *</label>
            <select name="customerId" class="input-field" required>
              ${customers.map((c) => `<option value="${c.id}">${esc(c.code)} - ${esc(localizedName(c.nameAr, c.nameEn))}</option>`).join("")}
            </select>
          `;
                }
                else if (selectedOpeningType === 2) {
                    targetGroup.innerHTML = `
            <label class="block text-xs font-semibold text-ink-muted mb-1">${esc(t("suppliers"))} *</label>
            <select name="supplierId" class="input-field" required>
              ${suppliers.map((s) => `<option value="${s.id}">${esc(s.code)} - ${esc(localizedName(s.nameAr, s.nameEn))}</option>`).join("")}
            </select>
          `;
                }
                else if (selectedOpeningType === 4) {
                    targetGroup.innerHTML = `
            <label class="block text-xs font-semibold text-ink-muted mb-1">${esc(t("bankAccount"))} *</label>
            <select name="bankAccountId" class="input-field" required>
              ${bankAccounts.map((b) => `<option value="${b.id}">${esc(b.accountNumber)} - ${esc(localizedName(b.bankNameAr, b.bankNameEn))}</option>`).join("")}
            </select>
          `;
                }
                else {
                    targetGroup.innerHTML = `
            <div class="p-3 bg-surface-muted rounded-control border border-border text-xs text-ink-secondary">
              ${getLang() === "ar" ? "سيتم إيداع الرصيد الافتتاحي مباشرة في الخزينة النقدية الرئيسية للنظام." : "Opening float will be credited directly to the primary cash treasury."}
            </div>
          `;
                }
            }
            typeSelect.addEventListener("change", () => {
                selectedOpeningType = Number(typeSelect.value);
                updateTargetFields();
            });
            updateTargetFields();
            modalEl.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
            form.addEventListener("submit", async (e) => {
                e.preventDefault();
                const submitBtn = modalEl.querySelector("[data-submit]");
                submitBtn.disabled = true;
                try {
                    const formData = new FormData(form);
                    const payload = {
                        openingType: selectedOpeningType,
                        customerId: formData.get("customerId") ? Number(formData.get("customerId")) : null,
                        supplierId: formData.get("supplierId") ? Number(formData.get("supplierId")) : null,
                        bankAccountId: formData.get("bankAccountId") ? Number(formData.get("bankAccountId")) : null,
                        documentDate: String(formData.get("documentDate")),
                        amount: Number(formData.get("amount")),
                        notes: formData.get("notes") ? String(formData.get("notes")) : null
                    };
                    await bridge.post("api/v1/opening-balances/financial", payload);
                    showToast(t("savedSuccess"));
                    closeModal();
                    onSuccess();
                }
                catch (err) {
                    showToast(formatApiError(err), "error");
                    submitBtn.disabled = false;
                }
            });
        }
    });
}
async function renderHistoryTab(host) {
    host.innerHTML = `
    <div class="space-y-4">
      <div>
        <h3 class="text-base font-bold text-ink">${esc(t("importJobHistory"))}</h3>
        <p class="text-xs text-ink-muted">${getLang() === "ar" ? "سجل كافة عمليات استيراد ملفات إكسل وتتبع الأخطاء والتنفيذ" : "Audit trail of all Excel import jobs"}</p>
      </div>
      <div data-history-table></div>
    </div>
  `;
    const tableContainer = host.querySelector("[data-history-table]");
    createDataTable({
        container: tableContainer,
        columns: [
            { key: "id", label: "#", render: (r) => `<span class="font-mono font-medium">${r.id}</span>` },
            {
                key: "type",
                label: t("chooseImportType"),
                render: (r) => esc(getLang() === "ar" ? IMPORT_TYPE_NAMES[r.importType]?.ar ?? String(r.importType) : IMPORT_TYPE_NAMES[r.importType]?.en ?? String(r.importType))
            },
            { key: "file", label: t("fileName"), render: (r) => `<span class="font-medium">${esc(r.fileName)}</span>` },
            { key: "total", label: t("totalRows"), render: (r) => `<span class="font-mono">${r.totalRows}</span>` },
            { key: "valid", label: t("validRows"), render: (r) => `<span class="font-mono text-success font-bold">${r.validRows}</span>` },
            { key: "errors", label: t("invalidRows"), render: (r) => `<span class="font-mono ${r.errorRows > 0 ? "text-danger font-bold" : "text-ink-muted"}">${r.errorRows}</span>` },
            { key: "status", label: t("validationStatus"), render: (r) => importStatusBadge(r.status) },
            { key: "user", label: t("user"), render: (r) => esc(r.createdBy) },
            { key: "date", label: t("importDate"), render: (r) => esc(r.createdAtUtc.slice(0, 19).replace("T", " ")) }
        ],
        fetchPage: (p) => bridge.get(`api/v1/import/history${toQueryString(p)}`),
        onEdit: (row) => {
            if (row.errorSummary) {
                openModal({
                    title: `${esc(t("importJobHistory"))} #${row.id} - ${esc(t("errors"))}`,
                    maxWidthClass: "max-w-md",
                    bodyHtml: `<div class="p-3 bg-red-50 text-danger text-xs font-mono whitespace-pre-wrap rounded-control">${esc(row.errorSummary)}</div>`
                });
            }
        }
    });
}

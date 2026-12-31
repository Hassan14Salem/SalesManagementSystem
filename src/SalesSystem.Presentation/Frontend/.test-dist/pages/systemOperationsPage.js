import { bridge, formatApiError } from "../bridge/apiClient";
import { getLang, localizedName, t } from "../i18n/translations";
import { BackupStatus, FinancialPeriodStatus } from "../types";
let activeTab = "numbering";
// Tab 1: Numbering State
let sequences = [];
let editingSequence = null;
let numberingLoading = false;
// Tab 2: Audit State
let auditLogs = [];
let auditTotalCount = 0;
let auditPageNumber = 1;
let auditPageSize = 20;
let auditActionFilter = "";
let auditEntityFilter = "";
let auditUserFilter = "";
let auditSearch = "";
let auditFromDate = "";
let auditToDate = "";
let auditLoading = false;
let auditLoadError = null;
let inspectingLog = null;
// Tab 3: Backup State
let backupHistory = [];
let backupSummary = null;
let backupLoading = false;
let isCreateBackupOpen = false;
let backupNotes = "";
let backupCustomPath = "";
let isRestoreOpen = false;
let restoringBackup = null;
// Tab 4: Fiscal Closing State
let periods = [];
let activePeriod = null;
let preCloseAudit = null;
let preCloseError = null;
let closingLoading = false;
let isCloseModalOpen = false;
let closingNotes = "";
let toastMessage = null;
function esc(val) {
    if (val === null || val === undefined)
        return "";
    return String(val)
        .replace(/&/g, "&amp;")
        .replace(/</g, "&lt;")
        .replace(/>/g, "&gt;")
        .replace(/"/g, "&quot;")
        .replace(/'/g, "&#39;");
}
function showToast(text, type = "success") {
    toastMessage = { text, type };
    setTimeout(() => {
        toastMessage = null;
        const toastEl = document.getElementById("operations-toast");
        if (toastEl)
            toastEl.innerHTML = "";
    }, 4000);
}
export async function renderSystemOperationsPage(container) {
    await loadActiveTabData();
    render(container);
}
async function loadActiveTabData() {
    try {
        if (activeTab === "numbering") {
            numberingLoading = true;
            sequences = await bridge.get("api/v1/system-operations/sequences");
            numberingLoading = false;
        }
        else if (activeTab === "audit") {
            auditLoading = true;
            auditLoadError = null;
            const params = new URLSearchParams();
            params.append("pageNumber", String(auditPageNumber));
            params.append("pageSize", String(auditPageSize));
            if (auditActionFilter)
                params.append("action", auditActionFilter);
            if (auditEntityFilter)
                params.append("entityName", auditEntityFilter);
            if (auditUserFilter)
                params.append("username", auditUserFilter);
            if (auditSearch)
                params.append("search", auditSearch);
            if (auditFromDate)
                params.append("fromDate", auditFromDate);
            if (auditToDate)
                params.append("toDate", auditToDate);
            try {
                const paged = await bridge.get(`api/v1/system-operations/audit-logs?${params.toString()}`);
                auditLogs = paged.items;
                auditTotalCount = paged.totalCount;
            }
            catch (err) {
                auditLogs = [];
                auditTotalCount = 0;
                auditLoadError = formatApiError(err);
                showToast(auditLoadError, "error");
            }
            finally {
                auditLoading = false;
            }
        }
        else if (activeTab === "backup") {
            backupLoading = true;
            const [historyPaged, summary] = await Promise.all([
                bridge.get("api/v1/system-operations/backups?pageSize=50"),
                bridge.get("api/v1/system-operations/backups/summary")
            ]);
            backupHistory = historyPaged.items;
            backupSummary = summary;
            backupLoading = false;
        }
        else if (activeTab === "closing") {
            closingLoading = true;
            preCloseError = null;
            const [allPeriods, current] = await Promise.all([
                bridge.get("api/v1/system-operations/periods"),
                bridge.get("api/v1/system-operations/periods/active")
            ]);
            periods = allPeriods;
            activePeriod = current;
            if (activePeriod) {
                try {
                    preCloseAudit = await bridge.get(`api/v1/system-operations/periods/${activePeriod.year}/pre-close-check`);
                }
                catch (err) {
                    preCloseAudit = null;
                    preCloseError = formatApiError(err);
                    showToast(preCloseError, "error");
                }
            }
            else {
                preCloseAudit = null;
            }
            closingLoading = false;
        }
    }
    catch (err) {
        numberingLoading = false;
        auditLoading = false;
        backupLoading = false;
        closingLoading = false;
        showToast(formatApiError(err), "error");
    }
}
function render(container) {
    container.innerHTML = `
    <div class="space-y-6">
      <!-- Header -->
      <div class="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4 border-b border-border pb-4">
        <div>
          <h1 class="text-xl font-bold text-ink flex items-center gap-2">
            <span>🛠️</span> ${esc(t("systemOperationsTitle"))}
          </h1>
          <p class="text-xs text-ink-secondary mt-1">${esc(t("systemOperationsSubtitle"))}</p>
        </div>

        <div id="operations-toast">
          ${toastMessage ? `
            <div class="px-3 py-1.5 rounded-control text-xs font-medium border ${toastMessage.type === "success" ? "bg-emerald-50 text-emerald-800 border-emerald-300" : "bg-rose-50 text-rose-800 border-rose-300"}">
              ${esc(toastMessage.text)}
            </div>
          ` : ""}
        </div>
      </div>

      <!-- Tabs Navigation -->
      <div class="flex border-b border-border gap-2 overflow-x-auto text-xs font-medium">
        <button type="button" data-tab="numbering" class="pb-2.5 px-3 border-b-2 flex items-center gap-1.5 transition-colors ${activeTab === "numbering" ? "border-primary text-primary font-bold" : "border-transparent text-ink-muted hover:text-ink"}">
          <span>🔢</span> ${esc(t("tabDocumentNumbering"))}
        </button>
        <button type="button" data-tab="audit" class="pb-2.5 px-3 border-b-2 flex items-center gap-1.5 transition-colors ${activeTab === "audit" ? "border-primary text-primary font-bold" : "border-transparent text-ink-muted hover:text-ink"}">
          <span>📜</span> ${esc(t("tabAuditTrail"))}
        </button>
        <button type="button" data-tab="backup" class="pb-2.5 px-3 border-b-2 flex items-center gap-1.5 transition-colors ${activeTab === "backup" ? "border-primary text-primary font-bold" : "border-transparent text-ink-muted hover:text-ink"}">
          <span>💾</span> ${esc(t("tabBackupRestore"))}
        </button>
        <button type="button" data-tab="closing" class="pb-2.5 px-3 border-b-2 flex items-center gap-1.5 transition-colors ${activeTab === "closing" ? "border-primary text-primary font-bold" : "border-transparent text-ink-muted hover:text-ink"}">
          <span>⚖️</span> ${esc(t("tabFiscalClosing"))}
        </button>
      </div>

      <!-- Tab Content -->
      <div class="pt-2">
        ${activeTab === "numbering" ? renderNumberingTab() : ""}
        ${activeTab === "audit" ? renderAuditTab() : ""}
        ${activeTab === "backup" ? renderBackupTab() : ""}
        ${activeTab === "closing" ? renderClosingTab() : ""}
      </div>
    </div>

    <!-- Modals -->
    ${editingSequence ? renderEditSequenceModal() : ""}
    ${inspectingLog ? renderAuditDetailsModal() : ""}
    ${isCreateBackupOpen ? renderCreateBackupModal() : ""}
    ${isRestoreOpen && restoringBackup ? renderRestoreModal() : ""}
    ${isCloseModalOpen && activePeriod ? renderClosePeriodModal() : ""}
  `;
    attachEventListeners(container);
}
// ==========================================
// Tab 1: Document Numbering View
// ==========================================
function renderNumberingTab() {
    if (numberingLoading) {
        return `<div class="p-12 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
    }
    return `
    <div class="space-y-4">
      <div class="flex items-center justify-between">
        <h2 class="text-sm font-bold text-ink">${esc(t("tabDocumentNumbering"))}</h2>
        <span class="text-xs text-ink-muted">${sequences.length} ${esc(t("total"))}</span>
      </div>

      <div class="overflow-x-auto rounded-control border border-border bg-surface shadow-xs">
        <table class="w-full text-xs text-start">
          <thead class="bg-surface-muted text-ink-secondary border-b border-border">
            <tr>
              <th class="p-3 text-start">${esc(t("type"))}</th>
              <th class="p-3 text-start">${esc(t("prefix"))}</th>
              <th class="p-3 text-center">${esc(t("digitsPadding"))}</th>
              <th class="p-3 text-center">${esc(t("includeYear"))}</th>
              <th class="p-3 text-center">${esc(t("currentSequence"))}</th>
              <th class="p-3 text-start">${esc(t("nextNumberPreview"))}</th>
              <th class="p-3 text-end">${esc(t("actions"))}</th>
            </tr>
          </thead>
          <tbody class="divide-y divide-border">
            ${sequences.map(seq => `
              <tr class="hover:bg-canvas/50 transition-colors">
                <td class="p-3 font-medium text-ink">
                  ${esc(localizedName(seq.documentTypeNameAr, seq.documentTypeNameEn))}
                </td>
                <td class="p-3 font-mono font-bold text-primary">${esc(seq.prefix)}</td>
                <td class="p-3 text-center">${seq.digits}</td>
                <td class="p-3 text-center">
                  <span class="px-2 py-0.5 rounded-full text-[10px] font-bold ${seq.includeYear ? "bg-emerald-100 text-emerald-800" : "bg-neutral-100 text-neutral-600"}">
                    ${seq.includeYear ? "✓" : "✕"}
                  </span>
                </td>
                <td class="p-3 text-center font-mono font-bold text-ink">${seq.lastSequence}</td>
                <td class="p-3">
                  <span class="px-2.5 py-1 rounded bg-canvas border border-border font-mono font-bold text-emerald-700">
                    ${esc(seq.nextNumberPreview)}
                  </span>
                </td>
                <td class="p-3 text-end">
                  <button type="button" data-action="edit-seq" data-type="${seq.documentType}" data-year="${seq.year}" class="btn-secondary text-[11px] px-2.5 py-1">
                    ✏️ ${esc(t("edit"))}
                  </button>
                </td>
              </tr>
            `).join("")}
          </tbody>
        </table>
      </div>
    </div>
  `;
}
function renderEditSequenceModal() {
    if (!editingSequence)
        return "";
    const name = localizedName(editingSequence.documentTypeNameAr, editingSequence.documentTypeNameEn);
    return `
    <div class="fixed inset-0 z-50 bg-black/40 backdrop-blur-xs flex items-center justify-center p-4">
      <div class="bg-surface border border-border rounded-control shadow-xl w-full max-w-md overflow-hidden">
        <div class="p-4 border-b border-border flex items-center justify-between bg-surface-muted">
          <h3 class="text-sm font-bold text-ink flex items-center gap-2">
            <span>🔢</span> ${esc(t("editSequence"))}: ${esc(name)}
          </h3>
          <button type="button" data-action="close-modal" class="text-ink-muted hover:text-ink text-sm font-bold">✕</button>
        </div>

        <form data-form="save-seq" class="p-5 space-y-4 text-xs">
          <div>
            <label class="label-text">${esc(t("prefix"))} *</label>
            <input type="text" name="prefix" value="${esc(editingSequence.prefix)}" maxlength="20" required class="input-field text-xs py-1.5 font-mono font-bold" />
          </div>

          <div class="grid grid-cols-2 gap-3">
            <div>
              <label class="label-text">${esc(t("digitsPadding"))} (4 - 10)</label>
              <input type="number" name="digits" min="4" max="10" value="${editingSequence.digits}" required class="input-field text-xs py-1.5" />
            </div>

            <div>
              <label class="label-text">${esc(t("nextNumberPreview"))} (Counter)</label>
              <input type="number" name="nextSequence" min="1" value="${editingSequence.lastSequence + 1}" class="input-field text-xs py-1.5 font-mono" />
            </div>
          </div>

          <div class="pt-1">
            <label class="flex items-center gap-2 cursor-pointer">
              <input type="checkbox" name="includeYear" ${editingSequence.includeYear ? "checked" : ""} class="checkbox-control" />
              <span>${esc(t("includeYear"))} (${editingSequence.year})</span>
            </label>
          </div>

          <div class="flex items-center justify-end gap-2 pt-4 border-t border-border">
            <button type="button" data-action="close-modal" class="btn-secondary text-xs px-3 py-1.5">
              ${esc(t("cancel"))}
            </button>
            <button type="submit" class="btn-primary text-xs px-4 py-1.5">
              ${esc(t("save"))}
            </button>
          </div>
        </form>
      </div>
    </div>
  `;
}
// ==========================================
// Tab 2: Audit Trail View
// ==========================================
function renderAuditTab() {
    const totalPages = Math.ceil(auditTotalCount / auditPageSize) || 1;
    return `
    <div class="space-y-4">
      <!-- Filter Toolbar -->
      <div class="p-4 rounded-control border border-border bg-surface shadow-xs space-y-3">
        <div class="flex flex-col sm:flex-row sm:items-center justify-between gap-3 border-b border-border/50 pb-3">
          <h2 class="text-sm font-bold text-ink">${esc(t("tabAuditTrail"))}</h2>
          <button type="button" data-action="export-audit" class="btn-secondary text-xs px-3 py-1 text-emerald-700 hover:text-emerald-800">
            📊 ${esc(t("exportExcel"))}
          </button>
        </div>

        <div class="grid grid-cols-1 sm:grid-cols-2 md:grid-cols-4 gap-2 text-xs">
          <div>
            <label class="label-text">${esc(t("auditAction"))}</label>
            <input type="text" data-audit="action" value="${esc(auditActionFilter)}" placeholder="e.g. Created, Approved" class="input-field text-xs min-h-[32px] py-1" />
          </div>

          <div>
            <label class="label-text">${esc(t("auditEntity"))}</label>
            <input type="text" data-audit="entity" value="${esc(auditEntityFilter)}" placeholder="e.g. SalesInvoice, User" class="input-field text-xs min-h-[32px] py-1" />
          </div>

          <div>
            <label class="label-text">${esc(t("auditUser"))}</label>
            <input type="text" data-audit="user" value="${esc(auditUserFilter)}" placeholder="Username" class="input-field text-xs min-h-[32px] py-1" />
          </div>

          <div>
            <label class="label-text">${esc(t("searchPlaceholder"))}</label>
            <input type="text" data-audit="search" value="${esc(auditSearch)}" placeholder="Search keyword..." class="input-field text-xs min-h-[32px] py-1" />
          </div>
        </div>

        <div class="flex items-center justify-between pt-2">
          <div class="flex items-center gap-2">
            <button type="button" data-action="apply-audit-filter" class="btn-primary text-xs px-3 py-1">
              🔍 ${esc(t("applyFilter"))}
            </button>
            <button type="button" data-action="reset-audit-filter" class="btn-secondary text-xs px-3 py-1">
              ${esc(t("reset"))}
            </button>
          </div>
          <span class="text-xs text-ink-muted">${auditTotalCount} ${esc(t("total"))}</span>
        </div>
      </div>

      <!-- Audit Table -->
      <div class="overflow-x-auto rounded-control border border-border bg-surface shadow-xs">
        <table class="w-full text-xs text-start">
          <thead class="bg-surface-muted text-ink-secondary border-b border-border">
            <tr>
              <th class="p-3 text-start">${esc(t("auditTimestamp"))}</th>
              <th class="p-3 text-start">${esc(t("auditUser"))}</th>
              <th class="p-3 text-start">${esc(t("auditAction"))}</th>
              <th class="p-3 text-start">${esc(t("auditEntity"))}</th>
              <th class="p-3 text-start">${esc(t("auditEntityId"))}</th>
              <th class="p-3 text-end">${esc(t("actions"))}</th>
            </tr>
          </thead>
          <tbody class="divide-y divide-border">
            ${auditLoading ? `
              <tr>
                <td colspan="6" class="p-8 text-center text-ink-muted">${esc(t("loading"))}</td>
              </tr>
            ` : auditLoadError ? `
              <tr>
                <td colspan="6" class="p-8 text-center text-rose-700 font-medium">${esc(auditLoadError)}</td>
              </tr>
            ` : auditLogs.length === 0 ? `
              <tr>
                <td colspan="6" class="p-8 text-center text-ink-muted">${esc(t("noAuditLogs"))}</td>
              </tr>
            ` : auditLogs.map(log => `
              <tr class="hover:bg-canvas/50 transition-colors">
                <td class="p-3 font-mono text-ink-secondary">${log.timestampUtc.replace("T", " ").substring(0, 19)}</td>
                <td class="p-3 font-medium text-ink">${esc(log.username || "System")}</td>
                <td class="p-3">
                  <span class="px-2 py-0.5 rounded-full text-[10px] font-bold ${getActionBadgeClass(log.action)}">
                    ${esc(log.action)}
                  </span>
                </td>
                <td class="p-3 font-mono text-ink">${esc(log.entityName)}</td>
                <td class="p-3 font-mono text-ink-muted">${esc(log.entityId)}</td>
                <td class="p-3 text-end">
                  <button type="button" data-action="inspect-log" data-id="${log.id}" class="btn-secondary text-[11px] px-2 py-0.5">
                    🔍 ${esc(t("viewChanges"))}
                  </button>
                </td>
              </tr>
            `).join("")}
          </tbody>
        </table>
      </div>

      <!-- Pagination -->
      ${totalPages > 1 ? `
        <div class="flex items-center justify-between border-t border-border pt-4 text-xs text-ink-secondary">
          <div>${auditTotalCount} ${esc(t("total"))}</div>
          <div class="flex items-center gap-1">
            <button type="button" data-action="audit-prev" class="btn-secondary px-3 py-1" ${auditPageNumber <= 1 ? "disabled" : ""}>
              ${getLang() === "ar" ? "التالي ←" : "← Prev"}
            </button>
            <span class="px-2 font-medium">${auditPageNumber} / ${totalPages}</span>
            <button type="button" data-action="audit-next" class="btn-secondary px-3 py-1" ${auditPageNumber >= totalPages ? "disabled" : ""}>
              ${getLang() === "ar" ? "← السابق" : "Next →"}
            </button>
          </div>
        </div>
      ` : ""}
    </div>
  `;
}
function getActionBadgeClass(action) {
    const lower = action.toLowerCase();
    if (lower.includes("create") || lower.includes("open"))
        return "bg-emerald-100 text-emerald-800";
    if (lower.includes("approve"))
        return "bg-blue-100 text-blue-800";
    if (lower.includes("cancel") || lower.includes("reverse") || lower.includes("delete"))
        return "bg-rose-100 text-rose-800";
    if (lower.includes("update") || lower.includes("edit"))
        return "bg-amber-100 text-amber-800";
    return "bg-neutral-100 text-neutral-800";
}
function renderAuditDetailsModal() {
    if (!inspectingLog)
        return "";
    let oldFormatted = "";
    let newFormatted = "";
    try {
        if (inspectingLog.oldValuesJson) {
            oldFormatted = JSON.stringify(JSON.parse(inspectingLog.oldValuesJson), null, 2);
        }
    }
    catch {
        oldFormatted = inspectingLog.oldValuesJson || "";
    }
    try {
        if (inspectingLog.newValuesJson) {
            newFormatted = JSON.stringify(JSON.parse(inspectingLog.newValuesJson), null, 2);
        }
    }
    catch {
        newFormatted = inspectingLog.newValuesJson || "";
    }
    return `
    <div class="fixed inset-0 z-50 bg-black/40 backdrop-blur-xs flex items-center justify-center p-4">
      <div class="bg-surface border border-border rounded-control shadow-xl w-full max-w-2xl max-h-[85vh] flex flex-col overflow-hidden">
        <div class="p-4 border-b border-border flex items-center justify-between bg-surface-muted">
          <h3 class="text-sm font-bold text-ink flex items-center gap-2">
            <span>📜</span> ${esc(t("viewChanges"))}: ${esc(inspectingLog.entityName)} #${esc(inspectingLog.entityId)}
          </h3>
          <button type="button" data-action="close-modal" class="text-ink-muted hover:text-ink text-sm font-bold">✕</button>
        </div>

        <div class="p-4 overflow-y-auto space-y-4 text-xs">
          <div class="grid grid-cols-2 sm:grid-cols-4 gap-2 p-3 rounded-control bg-canvas border border-border">
            <div>
              <span class="text-ink-muted block text-[10px]">${esc(t("auditAction"))}</span>
              <span class="font-bold text-ink">${esc(inspectingLog.action)}</span>
            </div>
            <div>
              <span class="text-ink-muted block text-[10px]">${esc(t("auditUser"))}</span>
              <span class="font-bold text-ink">${esc(inspectingLog.username || "System")}</span>
            </div>
            <div>
              <span class="text-ink-muted block text-[10px]">${esc(t("auditTimestamp"))}</span>
              <span class="font-mono text-ink">${inspectingLog.timestampUtc.replace("T", " ").substring(0, 19)}</span>
            </div>
            <div>
              <span class="text-ink-muted block text-[10px]">Correlation</span>
              <span class="font-mono text-ink-muted truncate block">${esc(inspectingLog.correlationId || "N/A")}</span>
            </div>
          </div>

          <div class="grid grid-cols-1 md:grid-cols-2 gap-3">
            <div class="space-y-1">
              <label class="font-bold text-ink-muted text-[11px]">${esc(t("oldValues"))}</label>
              <pre class="p-3 rounded-control bg-surface-muted border border-border text-[11px] font-mono text-ink overflow-x-auto max-h-60">${esc(oldFormatted || "null")}</pre>
            </div>

            <div class="space-y-1">
              <label class="font-bold text-ink-muted text-[11px]">${esc(t("newValues"))}</label>
              <pre class="p-3 rounded-control bg-surface-muted border border-border text-[11px] font-mono text-ink overflow-x-auto max-h-60">${esc(newFormatted || "null")}</pre>
            </div>
          </div>
        </div>

        <div class="p-3 border-t border-border flex justify-end bg-surface-muted">
          <button type="button" data-action="close-modal" class="btn-secondary text-xs px-4 py-1.5">
            ${esc(t("cancel"))}
          </button>
        </div>
      </div>
    </div>
  `;
}
// ==========================================
// Tab 3: Backup & Restore View
// ==========================================
function renderBackupTab() {
    if (backupLoading) {
        return `<div class="p-12 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
    }
    const lastDate = backupSummary?.lastBackupDateUtc
        ? backupSummary.lastBackupDateUtc.replace("T", " ").substring(0, 16)
        : "Never";
    return `
    <div class="space-y-5">
      <!-- KPI Cards -->
      <div class="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
        <div class="p-4 rounded-control border border-border bg-surface shadow-xs">
          <span class="text-xs text-ink-muted block">${esc(t("totalBackups"))}</span>
          <span class="text-2xl font-bold text-ink mt-1 block">${backupSummary?.totalBackups ?? 0}</span>
        </div>

        <div class="p-4 rounded-control border border-border bg-surface shadow-xs">
          <span class="text-xs text-ink-muted block">${esc(t("lastBackup"))}</span>
          <span class="text-sm font-bold text-ink mt-1 block font-mono">${esc(lastDate)}</span>
        </div>

        <div class="p-4 rounded-control border border-border bg-surface shadow-xs">
          <span class="text-xs text-ink-muted block">${esc(t("status"))}</span>
          <div class="mt-1 flex items-center gap-1.5">
            <span class="w-2 h-2 rounded-full ${backupSummary?.lastBackupStatus === BackupStatus.Success ? "bg-emerald-500" : "bg-neutral-400"}"></span>
            <span class="text-xs font-bold text-ink">${backupSummary?.lastBackupStatus === BackupStatus.Success ? "Operational" : "Ready"}</span>
          </div>
        </div>

        <div class="p-4 rounded-control border border-border bg-surface shadow-xs flex flex-col justify-between">
          <span class="text-xs text-ink-muted block">${esc(t("backupDirectory"))}</span>
          <span class="text-[11px] font-mono text-ink truncate mt-1 block" title="${esc(backupSummary?.configuredBackupPath)}">
            ${esc(backupSummary?.configuredBackupPath ?? "Default")}
          </span>
        </div>
      </div>

      <!-- Action Toolbar -->
      <div class="flex items-center justify-between border-b border-border/50 pb-3">
        <h2 class="text-sm font-bold text-ink">${esc(t("tabBackupRestore"))}</h2>
        <button type="button" data-action="open-create-backup" class="btn-primary text-xs px-3.5 py-1.5 flex items-center gap-1.5">
          <span>💾</span> ${esc(t("createBackupNow"))}
        </button>
      </div>

      <!-- Backups History Table -->
      <div class="overflow-x-auto rounded-control border border-border bg-surface shadow-xs">
        <table class="w-full text-xs text-start">
          <thead class="bg-surface-muted text-ink-secondary border-b border-border">
            <tr>
              <th class="p-3 text-start">${esc(t("fileName"))}</th>
              <th class="p-3 text-start">${esc(t("fileSize"))}</th>
              <th class="p-3 text-start">${esc(t("importDate"))}</th>
              <th class="p-3 text-start">${esc(t("createdBy"))}</th>
              <th class="p-3 text-center">${esc(t("status"))}</th>
              <th class="p-3 text-end">${esc(t("actions"))}</th>
            </tr>
          </thead>
          <tbody class="divide-y divide-border">
            ${backupHistory.length === 0 ? `
              <tr>
                <td colspan="6" class="p-8 text-center text-ink-muted">No backup records found.</td>
              </tr>
            ` : backupHistory.map(b => `
              <tr class="hover:bg-canvas/50 transition-colors">
                <td class="p-3 font-mono font-medium text-ink">${esc(b.fileName)}</td>
                <td class="p-3 font-mono text-ink-muted">${esc(b.formattedFileSize)}</td>
                <td class="p-3 font-mono text-ink-secondary">${b.createdAtUtc.replace("T", " ").substring(0, 16)}</td>
                <td class="p-3 text-ink">${esc(b.createdBy || "System")}</td>
                <td class="p-3 text-center">
                  <span class="px-2 py-0.5 rounded-full text-[10px] font-bold ${b.status === BackupStatus.Success ? "bg-emerald-100 text-emerald-800" : "bg-rose-100 text-rose-800"}">
                    ${b.status === BackupStatus.Success ? "Success" : "Failed"}
                  </span>
                </td>
                <td class="p-3 text-end">
                  ${b.status === BackupStatus.Success ? `
                    <button type="button" data-action="open-restore" data-id="${b.id}" class="btn-secondary text-[11px] px-2.5 py-1 text-rose-700 hover:text-rose-800 hover:border-rose-300">
                      ⚠️ ${esc(t("restoreDatabase"))}
                    </button>
                  ` : ""}
                </td>
              </tr>
            `).join("")}
          </tbody>
        </table>
      </div>
    </div>
  `;
}
function renderCreateBackupModal() {
    return `
    <div class="fixed inset-0 z-50 bg-black/40 backdrop-blur-xs flex items-center justify-center p-4">
      <div class="bg-surface border border-border rounded-control shadow-xl w-full max-w-md overflow-hidden">
        <div class="p-4 border-b border-border flex items-center justify-between bg-surface-muted">
          <h3 class="text-sm font-bold text-ink flex items-center gap-2">
            <span>💾</span> ${esc(t("createBackupNow"))}
          </h3>
          <button type="button" data-action="close-modal" class="text-ink-muted hover:text-ink text-sm font-bold">✕</button>
        </div>

        <form data-form="execute-backup" class="p-5 space-y-4 text-xs">
          <div>
            <label class="label-text">${esc(t("backupDirectory"))} (Optional Custom Path)</label>
            <input type="text" name="customPath" placeholder="${esc(backupSummary?.configuredBackupPath)}" value="${esc(backupCustomPath)}" class="input-field text-xs py-1.5 font-mono" />
            <p class="text-[10px] text-ink-muted mt-1">Leave blank to use the configured storage path.</p>
          </div>

          <div>
            <label class="label-text">${esc(t("notes"))}</label>
            <textarea name="notes" rows="2" placeholder="e.g. Routine end-of-month backup" class="input-field text-xs py-1.5">${esc(backupNotes)}</textarea>
          </div>

          <div class="flex items-center justify-end gap-2 pt-4 border-t border-border">
            <button type="button" data-action="close-modal" class="btn-secondary text-xs px-3 py-1.5">
              ${esc(t("cancel"))}
            </button>
            <button type="submit" class="btn-primary text-xs px-4 py-1.5">
              ${esc(t("createBackupNow"))}
            </button>
          </div>
        </form>
      </div>
    </div>
  `;
}
function renderRestoreModal() {
    if (!restoringBackup)
        return "";
    return `
    <div class="fixed inset-0 z-50 bg-black/40 backdrop-blur-xs flex items-center justify-center p-4">
      <div class="bg-surface border border-rose-300 rounded-control shadow-2xl w-full max-w-md overflow-hidden">
        <div class="p-4 border-b border-rose-200 bg-rose-50 flex items-center justify-between text-rose-800">
          <h3 class="text-sm font-bold flex items-center gap-2">
            <span>⚠️</span> ${esc(t("restoreDatabase"))}
          </h3>
          <button type="button" data-action="close-modal" class="text-rose-600 hover:text-rose-900 text-sm font-bold">✕</button>
        </div>

        <form data-form="execute-restore" class="p-5 space-y-4 text-xs">
          <div class="p-3 rounded-control bg-rose-50/70 border border-rose-200 text-rose-800 leading-relaxed text-xs">
            <strong>${esc(t("restoreWarning"))}</strong>
          </div>

          <div class="space-y-1 font-mono text-[11px] bg-canvas p-3 rounded border border-border">
            <div><span class="text-ink-muted">File:</span> <span class="font-bold text-ink">${esc(restoringBackup.fileName)}</span></div>
            <div><span class="text-ink-muted">Size:</span> ${esc(restoringBackup.formattedFileSize)}</div>
            <div><span class="text-ink-muted">Created:</span> ${restoringBackup.createdAtUtc.replace("T", " ").substring(0, 19)}</div>
          </div>

          <div>
            <label class="label-text font-bold text-rose-800">${esc(t("typeRestoreToConfirm"))} *</label>
            <input type="text" name="confirmationText" required placeholder="RESTORE" class="input-field text-xs py-1.5 font-mono font-bold tracking-wider uppercase border-rose-300 focus:border-rose-500" />
          </div>

          <div class="flex items-center justify-end gap-2 pt-4 border-t border-border">
            <button type="button" data-action="close-modal" class="btn-secondary text-xs px-3 py-1.5">
              ${esc(t("cancel"))}
            </button>
            <button type="submit" class="btn-primary text-xs px-4 py-1.5 bg-rose-600 hover:bg-rose-700 text-white border-transparent">
              ${esc(t("restoreDatabase"))}
            </button>
          </div>
        </form>
      </div>
    </div>
  `;
}
// ==========================================
// Tab 4: Financial Year Closing View
// ==========================================
function renderClosingTab() {
    if (closingLoading) {
        return `<div class="p-12 text-center text-xs text-ink-muted">${esc(t("loading"))}</div>`;
    }
    const isEligible = preCloseAudit?.isEligibleToClose ?? false;
    return `
    <div class="space-y-6">
      <!-- Active Period Summary Card -->
      <div class="p-5 rounded-control border border-border bg-surface shadow-xs space-y-4">
        <div class="flex flex-col sm:flex-row sm:items-center justify-between gap-3 border-b border-border/50 pb-3">
          <div>
            <span class="text-xs text-ink-muted block">${esc(t("activeFiscalYear"))}</span>
            <h2 class="text-lg font-bold text-ink mt-0.5">
              ${esc(activePeriod ? localizedName(activePeriod.nameAr, activePeriod.nameEn) : "Fiscal Year")}
            </h2>
          </div>

          <div class="flex items-center gap-2">
            <span class="px-3 py-1 rounded-full text-xs font-bold ${activePeriod?.status === FinancialPeriodStatus.Open ? "bg-emerald-100 text-emerald-800 border border-emerald-300" : "bg-neutral-100 text-neutral-800"}">
              ${activePeriod?.status === FinancialPeriodStatus.Open ? "Active & Open" : "Closed"}
            </span>
          </div>
        </div>

        <div class="grid grid-cols-2 sm:grid-cols-4 gap-3 text-xs">
          <div>
            <span class="text-ink-muted block text-[10px]">${esc(t("startDate"))}</span>
            <span class="font-mono font-bold text-ink">${activePeriod?.startDate}</span>
          </div>
          <div>
            <span class="text-ink-muted block text-[10px]">${esc(t("endDate"))}</span>
            <span class="font-mono font-bold text-ink">${activePeriod?.endDate}</span>
          </div>
          <div>
            <span class="text-ink-muted block text-[10px]">${esc(t("grossSales"))} (Period)</span>
            <span class="font-mono font-bold text-ink">${(preCloseAudit?.previewTotalSales ?? 0).toLocaleString()}</span>
          </div>
          <div>
            <span class="text-ink-muted block text-[10px]">${esc(t("netSales"))} (Period)</span>
            <span class="font-mono font-bold text-emerald-700">${(preCloseAudit?.previewNetSales ?? 0).toLocaleString()}</span>
          </div>
        </div>
      </div>

      <!-- Pre-Closing Readiness Audit Checklist -->
      <div class="p-5 rounded-control border border-border bg-surface shadow-xs space-y-4">
        <div class="flex items-center justify-between border-b border-border/50 pb-3">
          <h3 class="text-sm font-bold text-ink flex items-center gap-2">
            <span>🔍</span> ${esc(t("preCloseValidation"))}
          </h3>
          <button type="button" data-action="refresh-preclose" class="btn-secondary text-xs px-2.5 py-1">
            🔄 ${esc(t("retry"))}
          </button>
        </div>

        ${preCloseError ? `
          <div class="p-4 rounded-control bg-rose-50 border border-rose-200 text-rose-800 text-xs flex items-center gap-2">
            <span class="text-lg">⛔</span>
            <span class="font-medium">${esc(preCloseError)}</span>
          </div>
        ` : isEligible ? `
          <div class="p-4 rounded-control bg-emerald-50 border border-emerald-200 text-emerald-800 text-xs flex items-center justify-between gap-3">
            <div class="flex items-center gap-2">
              <span class="text-lg">✅</span>
              <div>
                <p class="font-bold">${esc(t("eligibleToClose"))}</p>
                <p class="text-[11px] text-emerald-700 mt-0.5">${esc(t("closingWarning"))}</p>
              </div>
            </div>
            <button type="button" data-action="open-close-modal" class="btn-primary text-xs px-4 py-2 bg-emerald-700 hover:bg-emerald-800 text-white shrink-0">
              ⚖️ ${esc(t("closeFiscalYearBtn"))}
            </button>
          </div>
        ` : `
          <div class="p-4 rounded-control bg-amber-50 border border-amber-200 text-amber-900 text-xs space-y-3">
            <div class="flex items-center gap-2">
              <span class="text-lg">⚠️</span>
              <div>
                <p class="font-bold">${esc(t("ineligibleToClose"))}</p>
                <p class="text-[11px] text-amber-800 mt-0.5">Found ${(preCloseAudit?.pendingDocuments.length ?? 0)} pending draft document(s) requiring approval or cancellation.</p>
              </div>
            </div>

            <!-- Pending Documents Table -->
            <div class="overflow-x-auto rounded border border-amber-200 bg-surface">
              <table class="w-full text-[11px] text-start">
                <thead class="bg-amber-100/50 text-amber-900 border-b border-amber-200">
                  <tr>
                    <th class="p-2 text-start">${esc(t("docType"))}</th>
                    <th class="p-2 text-start">${esc(t("docNumber"))}</th>
                    <th class="p-2 text-start">${esc(t("docDate"))}</th>
                    <th class="p-2 text-start">${esc(t("status"))}</th>
                    <th class="p-2 text-start">Party / Warehouse</th>
                    <th class="p-2 text-end">${esc(t("total"))}</th>
                  </tr>
                </thead>
                <tbody class="divide-y divide-amber-100">
                  ${(preCloseAudit?.pendingDocuments ?? []).map(p => `
                    <tr>
                      <td class="p-2 font-medium">${esc(p.documentType)}</td>
                      <td class="p-2 font-mono font-bold">${esc(p.documentNumber)}</td>
                      <td class="p-2 font-mono text-ink-muted">${p.documentDate}</td>
                      <td class="p-2"><span class="px-1.5 py-0.5 rounded bg-amber-200 text-amber-900 text-[10px] font-bold">Draft</span></td>
                      <td class="p-2">${esc(p.partyOrWarehouse)}</td>
                      <td class="p-2 text-end font-mono">${p.amount.toLocaleString()}</td>
                    </tr>
                  `).join("")}
                </tbody>
              </table>
            </div>
          </div>
        `}

        ${(preCloseAudit?.warnings?.length ?? 0) > 0 ? `
          <div class="p-4 rounded-control bg-amber-50/70 border border-amber-200 text-amber-900 text-xs space-y-2">
            <div class="flex items-center gap-2 font-bold">
              <span>🔔</span>
              <span>${esc(t("closingCustodyWarnings"))} (${preCloseAudit.warnings.length})</span>
            </div>
            <ul class="space-y-1 text-[11px] list-disc ps-5">
              ${preCloseAudit.warnings.map(w => `
                <li>
                  <span class="font-mono font-semibold">${esc(w.referenceNumber)}</span>:
                  ${esc(localizedName(w.messageAr, w.messageEn))}
                  ${w.date ? `<span class="text-amber-700 font-mono">(${w.date})</span>` : ""}
                </li>
              `).join("")}
            </ul>
          </div>
        ` : ""}
      </div>

      <!-- Historical Financial Periods Table -->
      <div class="space-y-3">
        <h3 class="text-sm font-bold text-ink">${esc(t("historicalPeriods"))}</h3>

        <div class="overflow-x-auto rounded-control border border-border bg-surface shadow-xs">
          <table class="w-full text-xs text-start">
            <thead class="bg-surface-muted text-ink-secondary border-b border-border">
              <tr>
                <th class="p-3 text-start">${esc(t("financialYear"))}</th>
                <th class="p-3 text-start">${esc(t("startDate"))} - ${esc(t("endDate"))}</th>
                <th class="p-3 text-center">${esc(t("status"))}</th>
                <th class="p-3 text-end">${esc(t("netSales"))}</th>
                <th class="p-3 text-end">${esc(t("netProfit"))}</th>
                <th class="p-3 text-start">${esc(t("closedAt"))}</th>
                <th class="p-3 text-start">${esc(t("closedBy"))}</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-border">
              ${periods.map(p => `
                <tr class="hover:bg-canvas/50 transition-colors">
                  <td class="p-3 font-bold text-ink">${esc(localizedName(p.nameAr, p.nameEn))}</td>
                  <td class="p-3 font-mono text-ink-muted">${p.startDate} ~ ${p.endDate}</td>
                  <td class="p-3 text-center">
                    <span class="px-2 py-0.5 rounded-full text-[10px] font-bold ${p.status === FinancialPeriodStatus.Open ? "bg-emerald-100 text-emerald-800" : "bg-neutral-100 text-neutral-800"}">
                      ${p.status === FinancialPeriodStatus.Open ? "Open" : "Closed"}
                    </span>
                  </td>
                  <td class="p-3 text-end font-mono font-bold text-ink">${p.netSalesRevenue.toLocaleString()}</td>
                  <td class="p-3 text-end font-mono font-bold ${p.netProfit >= 0 ? "text-emerald-700" : "text-rose-700"}">${p.netProfit.toLocaleString()}</td>
                  <td class="p-3 font-mono text-ink-muted">${p.closedAtUtc ? p.closedAtUtc.replace("T", " ").substring(0, 16) : "—"}</td>
                  <td class="p-3 text-ink-secondary">${esc(p.closedBy || "—")}</td>
                </tr>
              `).join("")}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  `;
}
function renderClosePeriodModal() {
    if (!activePeriod)
        return "";
    return `
    <div class="fixed inset-0 z-50 bg-black/40 backdrop-blur-xs flex items-center justify-center p-4">
      <div class="bg-surface border border-emerald-300 rounded-control shadow-2xl w-full max-w-md overflow-hidden">
        <div class="p-4 border-b border-emerald-200 bg-emerald-50 flex items-center justify-between text-emerald-900">
          <h3 class="text-sm font-bold flex items-center gap-2">
            <span>⚖️</span> ${esc(t("closeFiscalYearBtn"))}: ${esc(activePeriod.year)}
          </h3>
          <button type="button" data-action="close-modal" class="text-emerald-700 hover:text-emerald-900 text-sm font-bold">✕</button>
        </div>

        <form data-form="execute-close" class="p-5 space-y-4 text-xs">
          <div class="p-3 rounded-control bg-emerald-50/70 border border-emerald-200 text-emerald-900 leading-relaxed text-xs">
            <strong>${esc(t("closingWarning"))}</strong>
          </div>

          <div>
            <label class="label-text">${esc(t("closingNotes"))} (Optional)</label>
            <textarea name="closingNotes" rows="2" placeholder="e.g. Audit completed and all inventories reconciled." class="input-field text-xs py-1.5">${esc(closingNotes)}</textarea>
          </div>

          <div>
            <label class="label-text font-bold text-emerald-900">${esc(t("typeCloseToConfirm"))} *</label>
            <input type="text" name="confirmationText" required placeholder="CLOSE" class="input-field text-xs py-1.5 font-mono font-bold tracking-wider uppercase border-emerald-300 focus:border-emerald-500" />
          </div>

          <div class="flex items-center justify-end gap-2 pt-4 border-t border-border">
            <button type="button" data-action="close-modal" class="btn-secondary text-xs px-3 py-1.5">
              ${esc(t("cancel"))}
            </button>
            <button type="submit" class="btn-primary text-xs px-4 py-1.5 bg-emerald-700 hover:bg-emerald-800 text-white border-transparent">
              ${esc(t("closeFiscalYearBtn"))}
            </button>
          </div>
        </form>
      </div>
    </div>
  `;
}
// ==========================================
// Event Listeners & Actions
// ==========================================
function attachEventListeners(container) {
    // Tabs Navigation
    container.querySelectorAll("button[data-tab]").forEach(btn => {
        btn.addEventListener("click", async () => {
            activeTab = btn.getAttribute("data-tab");
            await loadActiveTabData();
            render(container);
        });
    });
    // Modal Closers
    container.querySelectorAll("button[data-action='close-modal']").forEach(btn => {
        btn.addEventListener("click", () => {
            editingSequence = null;
            inspectingLog = null;
            isCreateBackupOpen = false;
            isRestoreOpen = false;
            restoringBackup = null;
            isCloseModalOpen = false;
            render(container);
        });
    });
    // --- Tab 1 Events ---
    container.querySelectorAll("button[data-action='edit-seq']").forEach(btn => {
        btn.addEventListener("click", () => {
            const type = parseInt(btn.getAttribute("data-type") || "0", 10);
            const year = parseInt(btn.getAttribute("data-year") || "0", 10);
            editingSequence = sequences.find(s => s.documentType === type && s.year === year) || null;
            render(container);
        });
    });
    const saveSeqForm = container.querySelector("form[data-form='save-seq']");
    if (saveSeqForm && editingSequence) {
        saveSeqForm.addEventListener("submit", async (e) => {
            e.preventDefault();
            const seq = editingSequence;
            if (!seq)
                return;
            const formData = new FormData(saveSeqForm);
            const req = {
                prefix: formData.get("prefix"),
                digits: parseInt(formData.get("digits"), 10),
                includeYear: formData.get("includeYear") === "on",
                nextSequence: formData.get("nextSequence") ? parseInt(formData.get("nextSequence"), 10) : undefined
            };
            try {
                await bridge.put(`api/v1/system-operations/sequences/${seq.documentType}/${seq.year}`, req);
                showToast(t("sequenceUpdated"), "success");
                editingSequence = null;
                await loadActiveTabData();
                render(container);
            }
            catch (err) {
                showToast(err.message || "Failed to update sequence", "error");
            }
        });
    }
    // --- Tab 2 Events (Audit) ---
    const applyAuditBtn = container.querySelector("button[data-action='apply-audit-filter']");
    if (applyAuditBtn) {
        applyAuditBtn.addEventListener("click", async () => {
            auditActionFilter = container.querySelector("input[data-audit='action']")?.value.trim() || "";
            auditEntityFilter = container.querySelector("input[data-audit='entity']")?.value.trim() || "";
            auditUserFilter = container.querySelector("input[data-audit='user']")?.value.trim() || "";
            auditSearch = container.querySelector("input[data-audit='search']")?.value.trim() || "";
            auditPageNumber = 1;
            await loadActiveTabData();
            render(container);
        });
    }
    const resetAuditBtn = container.querySelector("button[data-action='reset-audit-filter']");
    if (resetAuditBtn) {
        resetAuditBtn.addEventListener("click", async () => {
            auditActionFilter = "";
            auditEntityFilter = "";
            auditUserFilter = "";
            auditSearch = "";
            auditPageNumber = 1;
            await loadActiveTabData();
            render(container);
        });
    }
    container.querySelectorAll("button[data-action='inspect-log']").forEach(btn => {
        btn.addEventListener("click", () => {
            const id = parseInt(btn.getAttribute("data-id") || "0", 10);
            inspectingLog = auditLogs.find(l => l.id === id) || null;
            render(container);
        });
    });
    const exportAuditBtn = container.querySelector("button[data-action='export-audit']");
    if (exportAuditBtn) {
        exportAuditBtn.addEventListener("click", async () => {
            const isArabic = getLang() === "ar";
            const params = new URLSearchParams();
            if (auditActionFilter)
                params.append("action", auditActionFilter);
            if (auditEntityFilter)
                params.append("entityName", auditEntityFilter);
            if (auditUserFilter)
                params.append("username", auditUserFilter);
            if (auditSearch)
                params.append("search", auditSearch);
            params.append("isArabic", String(isArabic));
            try {
                await bridge.exportFile(`api/v1/system-operations/audit-logs/export?${params.toString()}`);
            }
            catch (err) {
                showToast(formatApiError(err), "error");
                render(container);
            }
        });
    }
    const auditPrev = container.querySelector("button[data-action='audit-prev']");
    if (auditPrev) {
        auditPrev.addEventListener("click", async () => {
            if (auditPageNumber > 1) {
                auditPageNumber--;
                await loadActiveTabData();
                render(container);
            }
        });
    }
    const auditNext = container.querySelector("button[data-action='audit-next']");
    if (auditNext) {
        auditNext.addEventListener("click", async () => {
            auditPageNumber++;
            await loadActiveTabData();
            render(container);
        });
    }
    // --- Tab 3 Events (Backup) ---
    const openCreateBackupBtn = container.querySelector("button[data-action='open-create-backup']");
    if (openCreateBackupBtn) {
        openCreateBackupBtn.addEventListener("click", () => {
            isCreateBackupOpen = true;
            render(container);
        });
    }
    const executeBackupForm = container.querySelector("form[data-form='execute-backup']");
    if (executeBackupForm) {
        executeBackupForm.addEventListener("submit", async (e) => {
            e.preventDefault();
            const formData = new FormData(executeBackupForm);
            const customPath = formData.get("customPath")?.trim() || undefined;
            const notes = formData.get("notes")?.trim() || undefined;
            try {
                await bridge.post("api/v1/system-operations/backups", { customDestinationPath: customPath, notes });
                showToast(t("backupCreatedSuccess"), "success");
                isCreateBackupOpen = false;
                await loadActiveTabData();
                render(container);
            }
            catch (err) {
                showToast(err.message || "Backup creation failed", "error");
            }
        });
    }
    container.querySelectorAll("button[data-action='open-restore']").forEach(btn => {
        btn.addEventListener("click", () => {
            const id = parseInt(btn.getAttribute("data-id") || "0", 10);
            restoringBackup = backupHistory.find(b => b.id === id) || null;
            isRestoreOpen = true;
            render(container);
        });
    });
    const executeRestoreForm = container.querySelector("form[data-form='execute-restore']");
    if (executeRestoreForm) {
        executeRestoreForm.addEventListener("submit", async (e) => {
            e.preventDefault();
            const backup = restoringBackup;
            if (!backup)
                return;
            const formData = new FormData(executeRestoreForm);
            const confirmText = formData.get("confirmationText")?.trim() || "";
            if (confirmText !== "RESTORE") {
                showToast("Confirmation must be 'RESTORE'", "error");
                return;
            }
            try {
                await bridge.post("api/v1/system-operations/restore", {
                    backupFilePath: backup.filePath,
                    confirmationText: confirmText
                });
                showToast(t("restoreSuccess"), "success");
                isRestoreOpen = false;
                restoringBackup = null;
                await loadActiveTabData();
                render(container);
            }
            catch (err) {
                showToast(err.message || "Restore execution failed", "error");
            }
        });
    }
    // --- Tab 4 Events (Closing) ---
    const refreshPrecloseBtn = container.querySelector("button[data-action='refresh-preclose']");
    if (refreshPrecloseBtn) {
        refreshPrecloseBtn.addEventListener("click", async () => {
            await loadActiveTabData();
            render(container);
        });
    }
    const openCloseModalBtn = container.querySelector("button[data-action='open-close-modal']");
    if (openCloseModalBtn) {
        openCloseModalBtn.addEventListener("click", () => {
            isCloseModalOpen = true;
            render(container);
        });
    }
    const executeCloseForm = container.querySelector("form[data-form='execute-close']");
    if (executeCloseForm) {
        executeCloseForm.addEventListener("submit", async (e) => {
            e.preventDefault();
            const period = activePeriod;
            if (!period)
                return;
            const formData = new FormData(executeCloseForm);
            const confirmText = formData.get("confirmationText")?.trim() || "";
            const notes = formData.get("closingNotes")?.trim() || undefined;
            if (confirmText !== "CLOSE") {
                showToast("Confirmation must be 'CLOSE'", "error");
                return;
            }
            try {
                const req = {
                    periodId: period.id,
                    closingNotes: notes,
                    confirmationText: confirmText
                };
                await bridge.post("api/v1/system-operations/periods/close", req);
                showToast(t("yearClosedSuccess"), "success");
                isCloseModalOpen = false;
                await loadActiveTabData();
                render(container);
            }
            catch (err) {
                showToast(err.message || "Failed to close financial period", "error");
            }
        });
    }
}

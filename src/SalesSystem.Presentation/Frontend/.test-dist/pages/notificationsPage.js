import { bridge } from "../bridge/apiClient";
import { esc } from "../components/ui";
import { getLang, localizedName, t } from "../i18n/translations";
export function renderNotificationsPage(container, onNavigateEntity) {
    let summary = {
        totalUnreadCount: 0,
        inventoryUnreadCount: 0,
        customerFinancialUnreadCount: 0,
        supplierFinancialUnreadCount: 0,
        backupUnreadCount: 0,
        criticalCount: 0
    };
    let notifications = [];
    let totalCount = 0;
    let pageNumber = 1;
    const pageSize = 15;
    let selectedCategory = null;
    let selectedSeverity = null;
    let selectedIsRead = null;
    let searchTerm = "";
    let isLoading = false;
    let isSettingsOpen = false;
    let settingsDraft = null;
    async function loadSummary() {
        try {
            summary = await bridge.get("api/v1/notifications/summary");
        }
        catch {
            // Graceful fallback
        }
    }
    async function loadNotifications() {
        isLoading = true;
        render();
        try {
            const query = new URLSearchParams();
            query.set("pageNumber", String(pageNumber));
            query.set("pageSize", String(pageSize));
            if (selectedCategory !== null)
                query.set("category", String(selectedCategory));
            if (selectedSeverity !== null)
                query.set("severity", String(selectedSeverity));
            if (selectedIsRead !== null)
                query.set("isRead", String(selectedIsRead));
            if (searchTerm.trim())
                query.set("searchTerm", searchTerm.trim());
            const res = await bridge.get(`api/v1/notifications?${query.toString()}`);
            notifications = res.items;
            totalCount = res.totalCount;
        }
        catch {
            notifications = [];
            totalCount = 0;
        }
        finally {
            isLoading = false;
            render();
        }
    }
    async function markAsRead(id) {
        try {
            await bridge.post(`api/v1/notifications/${id}/read`, {});
            await Promise.all([loadSummary(), loadNotifications()]);
        }
        catch (err) {
            alert(err instanceof Error ? err.message : "Failed to mark as read.");
        }
    }
    async function markAllAsRead() {
        try {
            const url = selectedCategory !== null
                ? `api/v1/notifications/read-all?category=${selectedCategory}`
                : "api/v1/notifications/read-all";
            await bridge.post(url, {});
            await Promise.all([loadSummary(), loadNotifications()]);
        }
        catch (err) {
            alert(err instanceof Error ? err.message : "Failed to mark all as read.");
        }
    }
    async function scanNow() {
        try {
            await bridge.post("api/v1/notifications/generate", {});
            await Promise.all([loadSummary(), loadNotifications()]);
        }
        catch (err) {
            alert(err instanceof Error ? err.message : "Failed to run scan.");
        }
    }
    async function openSettingsModal() {
        try {
            settingsDraft = await bridge.get("api/v1/notifications/settings");
            isSettingsOpen = true;
            render();
        }
        catch (err) {
            alert(err instanceof Error ? err.message : "Failed to load notification settings.");
        }
    }
    async function saveSettings(req) {
        try {
            settingsDraft = await bridge.put("api/v1/notifications/settings", req);
            isSettingsOpen = false;
            await Promise.all([loadSummary(), loadNotifications()]);
            alert(t("saveSettings") + " - OK");
        }
        catch (err) {
            alert(err instanceof Error ? err.message : "Failed to save notification settings.");
        }
    }
    function getSeverityClass(severity) {
        switch (severity) {
            case 3: // Critical
                return {
                    border: "border-s-4 border-red-500",
                    bg: "bg-red-500/5",
                    text: "text-red-700 dark:text-red-400",
                    badge: "bg-red-100 text-red-800 dark:bg-red-900/40 dark:text-red-300"
                };
            case 2: // Warning
                return {
                    border: "border-s-4 border-amber-500",
                    bg: "bg-amber-500/5",
                    text: "text-amber-700 dark:text-amber-400",
                    badge: "bg-amber-100 text-amber-800 dark:bg-amber-900/40 dark:text-amber-300"
                };
            default: // Info
                return {
                    border: "border-s-4 border-blue-500",
                    bg: "bg-blue-500/5",
                    text: "text-blue-700 dark:text-blue-400",
                    badge: "bg-blue-100 text-blue-800 dark:bg-blue-900/40 dark:text-blue-300"
                };
        }
    }
    function getCategoryName(category) {
        switch (category) {
            case 1: return t("categoryInventory");
            case 2: return t("categoryCustomerFinancial");
            case 3: return t("categorySupplierFinancial");
            case 4: return t("categoryBackup");
            default: return t("categorySystem");
        }
    }
    function formatRelativeDate(isoStr) {
        try {
            const date = new Date(isoStr);
            return date.toLocaleString(getLang() === "ar" ? "ar-EG" : "en-US", {
                year: "numeric",
                month: "short",
                day: "numeric",
                hour: "2-digit",
                minute: "2-digit"
            });
        }
        catch {
            return isoStr;
        }
    }
    function render() {
        const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
        container.innerHTML = `
      <div class="space-y-6">
        <!-- Top Title Bar -->
        <div class="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4 border-b border-border pb-4">
          <div>
            <div class="flex items-center gap-2">
              <span class="inline-flex items-center justify-center w-8 h-8 rounded-full bg-primary-soft text-primary font-bold text-sm">
                🔔
              </span>
              <h1 class="text-xl font-bold text-ink">${esc(t("notificationsCenter"))}</h1>
              ${summary.totalUnreadCount > 0 ? `<span class="bg-red-500 text-white text-xs px-2 py-0.5 rounded-full font-bold">${summary.totalUnreadCount}</span>` : ""}
            </div>
            <p class="text-xs text-ink-muted mt-1">${esc(t("notificationsSubtitle"))}</p>
          </div>

          <div class="flex items-center gap-2 flex-wrap">
            <button type="button" data-action="scan-now" class="btn-secondary text-xs px-3 py-1.5 flex items-center gap-1.5">
              <span>⚡</span> ${esc(t("scanNow"))}
            </button>
            <button type="button" data-action="mark-all-read" class="btn-secondary text-xs px-3 py-1.5 flex items-center gap-1.5">
              <span>✓✓</span> ${esc(t("markAllAsRead"))}
            </button>
            <button type="button" data-action="open-settings" class="btn-primary text-xs px-3 py-1.5 flex items-center gap-1.5">
              <span>⚙️</span> ${esc(t("notificationSettings"))}
            </button>
          </div>
        </div>

        <!-- Metric Cards -->
        <div class="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-6 gap-3">
          <div data-filter-card="all" class="p-3.5 rounded-control border ${selectedCategory === null ? "border-primary bg-primary-soft/30" : "border-border bg-surface"} cursor-pointer hover:border-primary/50 transition-colors">
            <div class="text-[11px] font-medium text-ink-muted">${esc(t("unreadNotifications"))}</div>
            <div class="text-xl font-bold text-ink mt-1">${summary.totalUnreadCount}</div>
          </div>
          <div data-filter-card="1" class="p-3.5 rounded-control border ${selectedCategory === 1 ? "border-primary bg-primary-soft/30" : "border-border bg-surface"} cursor-pointer hover:border-primary/50 transition-colors">
            <div class="text-[11px] font-medium text-ink-muted">${esc(t("categoryInventory"))}</div>
            <div class="text-xl font-bold text-ink mt-1">${summary.inventoryUnreadCount}</div>
          </div>
          <div data-filter-card="2" class="p-3.5 rounded-control border ${selectedCategory === 2 ? "border-primary bg-primary-soft/30" : "border-border bg-surface"} cursor-pointer hover:border-primary/50 transition-colors">
            <div class="text-[11px] font-medium text-ink-muted">${esc(t("categoryCustomerFinancial"))}</div>
            <div class="text-xl font-bold text-ink mt-1">${summary.customerFinancialUnreadCount}</div>
          </div>
          <div data-filter-card="3" class="p-3.5 rounded-control border ${selectedCategory === 3 ? "border-primary bg-primary-soft/30" : "border-border bg-surface"} cursor-pointer hover:border-primary/50 transition-colors">
            <div class="text-[11px] font-medium text-ink-muted">${esc(t("categorySupplierFinancial"))}</div>
            <div class="text-xl font-bold text-ink mt-1">${summary.supplierFinancialUnreadCount}</div>
          </div>
          <div data-filter-card="4" class="p-3.5 rounded-control border ${selectedCategory === 4 ? "border-primary bg-primary-soft/30" : "border-border bg-surface"} cursor-pointer hover:border-primary/50 transition-colors">
            <div class="text-[11px] font-medium text-ink-muted">${esc(t("categoryBackup"))}</div>
            <div class="text-xl font-bold text-ink mt-1">${summary.backupUnreadCount}</div>
          </div>
          <div data-filter-card="critical" class="p-3.5 rounded-control border ${selectedSeverity === 3 ? "border-red-500 bg-red-50/40" : "border-border bg-surface"} cursor-pointer hover:border-red-400 transition-colors">
            <div class="text-[11px] font-medium text-red-600">${esc(t("severityCritical"))}</div>
            <div class="text-xl font-bold text-red-600 mt-1">${summary.criticalCount}</div>
          </div>
        </div>

        <!-- Filter Bar -->
        <div class="p-4 rounded-control border border-border bg-surface flex flex-col md:flex-row gap-3 items-center justify-between">
          <!-- Category Tabs -->
          <div class="flex items-center gap-1.5 flex-wrap w-full md:w-auto">
            <button type="button" data-cat="all" class="px-3 py-1.5 rounded-control text-xs font-medium transition-colors ${selectedCategory === null ? "bg-primary text-white" : "bg-surface-muted text-ink hover:bg-border"}">
              ${esc(t("allNotifications"))}
            </button>
            <button type="button" data-cat="1" class="px-3 py-1.5 rounded-control text-xs font-medium transition-colors ${selectedCategory === 1 ? "bg-primary text-white" : "bg-surface-muted text-ink hover:bg-border"}">
              ${esc(t("categoryInventory"))}
            </button>
            <button type="button" data-cat="2" class="px-3 py-1.5 rounded-control text-xs font-medium transition-colors ${selectedCategory === 2 ? "bg-primary text-white" : "bg-surface-muted text-ink hover:bg-border"}">
              ${esc(t("categoryCustomerFinancial"))}
            </button>
            <button type="button" data-cat="3" class="px-3 py-1.5 rounded-control text-xs font-medium transition-colors ${selectedCategory === 3 ? "bg-primary text-white" : "bg-surface-muted text-ink hover:bg-border"}">
              ${esc(t("categorySupplierFinancial"))}
            </button>
            <button type="button" data-cat="4" class="px-3 py-1.5 rounded-control text-xs font-medium transition-colors ${selectedCategory === 4 ? "bg-primary text-white" : "bg-surface-muted text-ink hover:bg-border"}">
              ${esc(t("categoryBackup"))}
            </button>
          </div>

          <!-- Controls: Status & Search -->
          <div class="flex items-center gap-2 w-full md:w-auto">
            <select data-filter="status" class="input-field text-xs min-h-[34px] py-1">
              <option value="all" ${selectedIsRead === null ? "selected" : ""}>${esc(t("allStatus"))}</option>
              <option value="unread" ${selectedIsRead === false ? "selected" : ""}>${esc(t("unreadNotifications"))}</option>
              <option value="read" ${selectedIsRead === true ? "selected" : ""}>${esc(t("markAsRead"))}</option>
            </select>

            <select data-filter="severity" class="input-field text-xs min-h-[34px] py-1">
              <option value="all" ${selectedSeverity === null ? "selected" : ""}>${esc(t("allSeverities"))}</option>
              <option value="3" ${selectedSeverity === 3 ? "selected" : ""}>${esc(t("severityCritical"))}</option>
              <option value="2" ${selectedSeverity === 2 ? "selected" : ""}>${esc(t("severityWarning"))}</option>
              <option value="1" ${selectedSeverity === 1 ? "selected" : ""}>${esc(t("severityInfo"))}</option>
            </select>

            <div class="relative flex-1 md:w-60">
              <input type="text" data-filter="search" value="${esc(searchTerm)}" placeholder="${esc(t("searchPlaceholder"))}" class="input-field text-xs min-h-[34px] py-1 pe-7" />
              ${searchTerm ? `<button type="button" data-action="clear-search" class="absolute end-2 top-2 text-xs text-ink-muted">✕</button>` : ""}
            </div>
          </div>
        </div>

        <!-- Notifications List -->
        <div class="space-y-3">
          ${isLoading ? `
            <div class="p-12 text-center text-sm text-ink-muted bg-surface rounded-control border border-border">
              ${esc(t("loading"))}...
            </div>
          ` : notifications.length === 0 ? `
            <div class="p-12 text-center text-sm text-ink-muted bg-surface rounded-control border border-border">
              <div class="text-3xl mb-2">🎉</div>
              <p class="font-medium text-ink">${esc(t("noNotificationsFound"))}</p>
            </div>
          ` : notifications.map((n) => {
            const sev = getSeverityClass(n.severity);
            const title = localizedName(n.titleAr, n.titleEn);
            const desc = localizedName(n.descriptionAr, n.descriptionEn);
            const wh = n.warehouseNameAr || n.warehouseNameEn ? localizedName(n.warehouseNameAr ?? "", n.warehouseNameEn ?? "") : null;
            return `
              <div class="p-4 rounded-control border border-border ${sev.border} ${n.isRead ? "bg-surface opacity-80" : "bg-surface shadow-xs"} flex flex-col sm:flex-row sm:items-start justify-between gap-3 transition-all hover:border-primary/40">
                <div class="space-y-1.5 flex-1 min-w-0">
                  <div class="flex items-center gap-2 flex-wrap">
                    ${!n.isRead ? `<span class="w-2 h-2 rounded-full bg-primary shrink-0" title="Unread"></span>` : ""}
                    <span class="text-[10px] font-bold px-2 py-0.5 rounded-full ${sev.badge}">
                      ${esc(getCategoryName(n.category))}
                    </span>
                    <h3 class="text-sm font-bold text-ink truncate">${esc(title)}</h3>
                    <span class="text-[11px] text-ink-muted">${esc(formatRelativeDate(n.timestampUtc))}</span>
                  </div>

                  <p class="text-xs text-ink-secondary leading-relaxed">${esc(desc)}</p>

                  <div class="flex items-center gap-2 pt-1 flex-wrap text-[11px]">
                    ${wh ? `<span class="bg-surface-muted text-ink-secondary px-2 py-0.5 rounded text-[10px]">🏢 ${esc(wh)}</span>` : ""}
                    ${n.referenceNumber ? `
                      <span class="bg-surface-muted text-primary font-mono px-2 py-0.5 rounded text-[10px] cursor-pointer hover:underline" data-entity-type="${esc(n.entityType ?? "")}" data-entity-id="${esc(n.entityId ?? "")}">
                        🔗 ${esc(n.referenceNumber)}
                      </span>
                    ` : ""}
                  </div>
                </div>

                <div class="flex items-center gap-2 self-end sm:self-center shrink-0">
                  ${!n.isRead ? `
                    <button type="button" data-action="mark-read" data-id="${n.id}" class="btn-secondary text-[11px] px-2.5 py-1 text-ink-secondary hover:text-primary">
                      ✓ ${esc(t("markAsRead"))}
                    </button>
                  ` : `
                    <span class="text-[11px] text-ink-muted">✓ ${esc(t("readStatus"))}</span>
                  `}
                </div>
              </div>
            `;
        }).join("")}
        </div>

        <!-- Pagination -->
        ${totalPages > 1 ? `
          <div class="flex items-center justify-between border-t border-border pt-4 text-xs text-ink-secondary">
            <div>${totalCount} ${esc(t("total"))}</div>
            <div class="flex items-center gap-1">
              <button type="button" data-action="prev-page" class="btn-secondary px-3 py-1" ${pageNumber <= 1 ? "disabled" : ""}>
                ${getLang() === "ar" ? "التالي ←" : "← Prev"}
              </button>
              <span class="px-2 font-medium">${pageNumber} / ${totalPages}</span>
              <button type="button" data-action="next-page" class="btn-secondary px-3 py-1" ${pageNumber >= totalPages ? "disabled" : ""}>
                ${getLang() === "ar" ? "← السابق" : "Next →"}
              </button>
            </div>
          </div>
        ` : ""}

        <!-- Settings Modal -->
        ${isSettingsOpen && settingsDraft ? `
          <div class="fixed inset-0 z-50 bg-black/40 backdrop-blur-xs flex items-center justify-center p-4">
            <div class="bg-surface border border-border rounded-control shadow-xl w-full max-w-2xl max-h-[90vh] flex flex-col overflow-hidden">
              <div class="p-4 border-b border-border flex items-center justify-between bg-surface-muted">
                <h3 class="text-sm font-bold text-ink flex items-center gap-2">
                  <span>⚙️</span> ${esc(t("notificationSettings"))}
                </h3>
                <button type="button" data-action="close-settings" class="text-ink-muted hover:text-ink text-sm font-bold">✕</button>
              </div>

              <form data-form="settings" class="p-5 overflow-y-auto space-y-5 text-xs">
                <!-- 1. Inventory Alerts -->
                <div class="p-4 rounded-control border border-border bg-canvas/50 space-y-3">
                  <div class="flex items-center justify-between">
                    <h4 class="font-bold text-sm text-ink">${esc(t("inventoryAlerts"))}</h4>
                    <label class="flex items-center gap-2 cursor-pointer font-medium text-xs">
                      <input type="checkbox" name="enableInventoryNotifications" ${settingsDraft.enableInventoryNotifications ? "checked" : ""} class="checkbox-control" />
                      ${esc(t("enableCategory"))}
                    </label>
                  </div>
                  <div class="grid grid-cols-1 sm:grid-cols-2 gap-3 pt-2">
                    <label class="flex items-center gap-2 cursor-pointer">
                      <input type="checkbox" name="notifyStockZero" ${settingsDraft.notifyStockZero ? "checked" : ""} class="checkbox-control" />
                      <span>${esc(t("typeStockZero"))}</span>
                    </label>
                    <label class="flex items-center gap-2 cursor-pointer">
                      <input type="checkbox" name="notifyStockBelowMinimum" ${settingsDraft.notifyStockBelowMinimum ? "checked" : ""} class="checkbox-control" />
                      <span>${esc(t("typeStockBelowMinimum"))}</span>
                    </label>
                    <label class="flex items-center gap-2 cursor-pointer">
                      <input type="checkbox" name="notifyProductNearExpiration" ${settingsDraft.notifyProductNearExpiration ? "checked" : ""} class="checkbox-control" />
                      <span>${esc(t("typeProductNearExpiration"))}</span>
                    </label>
                    <label class="flex items-center gap-2 cursor-pointer">
                      <input type="checkbox" name="notifyProductExpired" ${settingsDraft.notifyProductExpired ? "checked" : ""} class="checkbox-control" />
                      <span>${esc(t("typeProductExpired"))}</span>
                    </label>
                  </div>
                  <div class="grid grid-cols-1 sm:grid-cols-2 gap-3 pt-2 border-t border-border/50">
                    <div>
                      <label class="label-text">${esc(t("minStockThreshold"))}</label>
                      <input type="number" step="1" min="0" name="defaultMinimumStockThreshold" value="${settingsDraft.defaultMinimumStockThreshold}" class="input-field text-xs py-1" />
                    </div>
                    <div>
                      <label class="label-text">${esc(t("expiryWarningDaysLabel"))}</label>
                      <input type="number" step="1" min="1" max="365" name="expiryWarningDays" value="${settingsDraft.expiryWarningDays}" class="input-field text-xs py-1" />
                    </div>
                  </div>
                </div>

                <!-- 2. Customer Financial Alerts -->
                <div class="p-4 rounded-control border border-border bg-canvas/50 space-y-3">
                  <div class="flex items-center justify-between">
                    <h4 class="font-bold text-sm text-ink">${esc(t("customerAlerts"))}</h4>
                    <label class="flex items-center gap-2 cursor-pointer font-medium text-xs">
                      <input type="checkbox" name="enableCustomerFinancialNotifications" ${settingsDraft.enableCustomerFinancialNotifications ? "checked" : ""} class="checkbox-control" />
                      ${esc(t("enableCategory"))}
                    </label>
                  </div>
                  <div class="grid grid-cols-1 sm:grid-cols-2 gap-3 pt-2">
                    <label class="flex items-center gap-2 cursor-pointer">
                      <input type="checkbox" name="notifyCustomerPaymentOverdue" ${settingsDraft.notifyCustomerPaymentOverdue ? "checked" : ""} class="checkbox-control" />
                      <span>${esc(t("typeCustomerPaymentOverdue"))}</span>
                    </label>
                    <label class="flex items-center gap-2 cursor-pointer">
                      <input type="checkbox" name="notifyCustomerPaymentDueSoon" ${settingsDraft.notifyCustomerPaymentDueSoon ? "checked" : ""} class="checkbox-control" />
                      <span>${esc(t("typeCustomerPaymentDueSoon"))}</span>
                    </label>
                    <label class="flex items-center gap-2 cursor-pointer sm:col-span-2">
                      <input type="checkbox" name="notifyCustomerCreditLimitWarning" ${settingsDraft.notifyCustomerCreditLimitWarning ? "checked" : ""} class="checkbox-control" />
                      <span>${esc(t("typeCustomerCreditLimitWarning"))}</span>
                    </label>
                  </div>
                  <div class="pt-2 border-t border-border/50">
                    <label class="label-text">${esc(t("customerDueSoonDaysLabel"))}</label>
                    <input type="number" step="1" min="1" max="90" name="customerPaymentDueSoonDays" value="${settingsDraft.customerPaymentDueSoonDays}" class="input-field text-xs py-1 max-w-xs" />
                  </div>
                </div>

                <!-- 3. Supplier Financial Alerts -->
                <div class="p-4 rounded-control border border-border bg-canvas/50 space-y-3">
                  <div class="flex items-center justify-between">
                    <h4 class="font-bold text-sm text-ink">${esc(t("supplierAlerts"))}</h4>
                    <label class="flex items-center gap-2 cursor-pointer font-medium text-xs">
                      <input type="checkbox" name="enableSupplierFinancialNotifications" ${settingsDraft.enableSupplierFinancialNotifications ? "checked" : ""} class="checkbox-control" />
                      ${esc(t("enableCategory"))}
                    </label>
                  </div>
                  <div class="grid grid-cols-1 sm:grid-cols-2 gap-3 pt-2">
                    <label class="flex items-center gap-2 cursor-pointer">
                      <input type="checkbox" name="notifySupplierPaymentDue" ${settingsDraft.notifySupplierPaymentDue ? "checked" : ""} class="checkbox-control" />
                      <span>${esc(t("typeSupplierPaymentDue"))}</span>
                    </label>
                    <label class="flex items-center gap-2 cursor-pointer">
                      <input type="checkbox" name="notifySupplierPayableReminder" ${settingsDraft.notifySupplierPayableReminder ? "checked" : ""} class="checkbox-control" />
                      <span>${esc(t("typeSupplierPayableReminder"))}</span>
                    </label>
                  </div>
                  <div class="pt-2 border-t border-border/50">
                    <label class="label-text">${esc(t("supplierDueSoonDaysLabel"))}</label>
                    <input type="number" step="1" min="1" max="90" name="supplierPaymentDueSoonDays" value="${settingsDraft.supplierPaymentDueSoonDays}" class="input-field text-xs py-1 max-w-xs" />
                  </div>
                </div>

                <!-- 4. Backup Alerts & System -->
                <div class="p-4 rounded-control border border-border bg-canvas/50 space-y-3">
                  <div class="flex items-center justify-between">
                    <h4 class="font-bold text-sm text-ink">${esc(t("backupAlerts"))}</h4>
                    <label class="flex items-center gap-2 cursor-pointer font-medium text-xs">
                      <input type="checkbox" name="enableBackupNotifications" ${settingsDraft.enableBackupNotifications ? "checked" : ""} class="checkbox-control" />
                      ${esc(t("enableCategory"))}
                    </label>
                  </div>
                  <div class="grid grid-cols-1 sm:grid-cols-2 gap-3 pt-2">
                    <label class="flex items-center gap-2 cursor-pointer">
                      <input type="checkbox" name="notifyBackupReminder" ${settingsDraft.notifyBackupReminder ? "checked" : ""} class="checkbox-control" />
                      <span>${esc(t("typeBackupReminder"))}</span>
                    </label>
                  </div>
                  <div class="grid grid-cols-1 sm:grid-cols-2 gap-3 pt-2 border-t border-border/50">
                    <div>
                      <label class="label-text">${esc(t("backupDaysLabel"))}</label>
                      <input type="number" step="1" min="1" max="90" name="backupReminderDays" value="${settingsDraft.backupReminderDays}" class="input-field text-xs py-1" />
                    </div>
                    <div>
                      <label class="label-text">${esc(t("refreshMinutes"))}</label>
                      <input type="number" step="1" min="1" max="1440" name="notificationRefreshMinutes" value="${settingsDraft.notificationRefreshMinutes}" class="input-field text-xs py-1" />
                    </div>
                  </div>
                </div>

                <div class="flex items-center justify-end gap-2 pt-2 border-t border-border">
                  <button type="button" data-action="close-settings" class="btn-secondary text-xs px-4 py-2">${esc(t("cancel"))}</button>
                  <button type="submit" class="btn-primary text-xs px-4 py-2">${esc(t("saveSettings"))}</button>
                </div>
              </form>
            </div>
          </div>
        ` : ""}
      </div>
    `;
        bindEvents();
    }
    function bindEvents() {
        // Metric card clicks
        container.querySelectorAll("[data-filter-card]").forEach((card) => {
            card.addEventListener("click", () => {
                const val = card.dataset.filterCard;
                if (val === "all") {
                    selectedCategory = null;
                    selectedSeverity = null;
                }
                else if (val === "critical") {
                    selectedSeverity = 3;
                }
                else {
                    selectedCategory = Number(val);
                    selectedSeverity = null;
                }
                pageNumber = 1;
                void loadNotifications();
            });
        });
        // Category Tabs
        container.querySelectorAll("[data-cat]").forEach((btn) => {
            btn.addEventListener("click", () => {
                const cat = btn.dataset.cat;
                selectedCategory = cat === "all" ? null : Number(cat);
                pageNumber = 1;
                void loadNotifications();
            });
        });
        // Status filter
        const statusSelect = container.querySelector("[data-filter='status']");
        statusSelect?.addEventListener("change", () => {
            if (statusSelect.value === "unread")
                selectedIsRead = false;
            else if (statusSelect.value === "read")
                selectedIsRead = true;
            else
                selectedIsRead = null;
            pageNumber = 1;
            void loadNotifications();
        });
        // Severity filter
        const severitySelect = container.querySelector("[data-filter='severity']");
        severitySelect?.addEventListener("change", () => {
            selectedSeverity = severitySelect.value === "all" ? null : Number(severitySelect.value);
            pageNumber = 1;
            void loadNotifications();
        });
        // Search input
        const searchInput = container.querySelector("[data-filter='search']");
        let searchDebounce;
        searchInput?.addEventListener("input", () => {
            window.clearTimeout(searchDebounce);
            searchDebounce = window.setTimeout(() => {
                searchTerm = searchInput.value;
                pageNumber = 1;
                void loadNotifications();
            }, 300);
        });
        container.querySelector("[data-action='clear-search']")?.addEventListener("click", () => {
            searchTerm = "";
            pageNumber = 1;
            void loadNotifications();
        });
        // Mark as read buttons
        container.querySelectorAll("[data-action='mark-read']").forEach((btn) => {
            btn.addEventListener("click", () => {
                const id = Number(btn.dataset.id);
                if (id)
                    void markAsRead(id);
            });
        });
        // Header actions
        container.querySelector("[data-action='mark-all-read']")?.addEventListener("click", () => {
            void markAllAsRead();
        });
        container.querySelector("[data-action='scan-now']")?.addEventListener("click", () => {
            void scanNow();
        });
        container.querySelector("[data-action='open-settings']")?.addEventListener("click", () => {
            void openSettingsModal();
        });
        container.querySelectorAll("[data-action='close-settings']").forEach((btn) => {
            btn.addEventListener("click", () => {
                isSettingsOpen = false;
                render();
            });
        });
        // Settings form submit
        const settingsForm = container.querySelector("[data-form='settings']");
        settingsForm?.addEventListener("submit", (e) => {
            e.preventDefault();
            const fd = new FormData(settingsForm);
            const chk = (name) => fd.get(name) !== null;
            const num = (name, fallback) => {
                const val = Number(fd.get(name));
                return Number.isFinite(val) ? val : fallback;
            };
            const req = {
                enableInventoryNotifications: chk("enableInventoryNotifications"),
                enableCustomerFinancialNotifications: chk("enableCustomerFinancialNotifications"),
                enableSupplierFinancialNotifications: chk("enableSupplierFinancialNotifications"),
                enableBackupNotifications: chk("enableBackupNotifications"),
                notifyStockBelowMinimum: chk("notifyStockBelowMinimum"),
                notifyStockZero: chk("notifyStockZero"),
                notifyProductNearExpiration: chk("notifyProductNearExpiration"),
                notifyProductExpired: chk("notifyProductExpired"),
                defaultMinimumStockThreshold: num("defaultMinimumStockThreshold", 5),
                expiryWarningDays: num("expiryWarningDays", 30),
                notifyCustomerPaymentOverdue: chk("notifyCustomerPaymentOverdue"),
                notifyCustomerPaymentDueSoon: chk("notifyCustomerPaymentDueSoon"),
                notifyCustomerCreditLimitWarning: chk("notifyCustomerCreditLimitWarning"),
                customerPaymentDueSoonDays: num("customerPaymentDueSoonDays", 3),
                notifySupplierPaymentDue: chk("notifySupplierPaymentDue"),
                notifySupplierPayableReminder: chk("notifySupplierPayableReminder"),
                supplierPaymentDueSoonDays: num("supplierPaymentDueSoonDays", 3),
                notifyBackupReminder: chk("notifyBackupReminder"),
                backupReminderDays: num("backupReminderDays", 7),
                notificationRefreshMinutes: num("notificationRefreshMinutes", 15)
            };
            void saveSettings(req);
        });
        // Pagination
        container.querySelector("[data-action='prev-page']")?.addEventListener("click", () => {
            if (pageNumber > 1) {
                pageNumber--;
                void loadNotifications();
            }
        });
        container.querySelector("[data-action='next-page']")?.addEventListener("click", () => {
            pageNumber++;
            void loadNotifications();
        });
        // Entity links
        container.querySelectorAll("[data-entity-type]").forEach((el) => {
            el.addEventListener("click", () => {
                const type = el.dataset.entityType;
                const id = el.dataset.entityId;
                if (type && id && onNavigateEntity) {
                    onNavigateEntity(type, id);
                }
            });
        });
    }
    // Initial load
    void Promise.all([loadSummary(), loadNotifications()]);
}

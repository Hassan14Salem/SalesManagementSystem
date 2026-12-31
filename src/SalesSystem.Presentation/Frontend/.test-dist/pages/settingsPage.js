import { bridge, formatApiError } from "../bridge/apiClient";
import { esc, showToast } from "../components/ui";
import { t } from "../i18n/translations";
import { formatCurrencyPreview, formatDocNumberPreview } from "../state/runtimeSettings";
export function renderSettingsPage(container, onSettingsSaved) {
    let activeTab = "company";
    let draft = null;
    let pendingLogoBase64 = null;
    let pendingLogoType = null;
    let clearLogo = false;
    let saving = false;
    async function load() {
        container.innerHTML = `<div class="card p-10 text-center text-sm text-ink-muted">${esc(t("loading"))}</div>`;
        try {
            draft = await bridge.get("api/v1/settings");
            pendingLogoBase64 = null;
            pendingLogoType = null;
            clearLogo = false;
            render();
        }
        catch (err) {
            container.innerHTML = `
        <div class="card p-8 text-center space-y-3">
          <div class="text-sm text-danger">${esc(formatApiError(err))}</div>
          <button type="button" data-retry class="btn-secondary">${esc(t("retry"))}</button>
        </div>
      `;
            container.querySelector("[data-retry]")?.addEventListener("click", () => void load());
        }
    }
    function syncInputsToDraft() {
        if (!draft)
            return;
        const val = (name) => container.querySelector(`[name="${name}"]`)?.value;
        const chk = (name) => container.querySelector(`[name="${name}"]`)?.checked;
        if (activeTab === "company") {
            draft.companyNameAr = val("companyNameAr") ?? draft.companyNameAr;
            draft.companyNameEn = val("companyNameEn") ?? draft.companyNameEn;
            draft.companyAddressAr = val("companyAddressAr") ?? draft.companyAddressAr;
            draft.companyAddressEn = val("companyAddressEn") ?? draft.companyAddressEn;
            draft.primaryPhone = val("primaryPhone") ?? draft.primaryPhone;
            draft.secondaryPhone = val("secondaryPhone") ?? draft.secondaryPhone;
            draft.email = val("email") ?? draft.email;
            draft.website = val("website") ?? draft.website;
            draft.taxRegistrationNumber = val("taxRegistrationNumber") ?? draft.taxRegistrationNumber;
        }
        else if (activeTab === "financial") {
            draft.currencyCode = val("currencyCode") ?? draft.currencyCode;
            draft.currencyNameAr = val("currencyNameAr") ?? draft.currencyNameAr;
            draft.currencyNameEn = val("currencyNameEn") ?? draft.currencyNameEn;
            draft.currencySymbol = val("currencySymbol") ?? draft.currencySymbol;
            draft.currencyDecimalPlaces = Number(val("currencyDecimalPlaces") ?? draft.currencyDecimalPlaces);
            draft.currencySymbolPosition = Number(val("currencySymbolPosition") ?? draft.currencySymbolPosition);
            draft.financialYearMode = Number(val("financialYearMode") ?? draft.financialYearMode);
            if (draft.financialYearMode === 1) {
                const yr = Number(val("standardYear") ?? new Date().getFullYear());
                draft.financialYearStartDate = `${yr}-01-01`;
                draft.financialYearEndDate = `${yr}-12-31`;
            }
            else {
                draft.financialYearStartDate = val("financialYearStartDate") ?? draft.financialYearStartDate;
                draft.financialYearEndDate = val("financialYearEndDate") ?? draft.financialYearEndDate;
            }
            draft.isTaxEnabled = chk("isTaxEnabled") ?? draft.isTaxEnabled;
            draft.defaultTaxRate = Number(val("defaultTaxRate") ?? draft.defaultTaxRate);
            draft.pricesIncludeTax = chk("pricesIncludeTax") ?? draft.pricesIncludeTax;
        }
        else if (activeTab === "invoices") {
            draft.salesInvoicePrefix = val("salesInvoicePrefix") ?? draft.salesInvoicePrefix;
            draft.purchaseInvoicePrefix = val("purchaseInvoicePrefix") ?? draft.purchaseInvoicePrefix;
            draft.salesReturnPrefix = val("salesReturnPrefix") ?? draft.salesReturnPrefix;
            draft.purchaseReturnPrefix = val("purchaseReturnPrefix") ?? draft.purchaseReturnPrefix;
            draft.inventoryTransferPrefix = val("inventoryTransferPrefix") ?? draft.inventoryTransferPrefix;
            draft.receiptPrefix = val("receiptPrefix") ?? draft.receiptPrefix;
            draft.paymentPrefix = val("paymentPrefix") ?? draft.paymentPrefix;
            draft.documentSequenceDigits = Number(val("documentSequenceDigits") ?? draft.documentSequenceDigits);
            draft.includeYearInDocumentNumber = chk("includeYearInDocumentNumber") ?? draft.includeYearInDocumentNumber;
            draft.invoicePaperSize = Number(val("invoicePaperSize") ?? draft.invoicePaperSize);
            draft.showCompanyLogoOnInvoices = chk("showCompanyLogoOnInvoices") ?? draft.showCompanyLogoOnInvoices;
            draft.showCompanyAddressOnInvoices = chk("showCompanyAddressOnInvoices") ?? draft.showCompanyAddressOnInvoices;
            draft.showCompanyPhoneOnInvoices = chk("showCompanyPhoneOnInvoices") ?? draft.showCompanyPhoneOnInvoices;
            draft.showTaxNumberOnInvoices = chk("showTaxNumberOnInvoices") ?? draft.showTaxNumberOnInvoices;
            draft.showBatchAndExpiryOnInvoices = chk("showBatchAndExpiryOnInvoices") ?? draft.showBatchAndExpiryOnInvoices;
            draft.invoiceHeaderTextAr = val("invoiceHeaderTextAr") ?? draft.invoiceHeaderTextAr;
            draft.invoiceHeaderTextEn = val("invoiceHeaderTextEn") ?? draft.invoiceHeaderTextEn;
            draft.invoiceFooterTextAr = val("invoiceFooterTextAr") ?? draft.invoiceFooterTextAr;
            draft.invoiceFooterTextEn = val("invoiceFooterTextEn") ?? draft.invoiceFooterTextEn;
        }
        else if (activeTab === "inventory") {
            draft.allowNegativeStock = chk("allowNegativeStock") ?? draft.allowNegativeStock;
            draft.enableMinimumStockAlerts = chk("enableMinimumStockAlerts") ?? draft.enableMinimumStockAlerts;
            draft.defaultMinimumStockThreshold = Math.floor(Number(val("defaultMinimumStockThreshold") ?? draft.defaultMinimumStockThreshold));
            draft.enableExpiryNotifications = chk("enableExpiryNotifications") ?? draft.enableExpiryNotifications;
            draft.expiryWarningDays = Number(val("expiryWarningDays") ?? draft.expiryWarningDays);
            draft.expiryPolicy = Number(val("expiryPolicy") ?? draft.expiryPolicy);
            draft.notifyLowStock = chk("notifyLowStock") ?? draft.notifyLowStock;
            draft.notifyNearExpiry = chk("notifyNearExpiry") ?? draft.notifyNearExpiry;
            draft.notifyOverdueCustomerBalance = chk("notifyOverdueCustomerBalance") ?? draft.notifyOverdueCustomerBalance;
            draft.notifyOverdueSupplierPayable = chk("notifyOverdueSupplierPayable") ?? draft.notifyOverdueSupplierPayable;
            draft.notifyPendingApprovals = chk("notifyPendingApprovals") ?? draft.notifyPendingApprovals;
            draft.nearExpiryReminderDays = Number(val("nearExpiryReminderDays") ?? draft.nearExpiryReminderDays);
            draft.overdueBalanceReminderDays = Number(val("overdueBalanceReminderDays") ?? draft.overdueBalanceReminderDays);
            draft.notificationRefreshMinutes = Number(val("notificationRefreshMinutes") ?? draft.notificationRefreshMinutes);
        }
        else if (activeTab === "localization") {
            draft.defaultLanguage = val("defaultLanguage") ?? draft.defaultLanguage;
            draft.dateFormat = val("dateFormat") ?? draft.dateFormat;
            draft.numberFormatMode = Number(val("numberFormatMode") ?? draft.numberFormatMode);
            draft.documentOutputLanguage = Number(val("documentOutputLanguage") ?? draft.documentOutputLanguage);
            draft.defaultPageSize = Number(val("defaultPageSize") ?? draft.defaultPageSize);
            draft.compactTables = chk("compactTables") ?? draft.compactTables;
            draft.showDashboardSummary = chk("showDashboardSummary") ?? draft.showDashboardSummary;
        }
    }
    function currentLogoSrc() {
        if (clearLogo)
            return null;
        if (pendingLogoBase64 && pendingLogoType)
            return `data:${pendingLogoType};base64,${pendingLogoBase64}`;
        if (draft?.logoBase64 && draft.logoContentType)
            return `data:${draft.logoContentType};base64,${draft.logoBase64}`;
        return null;
    }
    function renderTabBody(d) {
        if (activeTab === "company") {
            const logoSrc = currentLogoSrc();
            return `
        <div class="space-y-6">
          <div class="card p-5 space-y-4">
            <h3 class="text-base font-semibold text-ink">${esc(t("companyInfoTitle"))}</h3>

            <div class="flex flex-wrap items-center gap-5 p-4 rounded-control bg-surface-muted/50 border border-border">
              <div class="w-20 h-20 rounded-card border border-border bg-surface flex items-center justify-center overflow-hidden shrink-0">
                ${logoSrc
                ? `<img src="${logoSrc}" alt="Logo" class="w-full h-full object-contain p-1" />`
                : `<span class="text-xs text-ink-muted text-center px-2">${esc(t("companyLogo"))}</span>`}
              </div>
              <div class="space-y-2">
                <div class="flex flex-wrap items-center gap-2">
                  <label class="btn-secondary cursor-pointer min-h-[34px] text-xs">
                    ${esc(t("uploadLogo"))}
                    <input type="file" data-logo-file accept="image/png,image/jpeg,image/webp" class="hidden" />
                  </label>
                  ${logoSrc
                ? `<button type="button" data-logo-clear class="btn-danger min-h-[34px] text-xs">${esc(t("removeLogo"))}</button>`
                : ""}
                </div>
                <p class="text-xs text-ink-muted">${esc(t("logoHint"))}</p>
              </div>
            </div>

            <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
              <div>
                <label class="label-text">${esc(t("companyNameAr"))} *</label>
                <input name="companyNameAr" value="${esc(d.companyNameAr)}" class="input-field" required />
              </div>
              <div>
                <label class="label-text">${esc(t("companyNameEn"))} *</label>
                <input name="companyNameEn" value="${esc(d.companyNameEn)}" class="input-field" required />
              </div>
              <div>
                <label class="label-text">${esc(t("primaryPhone"))}</label>
                <input name="primaryPhone" value="${esc(d.primaryPhone ?? "")}" class="input-field" />
              </div>
              <div>
                <label class="label-text">${esc(t("secondaryPhone"))}</label>
                <input name="secondaryPhone" value="${esc(d.secondaryPhone ?? "")}" class="input-field" />
              </div>
              <div>
                <label class="label-text">${esc(t("email"))}</label>
                <input name="email" type="email" value="${esc(d.email ?? "")}" class="input-field" />
              </div>
              <div>
                <label class="label-text">${esc(t("website"))}</label>
                <input name="website" value="${esc(d.website ?? "")}" placeholder="https://example.com" class="input-field" />
              </div>
              <div>
                <label class="label-text">${esc(t("taxRegNumber"))}</label>
                <input name="taxRegistrationNumber" value="${esc(d.taxRegistrationNumber ?? "")}" class="input-field" />
              </div>
              <div></div>
              <div>
                <label class="label-text">${esc(t("addressAr"))}</label>
                <textarea name="companyAddressAr" rows="2" class="input-field">${esc(d.companyAddressAr ?? "")}</textarea>
              </div>
              <div>
                <label class="label-text">${esc(t("addressEn"))}</label>
                <textarea name="companyAddressEn" rows="2" class="input-field">${esc(d.companyAddressEn ?? "")}</textarea>
              </div>
            </div>
          </div>
        </div>
      `;
        }
        if (activeTab === "financial") {
            const startYear = Number(d.financialYearStartDate.slice(0, 4)) || new Date().getFullYear();
            const currencyPreview = formatCurrencyPreview(12500.5, d.currencySymbol, d.currencyDecimalPlaces, d.currencySymbolPosition, d.numberFormatMode);
            return `
        <div class="space-y-6">
          <div class="card p-5 space-y-4">
            <div class="flex flex-wrap items-center justify-between gap-2">
              <h3 class="text-base font-semibold text-ink">${esc(t("financialCurrencyTitle"))}</h3>
              <span data-currency-preview class="rounded-full bg-primary-soft px-3 py-1 text-xs font-semibold text-primary">
                ${esc(t("preview"))}: ${esc(currencyPreview)}
              </span>
            </div>
            <div class="grid grid-cols-1 md:grid-cols-3 gap-4">
              <div>
                <label class="label-text">${esc(t("currencyCode"))} *</label>
                <input name="currencyCode" value="${esc(d.currencyCode)}" class="input-field" maxlength="10" required />
              </div>
              <div>
                <label class="label-text">${esc(t("currencyNameAr"))} *</label>
                <input name="currencyNameAr" value="${esc(d.currencyNameAr)}" class="input-field" required />
              </div>
              <div>
                <label class="label-text">${esc(t("currencyNameEn"))} *</label>
                <input name="currencyNameEn" value="${esc(d.currencyNameEn)}" class="input-field" required />
              </div>
              <div>
                <label class="label-text">${esc(t("currencySymbol"))} *</label>
                <input name="currencySymbol" value="${esc(d.currencySymbol)}" class="input-field" maxlength="15" required />
              </div>
              <div>
                <label class="label-text">${esc(t("decimalPlaces"))}</label>
                <select name="currencyDecimalPlaces" class="input-field">
                  ${[0, 1, 2, 3, 4].map((n) => `<option value="${n}" ${d.currencyDecimalPlaces === n ? "selected" : ""}>${n}</option>`).join("")}
                </select>
              </div>
              <div>
                <label class="label-text">${esc(t("symbolPosition"))}</label>
                <select name="currencySymbolPosition" class="input-field">
                  <option value="1" ${d.currencySymbolPosition === 1 ? "selected" : ""}>${esc(t("beforeAmount"))}</option>
                  <option value="2" ${d.currencySymbolPosition === 2 ? "selected" : ""}>${esc(t("afterAmount"))}</option>
                </select>
              </div>
            </div>
          </div>

          <div class="card p-5 space-y-4">
            <h3 class="text-base font-semibold text-ink">${esc(t("financialYearTitle"))}</h3>
            <p class="text-xs text-ink-muted">${esc(t("financialYearReportNote"))}</p>
            <div class="grid grid-cols-1 md:grid-cols-3 gap-4">
              <div>
                <label class="label-text">${esc(t("financialYearMode"))}</label>
                <select name="financialYearMode" class="input-field">
                  <option value="1" ${d.financialYearMode === 1 ? "selected" : ""}>${esc(t("standardYear"))}</option>
                  <option value="2" ${d.financialYearMode === 2 ? "selected" : ""}>${esc(t("customYear"))}</option>
                </select>
              </div>
              ${d.financialYearMode === 1
                ? `
                <div>
                  <label class="label-text">${esc(t("standardYearSelect"))}</label>
                  <input name="standardYear" type="number" min="2000" max="2100" value="${startYear}" class="input-field" />
                </div>
                <div class="flex items-end">
                  <div class="w-full rounded-control border border-border bg-surface-muted/50 px-3 py-2 text-sm text-ink-secondary">
                    ${esc(d.financialYearStartDate)} → ${esc(d.financialYearEndDate)}
                  </div>
                </div>
              `
                : `
                <div>
                  <label class="label-text">${esc(t("startDate"))}</label>
                  <input name="financialYearStartDate" type="date" value="${esc(d.financialYearStartDate)}" class="input-field" />
                </div>
                <div>
                  <label class="label-text">${esc(t("endDate"))}</label>
                  <input name="financialYearEndDate" type="date" value="${esc(d.financialYearEndDate)}" class="input-field" />
                </div>
              `}
            </div>
          </div>

          <div class="card p-5 space-y-4">
            <h3 class="text-base font-semibold text-ink">${esc(t("taxSettingsTitle"))}</h3>
            <p class="text-xs text-ink-muted">${esc(t("singleTaxNote"))}</p>
            <div class="grid grid-cols-1 md:grid-cols-3 gap-4 items-center">
              <label class="inline-flex items-center gap-2 text-sm text-ink">
                <input name="isTaxEnabled" type="checkbox" ${d.isTaxEnabled ? "checked" : ""} class="h-4 w-4 accent-teal-700" />
                ${esc(t("enableTax"))}
              </label>
              <div>
                <label class="label-text">${esc(t("defaultTaxRate"))}</label>
                <input name="defaultTaxRate" type="number" min="0" max="100" step="0.01" value="${d.defaultTaxRate}" class="input-field" />
              </div>
              <label class="inline-flex items-center gap-2 text-sm text-ink">
                <input name="pricesIncludeTax" type="checkbox" ${d.pricesIncludeTax ? "checked" : ""} class="h-4 w-4 accent-teal-700" />
                ${esc(t("pricesIncludeTax"))}
              </label>
            </div>
          </div>
        </div>
      `;
        }
        if (activeTab === "invoices") {
            const docPreview = formatDocNumberPreview(d.salesInvoicePrefix, d.includeYearInDocumentNumber, d.documentSequenceDigits, 1);
            return `
        <div class="space-y-6">
          <div class="card p-5 space-y-4">
            <div class="flex flex-wrap items-center justify-between gap-2">
              <h3 class="text-base font-semibold text-ink">${esc(t("docNumberingTitle"))}</h3>
              <span data-doc-preview class="rounded-full bg-primary-soft px-3 py-1 text-xs font-semibold text-primary">
                ${esc(t("preview"))}: ${esc(docPreview)}
              </span>
            </div>
            <div class="grid grid-cols-1 md:grid-cols-3 gap-4">
              <div><label class="label-text">${esc(t("salesInvoicePrefix"))} *</label><input name="salesInvoicePrefix" value="${esc(d.salesInvoicePrefix)}" class="input-field" /></div>
              <div><label class="label-text">${esc(t("purchaseInvoicePrefix"))} *</label><input name="purchaseInvoicePrefix" value="${esc(d.purchaseInvoicePrefix)}" class="input-field" /></div>
              <div><label class="label-text">${esc(t("salesReturnPrefix"))} *</label><input name="salesReturnPrefix" value="${esc(d.salesReturnPrefix)}" class="input-field" /></div>
              <div><label class="label-text">${esc(t("purchaseReturnPrefix"))} *</label><input name="purchaseReturnPrefix" value="${esc(d.purchaseReturnPrefix)}" class="input-field" /></div>
              <div><label class="label-text">${esc(t("inventoryTransferPrefix"))} *</label><input name="inventoryTransferPrefix" value="${esc(d.inventoryTransferPrefix)}" class="input-field" /></div>
              <div><label class="label-text">${esc(t("receiptPrefix"))} *</label><input name="receiptPrefix" value="${esc(d.receiptPrefix)}" class="input-field" /></div>
              <div><label class="label-text">${esc(t("paymentPrefix"))} *</label><input name="paymentPrefix" value="${esc(d.paymentPrefix)}" class="input-field" /></div>
              <div>
                <label class="label-text">${esc(t("sequenceDigits"))}</label>
                <input name="documentSequenceDigits" type="number" min="4" max="10" value="${d.documentSequenceDigits}" class="input-field" />
              </div>
              <div class="flex items-end pb-2">
                <label class="inline-flex items-center gap-2 text-sm text-ink">
                  <input name="includeYearInDocumentNumber" type="checkbox" ${d.includeYearInDocumentNumber ? "checked" : ""} class="h-4 w-4 accent-teal-700" />
                  ${esc(t("includeYearInNumber"))}
                </label>
              </div>
            </div>
          </div>

          <div class="card p-5 space-y-4">
            <h3 class="text-base font-semibold text-ink">${esc(t("invoiceAppearanceTitle"))}</h3>
            <div class="grid grid-cols-1 md:grid-cols-3 gap-4">
              <div>
                <label class="label-text">${esc(t("invoicePaperSize"))}</label>
                <select name="invoicePaperSize" class="input-field">
                  <option value="1" ${d.invoicePaperSize === 1 ? "selected" : ""}>${esc(t("paperA4"))}</option>
                  <option value="2" ${d.invoicePaperSize === 2 ? "selected" : ""}>${esc(t("paperA5"))}</option>
                  <option value="3" ${d.invoicePaperSize === 3 ? "selected" : ""}>${esc(t("paperThermal80"))}</option>
                </select>
              </div>
              <div class="md:col-span-2 grid grid-cols-1 sm:grid-cols-2 gap-3 pt-2">
                <label class="inline-flex items-center gap-2 text-sm text-ink"><input name="showCompanyLogoOnInvoices" type="checkbox" ${d.showCompanyLogoOnInvoices ? "checked" : ""} class="h-4 w-4 accent-teal-700" />${esc(t("showLogoOnInvoice"))}</label>
                <label class="inline-flex items-center gap-2 text-sm text-ink"><input name="showCompanyAddressOnInvoices" type="checkbox" ${d.showCompanyAddressOnInvoices ? "checked" : ""} class="h-4 w-4 accent-teal-700" />${esc(t("showAddressOnInvoice"))}</label>
                <label class="inline-flex items-center gap-2 text-sm text-ink"><input name="showCompanyPhoneOnInvoices" type="checkbox" ${d.showCompanyPhoneOnInvoices ? "checked" : ""} class="h-4 w-4 accent-teal-700" />${esc(t("showPhoneOnInvoice"))}</label>
                <label class="inline-flex items-center gap-2 text-sm text-ink"><input name="showTaxNumberOnInvoices" type="checkbox" ${d.showTaxNumberOnInvoices ? "checked" : ""} class="h-4 w-4 accent-teal-700" />${esc(t("showTaxOnInvoice"))}</label>
                <label class="inline-flex items-center gap-2 text-sm text-ink"><input name="showBatchAndExpiryOnInvoices" type="checkbox" ${d.showBatchAndExpiryOnInvoices ? "checked" : ""} class="h-4 w-4 accent-teal-700" />${esc(t("showBatchExpiryOnInvoice"))}</label>
              </div>
            </div>
            <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
              <div><label class="label-text">${esc(t("headerTextAr"))}</label><textarea name="invoiceHeaderTextAr" rows="2" class="input-field">${esc(d.invoiceHeaderTextAr ?? "")}</textarea></div>
              <div><label class="label-text">${esc(t("headerTextEn"))}</label><textarea name="invoiceHeaderTextEn" rows="2" class="input-field">${esc(d.invoiceHeaderTextEn ?? "")}</textarea></div>
              <div><label class="label-text">${esc(t("footerTextAr"))}</label><textarea name="invoiceFooterTextAr" rows="2" class="input-field">${esc(d.invoiceFooterTextAr ?? "")}</textarea></div>
              <div><label class="label-text">${esc(t("footerTextEn"))}</label><textarea name="invoiceFooterTextEn" rows="2" class="input-field">${esc(d.invoiceFooterTextEn ?? "")}</textarea></div>
            </div>
          </div>
        </div>
      `;
        }
        if (activeTab === "inventory") {
            return `
        <div class="space-y-6">
          <div class="card p-5 space-y-4">
            <h3 class="text-base font-semibold text-ink">${esc(t("inventorySettingsTitle"))}</h3>
            <div class="grid grid-cols-1 md:grid-cols-3 gap-4 items-end">
              <label class="inline-flex items-center gap-2 text-sm text-ink pb-2">
                <input name="allowNegativeStock" type="checkbox" ${d.allowNegativeStock ? "checked" : ""} class="h-4 w-4 accent-teal-700" />
                ${esc(t("allowNegativeStock"))}
              </label>
              <label class="inline-flex items-center gap-2 text-sm text-ink pb-2">
                <input name="enableMinimumStockAlerts" type="checkbox" ${d.enableMinimumStockAlerts ? "checked" : ""} class="h-4 w-4 accent-teal-700" />
                ${esc(t("enableMinStockAlerts"))}
              </label>
              <div>
                <label class="label-text">${esc(t("defaultMinStockThreshold"))}</label>
                <input name="defaultMinimumStockThreshold" data-qty type="number" min="0" step="1" inputmode="numeric" pattern="[0-9]*" value="${Math.floor(d.defaultMinimumStockThreshold)}" class="input-field" />
              </div>
              <label class="inline-flex items-center gap-2 text-sm text-ink pb-2">
                <input name="enableExpiryNotifications" type="checkbox" ${d.enableExpiryNotifications ? "checked" : ""} class="h-4 w-4 accent-teal-700" />
                ${esc(t("enableExpiryNotifications"))}
              </label>
              <div>
                <label class="label-text">${esc(t("expiryWarningDays"))}</label>
                <input name="expiryWarningDays" type="number" min="1" max="365" value="${d.expiryWarningDays}" class="input-field" />
              </div>
              <div>
                <label class="label-text">${esc(t("expiryPolicy"))}</label>
                <select name="expiryPolicy" class="input-field">
                  <option value="1" ${d.expiryPolicy === 1 ? "selected" : ""}>${esc(t("expiryWarnAllow"))}</option>
                  <option value="2" ${d.expiryPolicy === 2 ? "selected" : ""}>${esc(t("expiryBlockSales"))}</option>
                  <option value="3" ${d.expiryPolicy === 3 ? "selected" : ""}>${esc(t("expiryIgnore"))}</option>
                </select>
              </div>
            </div>
          </div>

          <div class="card p-5 space-y-4">
            <h3 class="text-base font-semibold text-ink">${esc(t("notificationSettingsTitle"))}</h3>
            <div class="grid grid-cols-1 sm:grid-cols-2 md:grid-cols-3 gap-3">
              <label class="inline-flex items-center gap-2 text-sm text-ink"><input name="notifyLowStock" type="checkbox" ${d.notifyLowStock ? "checked" : ""} class="h-4 w-4 accent-teal-700" />${esc(t("notifyLowStock"))}</label>
              <label class="inline-flex items-center gap-2 text-sm text-ink"><input name="notifyNearExpiry" type="checkbox" ${d.notifyNearExpiry ? "checked" : ""} class="h-4 w-4 accent-teal-700" />${esc(t("notifyNearExpiry"))}</label>
              <label class="inline-flex items-center gap-2 text-sm text-ink"><input name="notifyOverdueCustomerBalance" type="checkbox" ${d.notifyOverdueCustomerBalance ? "checked" : ""} class="h-4 w-4 accent-teal-700" />${esc(t("notifyOverdueCustomer"))}</label>
              <label class="inline-flex items-center gap-2 text-sm text-ink"><input name="notifyOverdueSupplierPayable" type="checkbox" ${d.notifyOverdueSupplierPayable ? "checked" : ""} class="h-4 w-4 accent-teal-700" />${esc(t("notifyOverdueSupplier"))}</label>
              <label class="inline-flex items-center gap-2 text-sm text-ink"><input name="notifyPendingApprovals" type="checkbox" ${d.notifyPendingApprovals ? "checked" : ""} class="h-4 w-4 accent-teal-700" />${esc(t("notifyPendingApprovals"))}</label>
            </div>
            <div class="grid grid-cols-1 md:grid-cols-3 gap-4 pt-2">
              <div><label class="label-text">${esc(t("nearExpiryReminderDays"))}</label><input name="nearExpiryReminderDays" type="number" min="1" max="365" value="${d.nearExpiryReminderDays}" class="input-field" /></div>
              <div><label class="label-text">${esc(t("overdueReminderDays"))}</label><input name="overdueBalanceReminderDays" type="number" min="1" max="365" value="${d.overdueBalanceReminderDays}" class="input-field" /></div>
              <div><label class="label-text">${esc(t("refreshMinutes"))}</label><input name="notificationRefreshMinutes" type="number" min="1" max="1440" value="${d.notificationRefreshMinutes}" class="input-field" /></div>
            </div>
          </div>
        </div>
      `;
        }
        return `
      <div class="space-y-6">
        <div class="card p-5 space-y-4">
          <h3 class="text-base font-semibold text-ink">${esc(t("localizationTitle"))}</h3>
          <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
            <div>
              <label class="label-text">${esc(t("defaultUiLang"))}</label>
              <select name="defaultLanguage" class="input-field">
                <option value="ar" ${d.defaultLanguage === "ar" ? "selected" : ""}>${esc(t("arabicRtl"))}</option>
                <option value="en" ${d.defaultLanguage === "en" ? "selected" : ""}>${esc(t("englishLtr"))}</option>
              </select>
            </div>
            <div>
              <label class="label-text">${esc(t("dateFormat"))}</label>
              <select name="dateFormat" class="input-field">
                <option value="dd/MM/yyyy" ${d.dateFormat === "dd/MM/yyyy" ? "selected" : ""}>dd/MM/yyyy (31/12/2026)</option>
                <option value="yyyy-MM-dd" ${d.dateFormat === "yyyy-MM-dd" ? "selected" : ""}>yyyy-MM-dd (2026-12-31)</option>
                <option value="MM/dd/yyyy" ${d.dateFormat === "MM/dd/yyyy" ? "selected" : ""}>MM/dd/yyyy (12/31/2026)</option>
              </select>
            </div>
            <div>
              <label class="label-text">${esc(t("numberFormat"))}</label>
              <select name="numberFormatMode" class="input-field">
                <option value="1" ${d.numberFormatMode === 1 ? "selected" : ""}>${esc(t("latinDigits"))}</option>
                <option value="2" ${d.numberFormatMode === 2 ? "selected" : ""}>${esc(t("arabicIndicDigits"))}</option>
              </select>
            </div>
            <div>
              <label class="label-text">${esc(t("docOutputLang"))}</label>
              <select name="documentOutputLanguage" class="input-field">
                <option value="1" ${d.documentOutputLanguage === 1 ? "selected" : ""}>${esc(t("followUiLang"))}</option>
                <option value="2" ${d.documentOutputLanguage === 2 ? "selected" : ""}>${esc(t("arabicOnly"))}</option>
                <option value="3" ${d.documentOutputLanguage === 3 ? "selected" : ""}>${esc(t("englishOnly"))}</option>
              </select>
            </div>
          </div>
        </div>

        <div class="card p-5 space-y-4">
          <h3 class="text-base font-semibold text-ink">${esc(t("appPrefsTitle"))}</h3>
          <div class="grid grid-cols-1 md:grid-cols-3 gap-4 items-center">
            <div>
              <label class="label-text">${esc(t("defaultPageSize"))}</label>
              <select name="defaultPageSize" class="input-field">
                ${[10, 20, 50, 100].map((s) => `<option value="${s}" ${d.defaultPageSize === s ? "selected" : ""}>${s}</option>`).join("")}
              </select>
            </div>
            <label class="inline-flex items-center gap-2 text-sm text-ink pt-5">
              <input name="compactTables" type="checkbox" ${d.compactTables ? "checked" : ""} class="h-4 w-4 accent-teal-700" />
              ${esc(t("compactTables"))}
            </label>
            <label class="inline-flex items-center gap-2 text-sm text-ink pt-5">
              <input name="showDashboardSummary" type="checkbox" ${d.showDashboardSummary ? "checked" : ""} class="h-4 w-4 accent-teal-700" />
              ${esc(t("showDashboardSummary"))}
            </label>
          </div>
        </div>
      </div>
    `;
    }
    function render() {
        if (!draft)
            return;
        const tabs = [
            { key: "company", label: t("tabCompany") },
            { key: "financial", label: t("tabFinancial") },
            { key: "invoices", label: t("tabInvoices") },
            { key: "inventory", label: t("tabInventoryNotifications") },
            { key: "localization", label: t("tabLocalizationPrefs") }
        ];
        container.innerHTML = `
      <div class="space-y-5 max-w-5xl">
        <div class="flex flex-wrap items-center justify-between gap-3">
          <div class="flex flex-wrap gap-2">
            ${tabs
            .map((tab) => `
                <button type="button" data-stab="${tab.key}"
                  class="${activeTab === tab.key ? "btn-primary" : "btn-secondary"} min-h-[36px] text-xs sm:text-sm">
                  ${esc(tab.label)}
                </button>`)
            .join("")}
          </div>
          <div class="flex items-center gap-2">
            <button type="button" data-reload class="btn-secondary min-h-[38px]" ${saving ? "disabled" : ""}>${esc(t("reloadSettings"))}</button>
            <button type="button" data-save-settings class="btn-primary min-h-[38px]" ${saving ? "disabled" : ""}>${esc(t("saveSettings"))}</button>
          </div>
        </div>

        <div data-tab-body>${renderTabBody(draft)}</div>
      </div>
    `;
        container.querySelectorAll("[data-stab]").forEach((btn) => {
            btn.addEventListener("click", () => {
                syncInputsToDraft();
                activeTab = btn.dataset.stab;
                render();
            });
        });
        container.querySelector("[data-reload]")?.addEventListener("click", () => void load());
        container.querySelector("[data-logo-clear]")?.addEventListener("click", () => {
            syncInputsToDraft();
            pendingLogoBase64 = null;
            pendingLogoType = null;
            clearLogo = true;
            render();
        });
        container.querySelector("[data-logo-file]")?.addEventListener("change", (ev) => {
            const input = ev.currentTarget;
            const file = input.files?.[0];
            if (!file)
                return;
            if (!["image/png", "image/jpeg", "image/webp"].includes(file.type)) {
                showToast(t("logoInvalidFormat"), "error");
                input.value = "";
                return;
            }
            if (file.size > 512 * 1024) {
                showToast(t("logoTooLarge"), "error");
                input.value = "";
                return;
            }
            const reader = new FileReader();
            reader.onload = () => {
                syncInputsToDraft();
                const dataUrl = String(reader.result ?? "");
                const comma = dataUrl.indexOf(",");
                pendingLogoBase64 = comma >= 0 ? dataUrl.slice(comma + 1) : dataUrl;
                pendingLogoType = file.type;
                clearLogo = false;
                render();
            };
            reader.readAsDataURL(file);
        });
        container.querySelector('[name="financialYearMode"]')?.addEventListener("change", () => {
            syncInputsToDraft();
            render();
        });
        container.querySelector('[name="standardYear"]')?.addEventListener("change", () => {
            syncInputsToDraft();
            render();
        });
        container.querySelector("[data-save-settings]")?.addEventListener("click", async () => {
            if (!draft || saving)
                return;
            syncInputsToDraft();
            saving = true;
            render();
            try {
                const updated = await bridge.put("api/v1/settings", {
                    ...draft,
                    logoBase64: clearLogo ? null : pendingLogoBase64,
                    logoContentType: clearLogo ? null : pendingLogoType,
                    clearLogo
                });
                draft = updated;
                pendingLogoBase64 = null;
                pendingLogoType = null;
                clearLogo = false;
                showToast(t("settingsSavedSuccess"));
                await onSettingsSaved(updated);
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
            finally {
                saving = false;
                if (container.isConnected)
                    render();
            }
        });
    }
    void load();
}

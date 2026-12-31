import type { CurrencySymbolPosition, NumberFormatMode, RuntimeSettingsDto } from "../types";

const defaultRuntime: RuntimeSettingsDto = {
  companyNameAr: "نظام الإدارة التجارية",
  companyNameEn: "Commercial Management System",
  logoBase64: null,
  logoContentType: null,
  currencyCode: "EGP",
  currencySymbol: "EGP",
  currencyDecimalPlaces: 2,
  currencySymbolPosition: 2,
  financialYearMode: 1,
  financialYearStartDate: `${new Date().getFullYear()}-01-01`,
  financialYearEndDate: `${new Date().getFullYear()}-12-31`,
  isTaxEnabled: false,
  defaultTaxRate: 0,
  effectiveTaxRate: 0,
  pricesIncludeTax: false,
  defaultLanguage: "ar",
  dateFormat: "dd/MM/yyyy",
  numberFormatMode: 1,
  documentOutputLanguage: 1,
  defaultPageSize: 20,
  compactTables: false,
  showDashboardSummary: true,
  salesInvoicePrefix: "INV-",
  purchaseInvoicePrefix: "PUR-",
  salesReturnPrefix: "SR-",
  purchaseReturnPrefix: "PR-",
  inventoryTransferPrefix: "TRN-",
  receiptPrefix: "REC-",
  paymentPrefix: "PAY-",
  documentSequenceDigits: 6,
  includeYearInDocumentNumber: true,
  showCompanyLogoOnInvoices: true,
  showCompanyAddressOnInvoices: true,
  showCompanyPhoneOnInvoices: true,
  showTaxNumberOnInvoices: true,
  showBatchAndExpiryOnInvoices: true,
  invoicePaperSize: 1,
  allowNegativeStock: false,
  enableMinimumStockAlerts: true,
  defaultMinimumStockThreshold: 5,
  enableExpiryNotifications: true,
  expiryWarningDays: 30,
  expiryPolicy: 1,
  notifyLowStock: true,
  notifyNearExpiry: true,
  notifyOverdueCustomerBalance: true,
  notifyOverdueSupplierPayable: true,
  notifyPendingApprovals: true,
  nearExpiryReminderDays: 30,
  overdueBalanceReminderDays: 15,
  notificationRefreshMinutes: 15
};

let activeSettings: RuntimeSettingsDto = { ...defaultRuntime };

export function setRuntimeSettings(next: RuntimeSettingsDto | null | undefined): void {
  activeSettings = next ? { ...next } : { ...defaultRuntime };
}

export function getRuntimeSettings(): RuntimeSettingsDto {
  return activeSettings;
}

/** Formats a local Date into YYYY-MM-DD without UTC shifts caused by toISOString(). */
export function toLocalIsoDate(date: Date = new Date()): string {
  const y = date.getFullYear();
  const m = String(date.getMonth() + 1).padStart(2, "0");
  const d = String(date.getDate()).padStart(2, "0");
  return `${y}-${m}-${d}`;
}

export interface FinancialYearRange {
  financialYear: number;
  mode: 1 | 2;
  fromDate: string;
  toDate: string;
}

/**
 * Returns the authoritative configured Financial Year start/end dates from Settings.
 * Used as default/reset bounds only; never restricts user-selected dates.
 */
export function getFinancialYearRange(settings: RuntimeSettingsDto = activeSettings): FinancialYearRange {
  const fallbackYear = new Date().getFullYear();
  const parsedYear = Number(settings?.financialYearStartDate?.slice(0, 4));
  const financialYear = Number.isFinite(parsedYear) && parsedYear >= 2000 && parsedYear <= 2100 ? parsedYear : fallbackYear;
  const fromDate = settings?.financialYearStartDate || `${financialYear}-01-01`;
  const toDate = settings?.financialYearEndDate || `${financialYear}-12-31`;
  const mode: 1 | 2 = settings?.financialYearMode === 2 ? 2 : 1;
  return { financialYear, mode, fromDate, toDate };
}

export function toArabicIndicDigits(value: string): string {
  return value.replace(/\d/g, (d) => String.fromCharCode(0x0660 + Number(d)));
}

export function formatCurrencyPreview(
  amount: number,
  symbol = activeSettings.currencySymbol,
  decimalPlaces = activeSettings.currencyDecimalPlaces,
  position: CurrencySymbolPosition = activeSettings.currencySymbolPosition,
  numberMode: NumberFormatMode = activeSettings.numberFormatMode
): string {
  const fixed = amount.toLocaleString("en-US", {
    minimumFractionDigits: decimalPlaces,
    maximumFractionDigits: decimalPlaces
  });
  const localized = numberMode === 2 ? toArabicIndicDigits(fixed) : fixed;
  return position === 1 ? `${symbol} ${localized}` : `${localized} ${symbol}`;
}

export function formatDocNumberPreview(
  prefix: string,
  includeYear: boolean,
  digits: number,
  sequence = 1
): string {
  const padded = String(sequence).padStart(Math.min(10, Math.max(4, digits)), "0");
  const cleanPrefix = prefix.trim();
  const year = new Date().getFullYear();
  return includeYear ? `${cleanPrefix}${year}-${padded}` : `${cleanPrefix}${padded}`;
}

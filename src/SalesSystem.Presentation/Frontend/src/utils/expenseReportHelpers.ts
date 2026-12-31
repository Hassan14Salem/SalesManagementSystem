import type {
  ExpensesReportRowDto,
  ExpensesReportSummaryDto,
  OperatingExpenseSourceType,
  PaymentMethod
} from "../types";

export interface NormalizedExpensesKpis {
  totalOperating: number;
  totalCount: number;
  cashAmount: number;
  bankAmount: number;
  otherSourceAmount: number;
  purchaseInventory: number;
  combinedTotal: number;
}

export function extractExpensesReportKpis(summary: ExpensesReportSummaryDto): NormalizedExpensesKpis {
  return {
    totalOperating: Number(summary.totalOperatingExpenses ?? 0),
    totalCount: Number(summary.totalCount ?? 0),
    cashAmount: Number(summary.cashAmount ?? 0),
    bankAmount: Number(summary.bankAmount ?? 0),
    otherSourceAmount: Number(summary.otherSourceAmount ?? 0),
    purchaseInventory: Number(summary.totalPurchaseInventoryExpenses ?? 0),
    combinedTotal: Number(summary.totalExpenses ?? 0)
  };
}

export function isApprovedExpenseRow(row: Pick<ExpensesReportRowDto, "status">): boolean {
  return (row.status ?? 2) === 2;
}

export function formatExpensePaymentMethod(
  pm: PaymentMethod | null | undefined,
  labels: { cash: string; bank: string; cheque: string; card: string; unavailable?: string }
): string {
  if (pm === 1) return labels.cash;
  if (pm === 2) return labels.bank;
  if (pm === 3) return labels.cheque;
  if (pm === 4) return labels.card;
  return labels.unavailable ?? "-";
}

export function getExpenseSourceMeta(
  sourceType: OperatingExpenseSourceType | undefined,
  labels: { exp: string; voucher: string; vehicle: string }
): { label: string; badgeClass: string } {
  if (sourceType === 2) {
    return { label: labels.voucher, badgeClass: "bg-sky-100 text-sky-800" };
  }
  if (sourceType === 3) {
    return { label: labels.vehicle, badgeClass: "bg-amber-100 text-amber-800" };
  }
  return { label: labels.exp, badgeClass: "bg-slate-100 text-slate-800" };
}

export function shouldShowCompanyWideExpensesNotice(
  warehouseId: number | undefined,
  areOperatingExpensesCompanyWide?: boolean
): boolean {
  return Boolean(warehouseId) && (areOperatingExpensesCompanyWide ?? true);
}

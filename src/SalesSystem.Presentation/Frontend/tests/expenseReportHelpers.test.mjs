import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { test } from "node:test";
import {
  extractExpensesReportKpis,
  formatExpensePaymentMethod,
  getExpenseSourceMeta,
  isApprovedExpenseRow,
  shouldShowCompanyWideExpensesNotice
} from "../.test-dist/utils/expenseReportHelpers.js";

test("extractExpensesReportKpis maps actual backend ExpensesReportSummaryDto properties", () => {
  const backendSummary = {
    totalCount: 4,
    totalOperatingExpenses: 33000,
    totalPurchaseInventoryExpenses: 20000,
    totalExpenses: 53000,
    categoryBreakdown: [],
    cashAmount: 30000,
    bankAmount: 0,
    otherSourceAmount: 3000,
    operatingExpensesCount: 0,
    expenseVouchersCount: 2,
    vehicleExpensesCount: 2
  };

  const kpis = extractExpensesReportKpis(backendSummary);
  assert.equal(kpis.totalOperating, 33000);
  assert.equal(kpis.totalCount, 4);
  assert.equal(kpis.cashAmount, 30000);
  assert.equal(kpis.bankAmount, 0);
  assert.equal(kpis.otherSourceAmount, 3000);
  assert.equal(kpis.purchaseInventory, 20000);
  assert.equal(kpis.combinedTotal, 53000);
});

test("isApprovedExpenseRow checks numeric DocumentStatus instead of stale isApproved flag", () => {
  assert.equal(isApprovedExpenseRow({ status: 2 }), true);
  assert.equal(isApprovedExpenseRow({ status: 1 }), false);
  assert.equal(isApprovedExpenseRow({ status: 3 }), false);
  assert.equal(isApprovedExpenseRow({}), true);
});

test("formatExpensePaymentMethod displays '-' when VehicleExpense has no PaymentMethod", () => {
  const labels = { cash: "Cash", bank: "Bank Transfer", cheque: "Cheque", card: "Card", unavailable: "-" };
  assert.equal(formatExpensePaymentMethod(null, labels), "-");
  assert.equal(formatExpensePaymentMethod(undefined, labels), "-");
  assert.equal(formatExpensePaymentMethod(1, labels), "Cash");
  assert.equal(formatExpensePaymentMethod(2, labels), "Bank Transfer");
  assert.equal(formatExpensePaymentMethod(3, labels), "Cheque");
  assert.equal(formatExpensePaymentMethod(4, labels), "Card");
});

test("getExpenseSourceMeta distinguishes Expense, ExpenseVoucher, and VehicleExpense", () => {
  const labels = { exp: "Operating Expense", voucher: "Expense Voucher", vehicle: "Vehicle Expense" };
  assert.equal(getExpenseSourceMeta(1, labels).label, "Operating Expense");
  assert.equal(getExpenseSourceMeta(2, labels).label, "Expense Voucher");
  assert.equal(getExpenseSourceMeta(3, labels).label, "Vehicle Expense");
});

test("shouldShowCompanyWideExpensesNotice displays mixed-scope notice only when warehouse filter is active", () => {
  assert.equal(shouldShowCompanyWideExpensesNotice(undefined, true), false);
  assert.equal(shouldShowCompanyWideExpensesNotice(2, true), true);
  assert.equal(shouldShowCompanyWideExpensesNotice(2, undefined), true);
});

test("reportsPage.ts contains no legacy mismatched ExpensesReport bindings", () => {
  const rpPath = path.resolve(process.cwd(), "src/pages/reportsPage.ts");
  const content = fs.readFileSync(rpPath, "utf8");
  for (const stale of [
    "summary.totalAmount",
    "summary.totalExpensesCount",
    "summary.pendingApprovalCount",
    "row.sourceAccountNameAr",
    "row.sourceAccountNameEn",
    "row.isApproved"
  ]) {
    assert.equal(content.includes(stale), false, `Found stale binding '${stale}' in reportsPage.ts`);
  }
});

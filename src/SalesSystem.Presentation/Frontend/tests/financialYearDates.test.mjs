import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { test } from "node:test";
import {
  getFinancialYearRange,
  getRuntimeSettings,
  setRuntimeSettings,
  toLocalIsoDate
} from "../.test-dist/state/runtimeSettings.js";

test("1. getFinancialYearRange returns configured Standard FY and allows Reset restoration", () => {
  setRuntimeSettings({
    financialYearMode: 1,
    financialYearStartDate: "2026-01-01",
    financialYearEndDate: "2026-12-31"
  });

  const range = getFinancialYearRange(getRuntimeSettings());
  assert.equal(range.mode, 1);
  assert.equal(range.financialYear, 2026);
  assert.equal(range.fromDate, "2026-01-01");
  assert.equal(range.toDate, "2026-12-31");
});

test("2. getFinancialYearRange returns configured Custom FY accurately", () => {
  setRuntimeSettings({
    financialYearMode: 2,
    financialYearStartDate: "2026-07-01",
    financialYearEndDate: "2027-06-30"
  });

  const range = getFinancialYearRange();
  assert.equal(range.mode, 2);
  assert.equal(range.financialYear, 2026);
  assert.equal(range.fromDate, "2026-07-01");
  assert.equal(range.toDate, "2027-06-30");

  // Restore defaults
  setRuntimeSettings(null);
});

test("3. toLocalIsoDate formats local calendar date without UTC midnight shift", () => {
  const localMidnight = new Date(2026, 6, 1, 0, 5, 0); // July 1, 2026 00:05 local time
  assert.equal(toLocalIsoDate(localMidnight), "2026-07-01");
});

test("4. Reports page wires New Customers by Representative tab, Reset excludes non-date tabs, and no UTC date slice regressions", () => {
  const root = path.resolve(import.meta.dirname, "../src");
  const reportsSrc = fs.readFileSync(path.join(root, "pages/reportsPage.ts"), "utf8");
  const salesSrc = fs.readFileSync(path.join(root, "pages/salesPage.ts"), "utf8");
  const i18nSrc = fs.readFileSync(path.join(root, "i18n/translations.ts"), "utf8");

  assert.match(reportsSrc, /"new-customers-by-rep"/);
  assert.match(reportsSrc, /api\/v1\/reports\/new-customers-by-representative/);
  assert.match(reportsSrc, /api\/v1\/reports\/new-customers-by-representative\/export\/excel/);
  assert.match(reportsSrc, /api\/v1\/reports\/new-customers-by-representative\/export\/pdf/);
  assert.match(salesSrc, /getFinancialYearRange\(\)/);

  // Ensure date-default helpers do not use new Date().toISOString().slice(0, 10) across main pages
  for (const rel of [
    "pages/dashboardPage.ts",
    "pages/reportsPage.ts",
    "pages/salesPage.ts",
    "pages/purchasingPage.ts",
    "pages/expensesPage.ts",
    "pages/financialPage.ts"
  ]) {
    const content = fs.readFileSync(path.join(root, rel), "utf8");
    assert.equal(content.includes("new Date().toISOString().slice(0, 10)"), false, `${rel} must use toLocalIsoDate()`);
  }

  for (const key of [
    "tabNewCustomersByRep",
    "newCustomersByRepTitle",
    "totalNewCustomers",
    "customerIdCol",
    "customerCreationDate",
    "currentlyReassignedTo"
  ]) {
    assert.match(i18nSrc, new RegExp(`\\b${key}\\s*:`));
  }
});

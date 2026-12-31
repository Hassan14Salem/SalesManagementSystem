import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { test } from "node:test";
import { formatInventoryQuantity } from "../.test-dist/utils/quantityFormat.js";

test("formatInventoryQuantity preserves fractional stock up to 4 decimals without hiding remainder", () => {
  assert.equal(formatInventoryQuantity(12.0001), "12.0001");
  assert.equal(formatInventoryQuantity(897.0001), "897.0001");
  assert.equal(formatInventoryQuantity(1559.0002), "1,559.0002");
  assert.equal(formatInventoryQuantity(0.0001), "0.0001");
  assert.equal(formatInventoryQuantity(12.5), "12.5");
});

test("formatInventoryQuantity displays whole integers cleanly without trailing zeros", () => {
  assert.equal(formatInventoryQuantity(0), "0");
  assert.equal(formatInventoryQuantity(-0), "0");
  assert.equal(formatInventoryQuantity(12), "12");
  assert.equal(formatInventoryQuantity(12.0), "12");
  assert.equal(formatInventoryQuantity(82.0), "82");
  assert.equal(formatInventoryQuantity(897), "897");
  assert.equal(formatInventoryQuantity(1559), "1,559");
  assert.equal(formatInventoryQuantity(null), "0");
  assert.equal(formatInventoryQuantity(undefined), "0");
});

test("Inventory, Dashboard, Reports, and Document Templates wire shared formatInventoryQuantity", () => {
  const srcRoot = path.resolve(import.meta.dirname, "../src");
  const reportsTs = fs.readFileSync(path.join(srcRoot, "pages/reportsPage.ts"), "utf8");
  const dashboardTs = fs.readFileSync(path.join(srcRoot, "pages/dashboardPage.ts"), "utf8");
  const inventoryTs = fs.readFileSync(path.join(srcRoot, "pages/inventoryPage.ts"), "utf8");
  const openingTs = fs.readFileSync(path.join(srcRoot, "pages/openingBalancesPage.ts"), "utf8");
  const purchasingTs = fs.readFileSync(path.join(srcRoot, "pages/purchasingPage.ts"), "utf8");
  const salesTs = fs.readFileSync(path.join(srcRoot, "pages/salesPage.ts"), "utf8");
  const templatesTs = fs.readFileSync(path.join(srcRoot, "components/documentTemplates.ts"), "utf8");

  assert.ok(reportsTs.includes("formatInventoryQuantity"));
  assert.ok(reportsTs.includes("formatVehicleMetric"));
  assert.ok(dashboardTs.includes("formatInventoryQuantity"));
  assert.ok(inventoryTs.includes("formatInventoryQuantity(r.quantityOnHand)"));
  assert.ok(inventoryTs.includes("formatInventoryQuantity(r.baseQuantity)"));
  assert.ok(inventoryTs.includes("formatInventoryQuantity(r.balanceAfter)"));
  assert.ok(inventoryTs.includes("formatInventoryQuantity(l.quantity)"));
  assert.ok(inventoryTs.includes("formatInventoryQuantity(l.baseQuantity)"));
  assert.ok(openingTs.includes("formatInventoryQuantity(l.quantity)"));
  assert.ok(purchasingTs.includes("formatInventoryQuantity(l.quantity)"));
  assert.ok(purchasingTs.includes("formatInventoryQuantity(l.remainingReturnableBaseQuantity)"));
  assert.ok(salesTs.includes("formatInventoryQuantity(l.quantity)"));
  assert.ok(salesTs.includes("formatInventoryQuantity(l.remainingReturnableBaseQuantity)"));
  assert.ok(templatesTs.includes("formatInventoryQuantity(l.quantity)"));
});

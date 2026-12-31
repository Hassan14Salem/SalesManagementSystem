import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { test } from "node:test";

test("Vehicle custody UI renders live balance, timestamps, carry-forward links, local dates, and closing warnings", () => {
  const root = path.resolve(import.meta.dirname, "../src");
  const vehiclesSrc = fs.readFileSync(path.join(root, "pages/vehiclesPage.ts"), "utf8");
  const opsSrc = fs.readFileSync(path.join(root, "pages/systemOperationsPage.ts"), "utf8");
  const i18nSrc = fs.readFileSync(path.join(root, "i18n/translations.ts"), "utf8");

  assert.equal(vehiclesSrc.includes("toISOString()"), false, "vehiclesPage.ts must not use UTC toISOString() date slicing");
  assert.match(vehiclesSrc, /toLocalIsoDate\(\)/);
  assert.match(vehiclesSrc, /disbursedAtUtc/);
  assert.match(vehiclesSrc, /settledAtUtc/);
  assert.match(vehiclesSrc, /liveApprovedExpenses/);
  assert.match(vehiclesSrc, /liveRemainingBalance/);
  assert.match(vehiclesSrc, /carriedForwardFromCustodyId/);
  assert.match(vehiclesSrc, /consumedByCustodyId/);
  assert.match(vehiclesSrc, /min="0"/);
  assert.match(vehiclesSrc, /api\/v1\/vehicle-custodies\/handover/);
  assert.match(vehiclesSrc, /\/handovers/);
  assert.match(vehiclesSrc, /handoverCustody/);
  assert.match(vehiclesSrc, /h\.handoverDate/);
  assert.match(vehiclesSrc, /h\.notes/);
  assert.match(vehiclesSrc, /data-assignment-box/);
  assert.match(vehiclesSrc, /vehicleAssignmentId/);
  assert.match(vehiclesSrc, /\/assignments/);

  assert.match(opsSrc, /preCloseAudit\?\.warnings/);
  assert.match(opsSrc, /closingCustodyWarnings/);

  for (const key of [
    "custodyDisbursedAt",
    "custodySettledAt",
    "liveRemainingCustody",
    "additionalOwed",
    "closingCustodyWarnings",
    "handoverCustody",
    "handoverHistory",
    "confirmOpenCustodyHandover",
    "handoverDate",
    "expenseAssignmentHolder",
    "selectAssignmentHolder"
  ]) {
    assert.match(i18nSrc, new RegExp(`\\b${key}\\s*:`));
  }
});

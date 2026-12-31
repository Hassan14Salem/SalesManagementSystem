import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { test } from "node:test";
import {
  extractRepRowCompensation,
  extractRepRowRemainingTarget,
  extractRepSummaryCompensation,
  extractRepSummaryRemainingTarget,
  formatRepCompensationDisplay,
  formatRepRemainingTargetDisplay,
  resolveIncentivesAmount
} from "../.test-dist/utils/repPerformanceHelpers.js";

function formatMoneyEn(val) {
  return Number(val ?? 0).toLocaleString("en-US", {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2
  });
}

const enTargetLabels = {
  noTargetDefined: "No Target Defined",
  targetAchieved: "Target Achieved",
  exceededBy: "Exceeded by"
};

const arTargetLabels = {
  noTargetDefined: "لم يُحدد تارجت",
  targetAchieved: "تم تحقيق المستهدف",
  exceededBy: "تجاوز المستهدف بمقدار"
};

test("1. Salary available + incentives available calculates Total Compensation = Salary Cost + Incentives", () => {
  const rowMetrics = extractRepRowCompensation({
    isSalaryDataAvailable: true,
    salaryCost: 10000,
    incentivesAmount: 1500
  });
  assert.equal(rowMetrics.isSalaryAvailable, true);
  assert.equal(rowMetrics.salaryCost, 10000);
  assert.equal(rowMetrics.incentivesAmount, 1500);
  assert.equal(rowMetrics.isTotalCompensationAvailable, true);
  assert.equal(rowMetrics.totalCompensation, 11500);

  const summaryMetrics = extractRepSummaryCompensation({
    isSalaryDataAvailable: true,
    totalSalaryCost: 10000.25,
    totalIncentivesAmount: 250.75
  });
  assert.equal(summaryMetrics.totalCompensation, 10251);

  const display = formatRepCompensationDisplay(rowMetrics, formatMoneyEn, "Data Unavailable");
  assert.equal(display.salaryText, "10,000.00");
  assert.equal(display.incentivesText, "1,500.00");
  assert.equal(display.totalCompensationText, "11,500.00");
});

test("2. Salary available + no incentive records displays 0.00 incentives and Total Compensation equal to Salary Cost", () => {
  const metrics = extractRepRowCompensation({
    isSalaryDataAvailable: true,
    salaryCost: 30000,
    incentivesAmount: null
  });
  assert.equal(metrics.isSalaryAvailable, true);
  assert.equal(metrics.salaryCost, 30000);
  assert.equal(metrics.incentivesAmount, 0);
  assert.equal(metrics.isTotalCompensationAvailable, true);
  assert.equal(metrics.totalCompensation, 30000);

  const display = formatRepCompensationDisplay(metrics, formatMoneyEn, "Data Unavailable");
  assert.equal(display.salaryText, "30,000.00");
  assert.equal(display.incentivesText, "0.00");
  assert.equal(display.totalCompensationText, "30,000.00");
});

test("3. Salary available + no incentive vouchers displays 0.00 incentives", () => {
  assert.equal(resolveIncentivesAmount(undefined), 0);
  assert.equal(resolveIncentivesAmount(null), 0);
  assert.equal(resolveIncentivesAmount(0), 0);

  const summaryMetrics = extractRepSummaryCompensation({
    isSalaryDataAvailable: true,
    totalSalaryCost: 15000,
    totalIncentivesAmount: 0
  });
  const display = formatRepCompensationDisplay(summaryMetrics, formatMoneyEn, "Data Unavailable");
  assert.equal(display.incentivesText, "0.00");
  assert.equal(display.totalCompensationText, "15,000.00");
});

test("4. Salary unavailable shows Data Unavailable for Salary Cost and Total Compensation while incentives remain 0.00", () => {
  // Missing incentives do NOT depend on salary availability and do NOT show Data Unavailable
  const rowMetrics = extractRepRowCompensation({
    isSalaryDataAvailable: false,
    salaryCost: null,
    incentivesAmount: null
  });
  assert.equal(rowMetrics.isSalaryAvailable, false);
  assert.equal(rowMetrics.salaryCost, null);
  assert.equal(rowMetrics.incentivesAmount, 0);
  assert.equal(rowMetrics.isTotalCompensationAvailable, false);
  assert.equal(rowMetrics.totalCompensation, null);

  const enDisplay = formatRepCompensationDisplay(rowMetrics, formatMoneyEn, "Data Unavailable");
  assert.equal(enDisplay.salaryText, "Data Unavailable");
  assert.equal(enDisplay.incentivesText, "0.00");
  assert.equal(enDisplay.totalCompensationText, "Data Unavailable");

  const arDisplay = formatRepCompensationDisplay(rowMetrics, formatMoneyEn, "البيانات غير متاحة");
  assert.equal(arDisplay.salaryText, "البيانات غير متاحة");
  assert.equal(arDisplay.incentivesText, "0.00");
  assert.equal(arDisplay.totalCompensationText, "البيانات غير متاحة");

  // Strict all-representatives summary aggregation keeps Data Unavailable when partial data exists
  const summaryPartialSalary = extractRepSummaryCompensation({
    isSalaryDataAvailable: false,
    totalSalaryCost: 30000, // even if backend ever populated a number while flag is false, flag remains authoritative
    totalIncentivesAmount: 500
  });
  assert.equal(summaryPartialSalary.isSalaryAvailable, false);
  assert.equal(summaryPartialSalary.isTotalCompensationAvailable, false);
  assert.equal(summaryPartialSalary.incentivesAmount, 500);
});

test("5. Target defined with positive remaining amount formats positive remaining balance", () => {
  const summaryTarget = extractRepSummaryRemainingTarget({
    isTargetDefined: true,
    totalTargetAmount: 1050000,
    overallAchievementPercentage: 9.93,
    totalRemainingTargetAmount: 945750
  });
  assert.equal(summaryTarget.isTargetDefined, true);
  assert.equal(summaryTarget.status, "remaining");
  assert.equal(summaryTarget.remainingAmount, 945750);
  assert.equal(summaryTarget.exceededByAmount, null);

  const display = formatRepRemainingTargetDisplay(summaryTarget, formatMoneyEn, enTargetLabels);
  assert.equal(display.isAchieved, false);
  assert.equal(display.valueText, "945,750.00");
  assert.equal(display.subtext, undefined);
});

test("6. Target exceeded (negative remaining amount) shows Target Achieved and Exceeded by amount", () => {
  const rowTarget = extractRepRowRemainingTarget({
    isTargetDefined: true,
    targetAmount: 10000,
    achievementPercentage: 125,
    remainingTargetAmount: -2500
  });
  assert.equal(rowTarget.isTargetDefined, true);
  assert.equal(rowTarget.status, "achieved");
  assert.equal(rowTarget.remainingAmount, -2500);
  assert.equal(rowTarget.exceededByAmount, 2500);

  const enDisplay = formatRepRemainingTargetDisplay(rowTarget, formatMoneyEn, enTargetLabels);
  assert.equal(enDisplay.isAchieved, true);
  assert.equal(enDisplay.valueText, "Target Achieved");
  assert.equal(enDisplay.subtext, "Exceeded by 2,500.00");

  const arDisplay = formatRepRemainingTargetDisplay(rowTarget, formatMoneyEn, arTargetLabels);
  assert.equal(arDisplay.isAchieved, true);
  assert.equal(arDisplay.valueText, "تم تحقيق المستهدف");
  assert.equal(arDisplay.subtext, "تجاوز المستهدف بمقدار 2,500.00");
});

test("7. Target undefined shows No Target Defined", () => {
  const rowTarget = extractRepRowRemainingTarget({
    isTargetDefined: false,
    targetAmount: null,
    achievementPercentage: null,
    remainingTargetAmount: null
  });
  assert.equal(rowTarget.isTargetDefined, false);
  assert.equal(rowTarget.status, "undefined");

  const enDisplay = formatRepRemainingTargetDisplay(rowTarget, formatMoneyEn, enTargetLabels);
  assert.equal(enDisplay.valueText, "No Target Defined");

  const arDisplay = formatRepRemainingTargetDisplay(rowTarget, formatMoneyEn, arTargetLabels);
  assert.equal(arDisplay.valueText, "لم يُحدد تارجت");
});

test("8. Total Compensation precision prevents floating point drift", () => {
  const metrics = extractRepRowCompensation({
    isSalaryDataAvailable: true,
    salaryCost: 1000.1,
    incentivesAmount: 200.2
  });
  assert.equal(metrics.totalCompensation, 1200.3);
});

test("9. reportsPage.ts and translations.ts preserve existing Warehouse filter & exports and wire DEFECT-09 helpers", () => {
  const srcRoot = path.resolve(import.meta.dirname, "../src");
  const reportsTs = fs.readFileSync(path.join(srcRoot, "pages/reportsPage.ts"), "utf8");
  const translationsTs = fs.readFileSync(path.join(srcRoot, "i18n/translations.ts"), "utf8");

  // Existing filters & exports preserved
  assert.ok(reportsTs.includes("data-wh"));
  assert.ok(reportsTs.includes("warehouseId"));
  assert.ok(reportsTs.includes("api/v1/reports/representative-performance?${buildQuery()}"));
  assert.ok(reportsTs.includes("api/v1/reports/representative-performance/export/excel?${buildQuery()}"));
  assert.ok(reportsTs.includes("api/v1/reports/representative-performance/export/pdf?${buildQuery()}&lang=${getLang()}"));

  // DEFECT-09 helpers wired in both summary KPIs and row detail drawer
  assert.ok(reportsTs.includes("extractRepSummaryCompensation"));
  assert.ok(reportsTs.includes("extractRepRowCompensation"));
  assert.ok(reportsTs.includes("extractRepSummaryRemainingTarget"));
  assert.ok(reportsTs.includes("extractRepRowRemainingTarget"));
  assert.ok(reportsTs.includes("renderRepCompensationKpiCard"));

  // Required localization keys present in both languages
  for (const label of [
    'salaryCost: "Salary Cost"',
    'incentivesAmount: "Incentives Amount"',
    'totalCompensation: "Total Compensation"',
    'remainingTarget: "Remaining Target"',
    'targetAchieved: "Target Achieved"',
    'exceededBy: "Exceeded by"',
    'salaryCost: "تكلفة الرواتب"',
    'incentivesAmount: "قيمة الحوافز"',
    'totalCompensation: "إجمالي الرواتب والحوافز"',
    'remainingTarget: "المتبقي من المستهدف"',
    'targetAchieved: "تم تحقيق المستهدف"',
    'exceededBy: "تجاوز المستهدف بمقدار"'
  ]) {
    assert.ok(translationsTs.includes(label), `Missing translation entry: ${label}`);
  }
});

function createElementStub() {
  const children = new Map();
  const listeners = new Map();
  return {
    innerHTML: "",
    value: "",
    disabled: false,
    dataset: {},
    style: {},
    className: "",
    classList: {
      add() {},
      remove() {},
      toggle() {},
      contains() { return false; }
    },
    children,
    setAttribute() {},
    getAttribute() { return null; },
    addEventListener(type, fn) {
      const list = listeners.get(type) ?? [];
      list.push(fn);
      listeners.set(type, list);
    },
    removeEventListener() {},
    appendChild() {},
    querySelector(selector) {
      if (!children.has(selector)) {
        children.set(selector, createElementStub());
      }
      return children.get(selector);
    },
    querySelectorAll() {
      return [];
    },
    async trigger(type) {
      for (const fn of listeners.get(type) ?? []) {
        await fn({ preventDefault() {}, target: this, currentTarget: this });
      }
    }
  };
}

const sharedWebviewListeners = [];
let activeWebviewResponder = null;
let esmHookRegistered = false;

async function mountRepPerformanceAndCapture(reportResponse, lang = "en") {
  const requestedPaths = [];
  const storage = new Map([["sms_lang", lang]]);

  const prevWindow = globalThis.window;
  const prevDocument = globalThis.document;
  const prevLocalStorage = globalThis.localStorage;

  activeWebviewResponder = (msg) => {
    requestedPaths.push(msg.path ?? msg.type);
    const isRepPerf = typeof msg.path === "string" && msg.path.startsWith("api/v1/reports/representative-performance?");
    const payload = isRepPerf
      ? { id: msg.id, success: true, data: reportResponse }
      : { id: msg.id, success: true, data: { items: [], totalCount: 0, pageNumber: 1, pageSize: 100, totalPages: 1 } };
    for (const listener of sharedWebviewListeners) {
      listener({ data: payload });
    }
  };

  const mockWebview = {
    addEventListener(type, fn) {
      if (type === "message") sharedWebviewListeners.push(fn);
    },
    postMessage(msg) {
      queueMicrotask(() => activeWebviewResponder?.(msg));
    }
  };

  globalThis.window = {
    chrome: { webview: mockWebview },
    addEventListener() {},
    removeEventListener() {}
  };
  globalThis.localStorage = {
    getItem(k) { return storage.has(k) ? storage.get(k) : null; },
    setItem(k, v) { storage.set(k, String(v)); },
    removeItem(k) { storage.delete(k); }
  };
  globalThis.document = {
    documentElement: { dir: lang === "ar" ? "rtl" : "ltr", lang },
    body: createElementStub(),
    createElement() { return createElementStub(); },
    addEventListener() {},
    removeEventListener() {},
    querySelector() { return null; },
    querySelectorAll() { return []; }
  };

  try {
    if (!esmHookRegistered) {
      esmHookRegistered = true;
      const { register } = await import("node:module");
      register(`data:text/javascript,${encodeURIComponent(`
        import fs from "node:fs";
        import { fileURLToPath, pathToFileURL } from "node:url";
        import path from "node:path";
        export async function resolve(specifier, context, nextResolve) {
          if (specifier.startsWith(".") && context.parentURL?.includes(".test-dist") && !path.extname(specifier)) {
            const basePath = path.resolve(path.dirname(fileURLToPath(context.parentURL)), specifier);
            if (fs.existsSync(basePath + ".js")) {
              return nextResolve(pathToFileURL(basePath + ".js").href, context);
            }
          }
          return nextResolve(specifier, context);
        }
      `)}`);
    }

    const translationsMod = await import("../.test-dist/i18n/translations.js");
    if (typeof translationsMod.setLang === "function") {
      translationsMod.setLang(lang);
    }
    const { renderReportsPage } = await import("../.test-dist/pages/reportsPage.js");

    const root = createElementStub();
    renderReportsPage(root);

    // Flush microtasks for lookup fetches + initial representative-performance fetch
    for (let i = 0; i < 15; i++) {
      await new Promise((resolve) => setImmediate(resolve));
    }

    const host = root.querySelector("[data-report-host]");
    const allHtml = [...host.children.values()].map((el) => el.innerHTML).join("\n");
    const kpiHtml = [...host.children.entries()]
      .find(([sel]) => sel.includes("kpi"))?.[1]?.innerHTML ?? "";
    const tableHtml = [...host.children.entries()]
      .find(([sel]) => sel.includes("table") || sel.includes("result"))?.[1]?.innerHTML ?? "";

    return {
      requestedPaths,
      host,
      kpiHtml,
      tableHtml,
      allHtml,
      t: translationsMod.t
    };
  } finally {
    globalThis.window = prevWindow;
    globalThis.document = prevDocument;
    globalThis.localStorage = prevLocalStorage;
  }
}

test("10. renderReportsPage renders non-zero, zero, and null discounts accurately in KPI cards and table rows", async () => {
  // Case A: Non-zero summary & row discounts (including Unassigned Representative row)
  const nonZeroPayload = {
    summary: {
      totalRepresentatives: 2,
      totalInvoicesCount: 2,
      totalGrossSales: 4000,
      totalDiscountsAmount: 500,
      totalReturnsAmount: 200,
      totalNetSales: 3300,
      totalCostOfGoodsSold: 1000,
      totalGrossProfit: 2300,
      totalCollectionsAmount: 0,
      totalRemainingBalance: 3300,
      totalActiveCustomers: 1,
      totalInactiveCustomers: 0,
      totalCustomersAssigned: 1,
      totalTargetAmount: 5000,
      overallAchievementPercentage: 66,
      totalRemainingTargetAmount: 1700,
      isTargetDefined: true,
      totalSalaryCost: null,
      isSalaryDataAvailable: false,
      totalIncentivesAmount: 0,
      isIncentiveDataAvailable: true,
      totalVehicleExpenses: 0,
      totalNetContribution: null
    },
    pagedRows: {
      pageNumber: 1,
      pageSize: 20,
      totalCount: 2,
      totalPages: 1,
      items: [
        {
          representativeId: 1,
          representativeCode: "REP-01",
          representativeNameAr: "مندوب 1",
          representativeNameEn: "Rep One",
          phone: null,
          assignedVehicleId: null,
          assignedVehicleNameAr: null,
          assignedVehicleNameEn: null,
          invoicesCount: 1,
          grossSales: 3000,
          discountsAmount: 300,
          returnsAmount: 0,
          netSales: 2700,
          costOfGoodsSold: 800,
          grossProfit: 1900,
          totalAssignedCustomers: 1,
          activeCustomers: 1,
          inactiveCustomers: 0,
          targetAmount: 5000,
          achievementPercentage: 54,
          remainingTargetAmount: 2300,
          isTargetDefined: true,
          salaryCost: null,
          isSalaryDataAvailable: false,
          incentivesAmount: 0,
          isIncentiveDataAvailable: true,
          vehicleExpensesAmount: 0,
          netContribution: null,
          collectionsAmount: 0,
          topProductCode: null,
          topProductNameAr: null,
          topProductNameEn: null,
          topProductQty: 0,
          leastProductCode: null,
          leastProductNameAr: null,
          leastProductNameEn: null,
          leastProductQty: 0
        },
        {
          representativeId: 0,
          representativeCode: "UNASSIGNED",
          representativeNameAr: "غير محدد",
          representativeNameEn: "Unassigned Representative",
          phone: null,
          assignedVehicleId: null,
          assignedVehicleNameAr: null,
          assignedVehicleNameEn: null,
          invoicesCount: 1,
          grossSales: 1000,
          discountsAmount: 200,
          returnsAmount: 200,
          netSales: 600,
          costOfGoodsSold: 200,
          grossProfit: 400,
          totalAssignedCustomers: 0,
          activeCustomers: 0,
          inactiveCustomers: 0,
          targetAmount: null,
          achievementPercentage: null,
          remainingTargetAmount: null,
          isTargetDefined: false,
          salaryCost: null,
          isSalaryDataAvailable: false,
          incentivesAmount: 0,
          isIncentiveDataAvailable: true,
          vehicleExpensesAmount: 0,
          netContribution: null,
          collectionsAmount: 0,
          topProductCode: null,
          topProductNameAr: null,
          topProductNameEn: null,
          topProductQty: 0,
          leastProductCode: null,
          leastProductNameAr: null,
          leastProductNameEn: null,
          leastProductQty: 0
        }
      ]
    }
  };

  const enRender = await mountRepPerformanceAndCapture(nonZeroPayload, "en");
  assert.ok(enRender.requestedPaths.some((p) => typeof p === "string" && p.startsWith("api/v1/reports/representative-performance?")));
  assert.ok(enRender.kpiHtml.includes(enRender.t("discounts")), "KPI area should include Discounts label");
  assert.ok(enRender.kpiHtml.includes("500.00"), "KPI area should render formatted totalDiscountsAmount = 500.00");
  assert.ok(enRender.kpiHtml.includes("3,300.00"), "KPI area should render formatted totalNetSales = 3,300.00");
  assert.ok(enRender.tableHtml.includes("text-amber-600\">300.00</td>"), "Table row 1 should render discountsAmount = 300.00");
  assert.ok(enRender.tableHtml.includes("text-amber-600\">200.00</td>"), "Unassigned row should render discountsAmount = 200.00");

  // Case B: Zero discounts & Arabic label
  const zeroPayload = {
    ...nonZeroPayload,
    summary: { ...nonZeroPayload.summary, totalDiscountsAmount: 0, totalNetSales: 3800 },
    pagedRows: {
      ...nonZeroPayload.pagedRows,
      items: [{ ...nonZeroPayload.pagedRows.items[0], discountsAmount: 0, netSales: 3000 }]
    }
  };
  const arZeroRender = await mountRepPerformanceAndCapture(zeroPayload, "ar");
  assert.ok(arZeroRender.kpiHtml.includes(arZeroRender.t("discounts")), "Arabic KPI area should include الخصومات label");
  assert.ok(arZeroRender.kpiHtml.includes("0.00"), "KPI area should render zero totalDiscountsAmount as 0.00");
  assert.ok(arZeroRender.tableHtml.includes("text-amber-600\">0.00</td>"), "Table row should render zero discountsAmount as 0.00");

  // Case C: Missing / null optional values follow existing frontend conventions (formatMoney -> 0.00, salary unavailable, no target defined)
  const nullPayload = {
    ...nonZeroPayload,
    summary: {
      ...nonZeroPayload.summary,
      totalDiscountsAmount: null,
      totalTargetAmount: null,
      overallAchievementPercentage: null,
      totalRemainingTargetAmount: null,
      isTargetDefined: false,
      totalSalaryCost: null,
      isSalaryDataAvailable: false,
      totalIncentivesAmount: null
    },
    pagedRows: {
      ...nonZeroPayload.pagedRows,
      items: [
        {
          ...nonZeroPayload.pagedRows.items[0],
          discountsAmount: undefined,
          targetAmount: null,
          achievementPercentage: null,
          remainingTargetAmount: null,
          isTargetDefined: false,
          salaryCost: null,
          isSalaryDataAvailable: false,
          incentivesAmount: null
        }
      ]
    }
  };
  const nullRender = await mountRepPerformanceAndCapture(nullPayload, "en");
  assert.ok(nullRender.kpiHtml.includes("0.00"), "Null totalDiscountsAmount should safely format to 0.00");
  assert.ok(nullRender.kpiHtml.includes("Data Unavailable"), "Missing salary should remain Data Unavailable");
  assert.ok(nullRender.kpiHtml.includes("No Target Defined"), "Missing target should render No Target Defined");
  assert.ok(nullRender.tableHtml.includes("text-amber-600\">0.00</td>"), "Undefined row discountsAmount should safely format to 0.00");
});

test("11. renderReportsPage displays Current Outstanding Balance label and live-balance note in EN and AR", async () => {
  const payload = {
    summary: {
      totalRepresentatives: 1,
      totalInvoicesCount: 0,
      totalGrossSales: 0,
      totalDiscountsAmount: 0,
      totalReturnsAmount: 0,
      totalNetSales: 0,
      totalCostOfGoodsSold: 0,
      totalGrossProfit: 0,
      totalCollectionsAmount: 0,
      totalOutstandingCustomerBalances: 5000,
      totalActiveCustomers: 1,
      totalInactiveCustomers: 0,
      totalCustomersAssigned: 1,
      totalTargetAmount: null,
      overallAchievementPercentage: null,
      totalRemainingTargetAmount: null,
      isTargetDefined: false,
      totalSalaryCost: null,
      isSalaryDataAvailable: false,
      totalIncentivesAmount: 0,
      isIncentiveDataAvailable: true,
      totalApprovedVehicleExpenses: 0,
      totalNetRepresentativeContribution: null
    },
    pagedRows: {
      pageNumber: 1,
      pageSize: 20,
      totalCount: 1,
      totalPages: 1,
      items: [
        {
          representativeId: 1,
          representativeCode: "REP-01",
          representativeNameAr: "رامي",
          representativeNameEn: "Rami",
          phone: null,
          assignedVehicleId: null,
          assignedVehicleNameAr: null,
          assignedVehicleNameEn: null,
          invoicesCount: 0,
          grossSales: 0,
          discountsAmount: 0,
          returnsAmount: 0,
          netSales: 0,
          costOfGoodsSold: 0,
          grossProfit: 0,
          outstandingCustomerBalance: 5000,
          totalCustomersCount: 1,
          activeCustomersCount: 1,
          inactiveCustomersCount: 0,
          targetAmount: null,
          achievementPercentage: null,
          remainingTargetAmount: null,
          isTargetDefined: false,
          salaryCost: null,
          isSalaryDataAvailable: false,
          incentivesAmount: 0,
          isIncentiveDataAvailable: true,
          approvedVehicleExpenses: 0,
          netContribution: null,
          collectionsAmount: 0,
          topSellingProductCode: null,
          topSellingProductNameAr: null,
          topSellingProductNameEn: null,
          topSellingProductNetQuantity: 0,
          leastSellingProductCode: null,
          leastSellingProductNameAr: null,
          leastSellingProductNameEn: null,
          leastSellingProductNetQuantity: 0
        }
      ]
    }
  };

  const enRender = await mountRepPerformanceAndCapture(payload, "en");
  assert.ok(enRender.kpiHtml.includes("Current Outstanding Balance"));
  assert.ok(enRender.kpiHtml.includes("Current balance as of today; not limited to the selected date range."));
  assert.ok(enRender.kpiHtml.includes("5,000.00"));
  assert.ok(enRender.tableHtml.includes("Current Outstanding Balance"));
  assert.ok(enRender.tableHtml.includes("5,000.00"));

  const arRender = await mountRepPerformanceAndCapture(payload, "ar");
  assert.ok(arRender.kpiHtml.includes("المديونية الحالية"));
  assert.ok(arRender.kpiHtml.includes("الرصيد الحالي حتى اليوم، ولا يقتصر على الفترة المحددة."));
  assert.ok(arRender.kpiHtml.includes("5,000.00"));
  assert.ok(arRender.tableHtml.includes("المديونية الحالية"));
  assert.ok(arRender.tableHtml.includes("5,000.00"));
});

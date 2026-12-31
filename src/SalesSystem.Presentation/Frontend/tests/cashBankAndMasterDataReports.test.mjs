import assert from "node:assert/strict";
import test from "node:test";

function createElementStub() {
  let _innerHTML = "";
  const children = new Map();
  const childrenAll = new Map();
  const listeners = new Map();
  return {
    get innerHTML() { return _innerHTML; },
    set innerHTML(val) {
      _innerHTML = val;
      children.clear();
      childrenAll.clear();
    },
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
    remove() {},
    querySelector(selector) {
      if (!children.has(selector)) {
        children.set(selector, createElementStub());
      }
      return children.get(selector);
    },
    querySelectorAll(selector) {
      if (!childrenAll.has(selector)) {
        childrenAll.set(selector, []);
      }
      return childrenAll.get(selector);
    },
    async trigger(type) {
      for (const fn of [...(listeners.get(type) ?? [])]) {
        await fn({ preventDefault() {}, target: this, currentTarget: this });
      }
    }
  };
}

const sharedWebviewListeners = [];
let activeWebviewResponder = null;
let esmHookRegistered = false;

async function ensureModules(lang = "en") {
  const storage = new Map([["sms_lang", lang]]);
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
  globalThis.requestAnimationFrame = () => 0;
  globalThis.document = {
    documentElement: { dir: lang === "ar" ? "rtl" : "ltr", lang },
    body: createElementStub(),
    createElement() { return createElementStub(); },
    getElementById() { return null; },
    addEventListener() {},
    removeEventListener() {},
    querySelector() { return null; },
    querySelectorAll() { return []; }
  };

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
  return { renderReportsPage, t: translationsMod.t };
}

async function flushMicrotasks(count = 15) {
  for (let i = 0; i < count; i++) {
    await new Promise((resolve) => setImmediate(resolve));
  }
}

async function mountReportTab(tabKey, lang, handler) {
  const { renderReportsPage } = await ensureModules(lang);
  const requests = [];

  activeWebviewResponder = (msg) => {
    requests.push({ type: msg.type, method: msg.method, path: msg.path });
    const result = handler(msg);
    for (const listener of sharedWebviewListeners) {
      listener({ data: result });
    }
  };

  const root = createElementStub();
  const tabBtn = createElementStub();
  tabBtn.dataset.reportTab = tabKey;
  root.children.set("[data-report-tab]", tabBtn);
  const originalQueryAll = root.querySelectorAll.bind(root);
  let tabQueried = false;
  root.querySelectorAll = (sel) => {
    if (sel === "[data-report-tab]" && !tabQueried) {
      tabQueried = true;
      return [tabBtn];
    }
    return originalQueryAll(sel);
  };

  renderReportsPage(root);
  await flushMicrotasks();
  await tabBtn.trigger("click");
  await flushMicrotasks();

  const host = root.querySelector("[data-report-host]");
  return { root, host, requests };
}

// =========================================================================
// DEFECT-15: Treasury & Banks Report (CashAndBankReportDto contract)
// =========================================================================

test("DEFECT-15: renderCashBank renders KPIs, multiple accountBalances, transaction ledger, and pagination from actual backend DTO", async () => {
  const cashBankPayload = (pageNumber = 1) => ({
    summary: {
      totalOpeningBalance: 10000,
      totalInflows: 5500,
      totalOutflows: 2000,
      netMovement: 3500,
      totalClosingBalance: 13500,
      accountBalances: [
        { accountNameAr: "الخزينة الرئيسية", accountNameEn: "Main Cash Treasury", accountType: 1, bankAccountId: null, currentBalance: 4500 },
        { accountNameAr: "البنك الأهلي", accountNameEn: "National Bank", accountType: 2, bankAccountId: 7, currentBalance: 9000 }
      ]
    },
    pagedTransactions: {
      items: [
        {
          transactionId: 101,
          transactionDate: "2026-12-01",
          accountNameAr: "الخزينة الرئيسية",
          accountNameEn: "Main Cash Treasury",
          transactionType: 5,
          direction: 1,
          amount: 5500,
          signedAmount: 5500,
          balanceAfter: 15500,
          referenceNumber: "REC-2026-0001",
          relatedPartyNameAr: "عميل النيل",
          relatedPartyNameEn: "Nile Customer",
          notes: "Invoice payment"
        },
        {
          transactionId: 102,
          transactionDate: "2026-12-02",
          accountNameAr: "البنك الأهلي",
          accountNameEn: "National Bank",
          transactionType: 7,
          direction: 2,
          amount: 2000,
          signedAmount: -2000,
          balanceAfter: 13500,
          referenceNumber: "EXP-2026-0002",
          relatedPartyNameAr: null,
          relatedPartyNameEn: null,
          notes: "Office rent"
        }
      ],
      pageNumber,
      pageSize: 20,
      totalCount: 25,
      totalPages: 2,
      hasPreviousPage: pageNumber > 1,
      hasNextPage: pageNumber < 2
    }
  });

  const { host, requests } = await mountReportTab("cash-bank", "en", (msg) => {
    if (typeof msg.path === "string" && msg.path.startsWith("api/v1/reports/cash-bank?")) {
      const m = /pageNumber=(\d+)/.exec(msg.path);
      return { id: msg.id, success: true, data: cashBankPayload(m ? Number(m[1]) : 1) };
    }
    return { id: msg.id, success: true, data: { items: [], totalCount: 0, pageNumber: 1, pageSize: 100, totalPages: 1 } };
  });

  const kpiHtml = host.querySelector("[data-kpi-area]").innerHTML;
  const accountsHtml = host.querySelector("[data-accounts-area]").innerHTML;
  const tableHtml = host.querySelector("[data-table-area]").innerHTML;
  const pageBar = host.querySelector("[data-page-bar]");

  // KPI cards match actual backend summary fields
  assert.ok(kpiHtml.includes("10,000.00"), "Should render totalOpeningBalance");
  assert.ok(kpiHtml.includes("5,500.00"), "Should render totalInflows");
  assert.ok(kpiHtml.includes("2,000.00"), "Should render totalOutflows");
  assert.ok(kpiHtml.includes("3,500.00"), "Should render netMovement");
  assert.ok(kpiHtml.includes("13,500.00"), "Should render totalClosingBalance");

  // Account balances rendered
  assert.ok(accountsHtml.includes("Main Cash Treasury"));
  assert.ok(accountsHtml.includes("National Bank"));
  assert.ok(accountsHtml.includes("#7"));
  assert.ok(accountsHtml.includes("4,500.00"));
  assert.ok(accountsHtml.includes("9,000.00"));

  // Transaction ledger columns rendered
  assert.ok(tableHtml.includes("2026-12-01"));
  assert.ok(tableHtml.includes("REC-2026-0001"));
  assert.ok(tableHtml.includes("Nile Customer"));
  assert.ok(tableHtml.includes("Invoice payment"));
  assert.ok(tableHtml.includes("EXP-2026-0002"));
  assert.ok(tableHtml.includes("-2,000.00"));
  assert.ok(tableHtml.includes("Office rent"));

  // Pagination click triggers pageNumber=2
  assert.ok(pageBar.innerHTML.includes("25"));
  await pageBar.querySelector("[data-next]").trigger("click");
  await flushMicrotasks();
  assert.ok(requests.some((r) => typeof r.path === "string" && r.path.includes("api/v1/reports/cash-bank?") && r.path.includes("pageNumber=2")));
});

test("DEFECT-15: renderCashBank handles empty pagedTransactions and API error cleanly", async () => {
  const emptyRes = await mountReportTab("cash-bank", "en", (msg) => {
    if (typeof msg.path === "string" && msg.path.startsWith("api/v1/reports/cash-bank?")) {
      return {
        id: msg.id,
        success: true,
        data: {
          summary: {
            totalOpeningBalance: 0,
            totalInflows: 0,
            totalOutflows: 0,
            netMovement: 0,
            totalClosingBalance: 0,
            accountBalances: []
          },
          pagedTransactions: {
            items: [],
            pageNumber: 1,
            pageSize: 20,
            totalCount: 0,
            totalPages: 0,
            hasPreviousPage: false,
            hasNextPage: false
          }
        }
      };
    }
    return { id: msg.id, success: true, data: { items: [], totalCount: 0, pageNumber: 1, pageSize: 100, totalPages: 1 } };
  });
  assert.ok(emptyRes.host.querySelector("[data-table-area]").innerHTML.includes("No records"), "Empty transactions should render empty state");

  const errRes = await mountReportTab("cash-bank", "en", (msg) => {
    if (typeof msg.path === "string" && msg.path.startsWith("api/v1/reports/cash-bank?")) {
      return { id: msg.id, success: false, error: { code: "Reports.Failed", message: "Backend cash-bank error", type: 7 } };
    }
    return { id: msg.id, success: true, data: { items: [], totalCount: 0, pageNumber: 1, pageSize: 100, totalPages: 1 } };
  });
  assert.ok(errRes.host.querySelector("[data-table-area]").innerHTML.includes("Backend cash-bank error"));
  assert.equal(errRes.host.querySelector("[data-kpi-area]").innerHTML, "");
  assert.equal(errRes.host.querySelector("[data-accounts-area]").innerHTML, "");
});

// =========================================================================
// DEFECT-16: Basic Data Summary Report (MasterDataSummaryReportDto contract)
// =========================================================================

test("DEFECT-16: renderMasterData supports all 5 summary types, localized cards, pagination, and export param forwarding", async () => {
  const { host, requests } = await mountReportTab("master-data", "ar", (msg) => {
    if (typeof msg.path === "string" && msg.path.startsWith("api/v1/reports/master-data-summary?")) {
      const mType = /summaryType=(\d+)/.exec(msg.path);
      const mPage = /pageNumber=(\d+)/.exec(msg.path);
      const summaryType = mType ? Number(mType[1]) : 1;
      const pageNumber = mPage ? Number(mPage[1]) : 1;
      return {
        id: msg.id,
        success: true,
        data: {
          summaryType,
          metricCards: [
            { labelAr: `بطاقة ${summaryType}`, labelEn: `Card ${summaryType}`, value: String(summaryType * 10), subtextAr: `تفصيل ${summaryType}`, subtextEn: `Sub ${summaryType}` }
          ],
          pagedRows: {
            items: [
              {
                id: summaryType,
                code: `CODE-${summaryType}`,
                nameAr: `عنصر ${summaryType}`,
                nameEn: `Item ${summaryType}`,
                detail1: "D1",
                detail2: "D2",
                detail3: "D3",
                metricValue1: 1200,
                metricValue2: 300,
                isActive: true
              }
            ],
            pageNumber,
            pageSize: 20,
            totalCount: 40,
            totalPages: 2,
            hasPreviousPage: pageNumber > 1,
            hasNextPage: pageNumber < 2
          }
        }
      };
    }
    if (msg.type === "export") {
      return { id: msg.id, success: true, data: { saved: true, fileName: "export.bin" } };
    }
    return { id: msg.id, success: true, data: { items: [], totalCount: 0, pageNumber: 1, pageSize: 100, totalPages: 1 } };
  });

  // Switch across all 5 MasterDataSummaryType values
  const typeSelect = host.querySelector("[data-summary-type]");
  for (const tVal of [1, 2, 3, 4, 5]) {
    if (tVal !== 1) {
      typeSelect.value = String(tVal);
      await typeSelect.trigger("change");
      await flushMicrotasks();
    }
    assert.ok(host.querySelector("[data-cards-host]").innerHTML.includes(`بطاقة ${tVal}`));
    assert.ok(host.querySelector("[data-cards-host]").innerHTML.includes(`تفصيل ${tVal}`));
    assert.ok(host.querySelector("[data-table-area]").innerHTML.includes(`CODE-${tVal}`));
    assert.ok(requests.some((r) => typeof r.path === "string" && r.path.includes(`api/v1/reports/master-data-summary?summaryType=${tVal}`)));
  }

  // Pagination click on Warehouse (type 5)
  await host.querySelector("[data-page-bar]").querySelector("[data-next]").trigger("click");
  await flushMicrotasks();
  assert.ok(requests.some((r) => typeof r.path === "string" && r.path.includes("summaryType=5") && r.path.includes("pageNumber=2")));

  // Excel & PDF export forward selected summaryType + lang
  await host.querySelector("[data-excel-btn]").trigger("click");
  await host.querySelector("[data-pdf-btn]").trigger("click");
  await flushMicrotasks();
  const exportPaths = requests.filter((r) => r.type === "export").map((r) => r.path);
  assert.ok(
    exportPaths.includes("api/v1/reports/master-data-summary/export/excel?summaryType=5&pageNumber=2&pageSize=20"),
    `Expected Excel export path with summaryType=5&pageNumber=2&pageSize=20, got: ${JSON.stringify(exportPaths)}`
  );
  assert.ok(
    exportPaths.includes("api/v1/reports/master-data-summary/export/pdf?summaryType=5&pageNumber=2&pageSize=20&lang=ar"),
    `Expected PDF export path with summaryType=5&pageNumber=2&pageSize=20&lang=ar, got: ${JSON.stringify(exportPaths)}`
  );
});

test("DEFECT-16: renderMasterData handles empty pagedRows and API error cleanly", async () => {
  const emptyRes = await mountReportTab("master-data", "en", (msg) => {
    if (typeof msg.path === "string" && msg.path.startsWith("api/v1/reports/master-data-summary?")) {
      return {
        id: msg.id,
        success: true,
        data: {
          summaryType: 1,
          metricCards: [{ labelAr: "عملاء", labelEn: "Customers", value: "0", subtextAr: null, subtextEn: null }],
          pagedRows: { items: [], pageNumber: 1, pageSize: 20, totalCount: 0, totalPages: 0, hasPreviousPage: false, hasNextPage: false }
        }
      };
    }
    return { id: msg.id, success: true, data: { items: [], totalCount: 0, pageNumber: 1, pageSize: 100, totalPages: 1 } };
  });
  assert.ok(emptyRes.host.querySelector("[data-cards-host]").innerHTML.includes("Customers"));
  assert.ok(emptyRes.host.querySelector("[data-table-area]").innerHTML.includes("No records"));

  const errRes = await mountReportTab("master-data", "en", (msg) => {
    if (typeof msg.path === "string" && msg.path.startsWith("api/v1/reports/master-data-summary?")) {
      return { id: msg.id, success: false, error: { code: "Reports.Failed", message: "Backend master-data error", type: 7 } };
    }
    return { id: msg.id, success: true, data: { items: [], totalCount: 0, pageNumber: 1, pageSize: 100, totalPages: 1 } };
  });
  assert.ok(errRes.host.querySelector("[data-table-area]").innerHTML.includes("Backend master-data error"));
  assert.equal(errRes.host.querySelector("[data-cards-host]").innerHTML, "");
});

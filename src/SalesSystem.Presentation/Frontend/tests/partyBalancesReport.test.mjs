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

async function mountPartyBalances(lang, handler) {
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
  tabBtn.dataset.reportTab = "party-balances";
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
  return { host, requests };
}

test("DEFECT-17: renderPartyBalances renders Customer and Supplier DTOs, switches partyType, paginates, and forwards exports", async () => {
  const { host, requests } = await mountPartyBalances("en", (msg) => {
    if (typeof msg.path === "string" && msg.path.startsWith("api/v1/reports/party-balances?")) {
      const isSupplier = msg.path.includes("partyType=2");
      const mPage = /pageNumber=(\d+)/.exec(msg.path);
      const pageNumber = mPage ? Number(mPage[1]) : 1;
      return {
        id: msg.id,
        success: true,
        data: {
          summary: {
            totalParties: 25,
            totalOpeningBalance: isSupplier ? 2000 : 1000,
            totalPeriodDebits: isSupplier ? 500 : 4000,
            totalPeriodCredits: isSupplier ? 3000 : 1500,
            totalClosingBalance: isSupplier ? 4500 : 3500
          },
          pagedRows: {
            items: [
              {
                partyId: isSupplier ? 20 : 10,
                partyCode: isSupplier ? "SUP-01" : "CUS-01",
                partyNameAr: isSupplier ? "مورد 1" : "عميل 1",
                partyNameEn: isSupplier ? "Supplier One" : "Customer One",
                phone: "01000000001",
                areaNameAr: "المعادي",
                areaNameEn: "Maadi",
                openingBalance: isSupplier ? 2000 : 1000,
                periodDebits: isSupplier ? 500 : 4000,
                periodCredits: isSupplier ? 3000 : 1500,
                periodNetChange: isSupplier ? 2500 : 2500,
                closingBalance: isSupplier ? 4500 : 3500
              }
            ],
            pageNumber,
            pageSize: 20,
            totalCount: 25,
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

  // Initial load defaults to partyType=1 (Customer) without an "All Parties" option
  assert.ok(!host.innerHTML.includes("All Parties"));
  assert.ok(requests.some((r) => typeof r.path === "string" && r.path.startsWith("api/v1/reports/party-balances?partyType=1")));
  assert.ok(host.querySelector("[data-kpi-area]").innerHTML.includes("3,500.00"));
  assert.ok(host.querySelector("[data-table-area]").innerHTML.includes("CUS-01"));
  assert.ok(host.querySelector("[data-table-area]").innerHTML.includes("Customer One"));
  assert.ok(host.querySelector("[data-table-area]").innerHTML.includes("Maadi"));
  assert.ok(host.querySelector("[data-table-area]").innerHTML.includes("Customer"));
  assert.ok(!host.querySelector("[data-table-area]").innerHTML.includes("NaN"));

  // Switch to Supplier (partyType=2)
  const typeSelect = host.querySelector("[data-type]");
  typeSelect.value = "2";
  await typeSelect.trigger("change");
  await flushMicrotasks();
  assert.ok(requests.some((r) => typeof r.path === "string" && r.path.startsWith("api/v1/reports/party-balances?partyType=2")));
  assert.ok(host.querySelector("[data-kpi-area]").innerHTML.includes("4,500.00"));
  assert.ok(host.querySelector("[data-table-area]").innerHTML.includes("SUP-01"));
  assert.ok(host.querySelector("[data-table-area]").innerHTML.includes("Supplier One"));
  assert.ok(host.querySelector("[data-table-area]").innerHTML.includes("Supplier"));

  // Pagination click moves to page 2
  await host.querySelector("[data-page-bar]").querySelector("[data-next]").trigger("click");
  await flushMicrotasks();
  assert.ok(requests.some((r) => typeof r.path === "string" && r.path.includes("partyType=2") && r.path.includes("pageNumber=2")));

  // Exports forward partyType=2 and pageNumber=2
  await host.querySelector("[data-excel-btn]").trigger("click");
  await host.querySelector("[data-pdf-btn]").trigger("click");
  await flushMicrotasks();
  const exportPaths = requests.filter((r) => r.type === "export").map((r) => r.path);
  assert.ok(exportPaths.some((p) => p.startsWith("api/v1/reports/party-balances/export/excel?partyType=2&pageNumber=2&pageSize=20")));
  assert.ok(exportPaths.some((p) => p.startsWith("api/v1/reports/party-balances/export/pdf?partyType=2&pageNumber=2&pageSize=20") && p.endsWith("&lang=en")));
});

test("DEFECT-17: renderPartyBalances supports Arabic labels, empty rows, and API error cleanup", async () => {
  const arEmpty = await mountPartyBalances("ar", (msg) => {
    if (typeof msg.path === "string" && msg.path.startsWith("api/v1/reports/party-balances?")) {
      return {
        id: msg.id,
        success: true,
        data: {
          summary: { totalParties: 0, totalOpeningBalance: 0, totalPeriodDebits: 0, totalPeriodCredits: 0, totalClosingBalance: 0 },
          pagedRows: { items: [], pageNumber: 1, pageSize: 20, totalCount: 0, totalPages: 0, hasPreviousPage: false, hasNextPage: false }
        }
      };
    }
    return { id: msg.id, success: true, data: { items: [], totalCount: 0, pageNumber: 1, pageSize: 100, totalPages: 1 } };
  });
  assert.ok(arEmpty.host.querySelector("[data-kpi-area]").innerHTML.includes("عدد الجهات"));
  assert.ok(arEmpty.host.querySelector("[data-kpi-area]").innerHTML.includes("حركات المدين"));
  assert.ok(arEmpty.host.querySelector("[data-kpi-area]").innerHTML.includes("حركات الدائن"));
  assert.ok(arEmpty.host.querySelector("[data-table-area]").innerHTML.includes("لا توجد"));

  const errRes = await mountPartyBalances("en", (msg) => {
    if (typeof msg.path === "string" && msg.path.startsWith("api/v1/reports/party-balances?")) {
      return { id: msg.id, success: false, error: { code: "Reports.Failed", message: "Backend party-balances error", type: 7 } };
    }
    return { id: msg.id, success: true, data: { items: [], totalCount: 0, pageNumber: 1, pageSize: 100, totalPages: 1 } };
  });
  assert.ok(errRes.host.querySelector("[data-table-area]").innerHTML.includes("Backend party-balances error"));
  assert.equal(errRes.host.querySelector("[data-kpi-area]").innerHTML, "");
  assert.equal(errRes.host.querySelector("[data-page-bar]").innerHTML, "");
});

test("DEFECT-17: Customer rows default null, missing, and undefined openingBalance to 0.00 while preserving positive and negative values", async () => {
  const { host } = await mountPartyBalances("en", (msg) => {
    if (typeof msg.path === "string" && msg.path.startsWith("api/v1/reports/party-balances?")) {
      return {
        id: msg.id,
        success: true,
        data: {
          summary: { totalParties: 5, totalOpeningBalance: 500, totalPeriodDebits: 0, totalPeriodCredits: 0, totalClosingBalance: 500 },
          pagedRows: {
            items: [
              { partyId: 1, partyCode: "C-NULL", partyNameAr: "عميل 1", partyNameEn: "Null Opening", phone: null, areaNameAr: null, areaNameEn: null, openingBalance: null, periodDebits: 0, periodCredits: 0, periodNetChange: 0, closingBalance: 0 },
              { partyId: 2, partyCode: "C-MISS", partyNameAr: "عميل 2", partyNameEn: "Missing Opening", phone: null, areaNameAr: null, areaNameEn: null, periodDebits: 0, periodCredits: 0, periodNetChange: 0, closingBalance: 0 },
              { partyId: 3, partyCode: "C-UNDEF", partyNameAr: "عميل 3", partyNameEn: "Undefined Opening", phone: null, areaNameAr: null, areaNameEn: null, openingBalance: undefined, periodDebits: 0, periodCredits: 0, periodNetChange: 0, closingBalance: 0 },
              { partyId: 4, partyCode: "C-POS", partyNameAr: "عميل 4", partyNameEn: "Positive Opening", phone: null, areaNameAr: null, areaNameEn: null, openingBalance: 1250.5, periodDebits: 0, periodCredits: 0, periodNetChange: 0, closingBalance: 1250.5 },
              { partyId: 5, partyCode: "C-NEG", partyNameAr: "عميل 5", partyNameEn: "Negative Opening", phone: null, areaNameAr: null, areaNameEn: null, openingBalance: -750.5, periodDebits: 0, periodCredits: 0, periodNetChange: 0, closingBalance: -750.5 }
            ],
            pageNumber: 1,
            pageSize: 20,
            totalCount: 5,
            totalPages: 1,
            hasPreviousPage: false,
            hasNextPage: false
          }
        }
      };
    }
    return { id: msg.id, success: true, data: { items: [], totalCount: 0, pageNumber: 1, pageSize: 100, totalPages: 1 } };
  });

  const tableHtml = host.querySelector("[data-table-area]").innerHTML;
  assert.ok(!tableHtml.includes("NaN"), "Rendered table must not contain NaN");
  assert.ok(!tableHtml.includes("undefined"), "Rendered table must not contain undefined");

  const extractOpeningCell = (code) => {
    const start = tableHtml.indexOf(code);
    assert.ok(start >= 0, `Row ${code} not found`);
    const rowEnd = tableHtml.indexOf("</tr>", start);
    const rowHtml = tableHtml.slice(start, rowEnd);
    const tdMatch = /<td class="p-2\.5 text-end text-ink-muted">([^<]+)<\/td>/.exec(rowHtml);
    assert.ok(tdMatch, `Opening balance cell not found for ${code}`);
    return tdMatch[1];
  };

  assert.equal(extractOpeningCell("C-NULL"), "0.00");
  assert.equal(extractOpeningCell("C-MISS"), "0.00");
  assert.equal(extractOpeningCell("C-UNDEF"), "0.00");
  assert.equal(extractOpeningCell("C-POS"), "1,250.50");
  assert.equal(extractOpeningCell("C-NEG"), "-750.50");
});

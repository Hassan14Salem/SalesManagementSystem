import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import test from "node:test";
import { fileURLToPath } from "node:url";
import ts from "typescript";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const modulePath = path.resolve(__dirname, "../src/pages/customerFlatStatement.ts");

function loadHelperModule() {
  const source = fs.readFileSync(modulePath, "utf8");
  const transpiled = ts.transpileModule(source, {
    compilerOptions: {
      module: ts.ModuleKind.ESNext,
      target: ts.ScriptTarget.ES2022
    }
  }).outputText;
  const dataUrl = `data:text/javascript;base64,${Buffer.from(transpiled, "utf8").toString("base64")}`;
  return import(dataUrl);
}

const helper = await loadHelperModule();
const {
  STATEMENT_ROW_TYPE,
  renderCustomerFlatStatementTableHtml,
  renderCustomerFlatStatementPrintHtml
} = helper;

function esc(v) {
  return String(v ?? "")
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;");
}

function makeOpts(lang = "en") {
  return {
    lang,
    labels: {
      rowType: lang === "ar" ? "النوع" : "Type",
      docDate: lang === "ar" ? "التاريخ" : "Date",
      docNumber: lang === "ar" ? "رقم المستند" : "Doc #",
      description: lang === "ar" ? "البيان" : "Description",
      product: lang === "ar" ? "الصنف" : "Product",
      unit: lang === "ar" ? "الوحدة" : "Unit",
      quantity: lang === "ar" ? "الكمية" : "Qty",
      unitPrice: lang === "ar" ? "السعر" : "Unit Price",
      discount: lang === "ar" ? "الخصم" : "Discount",
      tax: lang === "ar" ? "الضريبة" : "Tax",
      lineTotal: lang === "ar" ? "إجمالي البند" : "Line Total",
      docTotal: lang === "ar" ? "إجمالي المستند" : "Doc Total",
      debit: lang === "ar" ? "مدين" : "Debit",
      credit: lang === "ar" ? "دائن" : "Credit",
      receivableAfter: lang === "ar" ? "رصيد المديونية" : "Receivable Bal.",
      refundAfter: lang === "ar" ? "رصيد مسترد" : "Refund Payable Bal.",
      reversal: lang === "ar" ? "إلغاء" : "Reversal",
      emptyPeriod: lang === "ar" ? "لا توجد مستندات ضمن الفلاتر المحددة." : "No documents found for the selected filters.",
      openingBalance: lang === "ar" ? "الرصيد الافتتاحي" : "Opening Balance",
      closingBalance: lang === "ar" ? "الرصيد الختامي" : "Closing Balance",
      groupDocInfo: lang === "ar" ? "بيانات المستند" : "Document Information",
      groupItemInfo: lang === "ar" ? "تفاصيل الصنف" : "Item Details",
      groupFinancialInfo: lang === "ar" ? "الملخص المالي" : "Financial Summary",
      rowTypeOpening: lang === "ar" ? "افتتاحي" : "Opening",
      rowTypeItem: lang === "ar" ? "بند" : "Item",
      rowTypeDocTotal: lang === "ar" ? "إجمالي مستند" : "Doc Total",
      rowTypeTransaction: lang === "ar" ? "حركة مالية" : "Movement",
      rowTypeClosing: lang === "ar" ? "ختامي" : "Closing",
      authoritativeTotalLabel: lang === "ar" ? "إجمالي المستند" : "Document Total",
      title: lang === "ar" ? "كشف حساب العميل" : "Customer Statement of Account",
      customerLabel: lang === "ar" ? "العميل" : "Customer",
      periodLabel: lang === "ar" ? "الفترة" : "Period"
    },
    formatMoney: (n) => Number(n).toFixed(2),
    formatQty: (n) => String(n),
    escapeHtml: esc
  };
}

function makeSampleStatement() {
  return {
    customerId: 5,
    fromDate: "2026-12-01",
    toDate: "2026-12-31",
    openingReceivableBalance: 500,
    openingRefundPayableBalance: 100,
    closingReceivableBalance: 2700,
    closingRefundPayableBalance: 1100,
    totalDocumentCount: 3,
    pageNumber: 1,
    pageSize: 20,
    rows: [
      {
        rowType: STATEMENT_ROW_TYPE.OpeningBalance,
        documentId: null,
        documentNumber: null,
        transactionDateUtc: "2026-12-01T00:00:00Z",
        transactionTypeCode: "OpeningBalance",
        descriptionAr: "الرصيد الافتتاحي",
        descriptionEn: "Opening Balance",
        isReversal: false,
        balanceAfter: 500,
        refundBalanceAfter: 100
      },
      // Multi-item Sales Invoice (header discount makes authoritative total 3200 != sum 3400)
      {
        rowType: STATEMENT_ROW_TYPE.Item,
        documentId: 101,
        documentNumber: "SI-2026-001",
        transactionDateUtc: "2026-12-10T10:30:00Z",
        transactionTypeCode: "SalesInvoice",
        descriptionAr: "فاتورة مبيعات",
        descriptionEn: "Sales Invoice",
        isReversal: false,
        productCode: "P-A",
        productNameAr: "صنف أ طويل جداً لاختبار اختصار النص على سطرين مع تلميح الاسم الكامل عند التمرير",
        productNameEn: "Very Long Product Name A Used To Verify Two Line Clamping And Full Tooltip",
        unitNameAr: "قطعة",
        unitNameEn: "Piece",
        quantity: 2,
        unitPrice: 1000,
        lineDiscountAmount: 100,
        lineTaxAmount: 0,
        lineTotal: 1900,
        debit: null,
        credit: null,
        balanceAfter: null,
        refundBalanceAfter: null
      },
      {
        rowType: STATEMENT_ROW_TYPE.Item,
        documentId: 101,
        documentNumber: "SI-2026-001",
        transactionDateUtc: "2026-12-10T10:30:00Z",
        transactionTypeCode: "SalesInvoice",
        descriptionAr: "فاتورة مبيعات",
        descriptionEn: "Sales Invoice",
        isReversal: false,
        productCode: "P-B",
        productNameAr: "صنف ب",
        productNameEn: "Product B",
        unitNameAr: "كرتونة",
        unitNameEn: "Box",
        quantity: 1,
        unitPrice: 1500,
        lineDiscountAmount: 0,
        lineTaxAmount: 0,
        lineTotal: 1500,
        debit: null,
        credit: null,
        balanceAfter: null,
        refundBalanceAfter: null
      },
      {
        rowType: STATEMENT_ROW_TYPE.DocumentTotal,
        documentId: 101,
        documentNumber: "SI-2026-001",
        transactionDateUtc: "2026-12-10T10:30:00Z",
        transactionTypeCode: "SalesInvoice",
        descriptionAr: "إجمالي فاتورة مبيعات",
        descriptionEn: "Sales Invoice Total",
        isReversal: false,
        headerDiscountAmount: 200,
        documentTaxAmount: 0,
        documentTotal: 3200,
        debit: 3200,
        credit: 0,
        balanceAfter: 3700,
        refundBalanceAfter: 100,
        notes: "Credit invoice"
      },
      // Single-row collection
      {
        rowType: STATEMENT_ROW_TYPE.Transaction,
        documentId: 102,
        documentNumber: "RC-2026-001",
        transactionDateUtc: "2026-12-11T09:00:00Z",
        transactionTypeCode: "CustomerCollection",
        descriptionAr: "تحصيل عميل",
        descriptionEn: "Customer Collection",
        isReversal: false,
        documentTotal: 1000,
        debit: 0,
        credit: 1000,
        balanceAfter: 2700,
        refundBalanceAfter: 100,
        notes: "Cash receipt"
      },
      // Sales return item + authoritative DocumentTotal updating RefundPayable only
      {
        rowType: STATEMENT_ROW_TYPE.Item,
        documentId: 103,
        documentNumber: "SR-2026-001",
        transactionDateUtc: "2026-12-12T12:15:00Z",
        transactionTypeCode: "SalesReturn",
        descriptionAr: "مرتجع مبيعات",
        descriptionEn: "Sales Return",
        isReversal: false,
        productCode: "P-A",
        productNameAr: "صنف أ",
        productNameEn: "Product A",
        unitNameAr: "قطعة",
        unitNameEn: "Piece",
        quantity: 1,
        unitPrice: 1000,
        lineDiscountAmount: 0,
        lineTaxAmount: 140,
        lineTotal: 1140,
        debit: null,
        credit: null,
        balanceAfter: null,
        refundBalanceAfter: null
      },
      {
        rowType: STATEMENT_ROW_TYPE.DocumentTotal,
        documentId: 103,
        documentNumber: "SR-2026-001",
        transactionDateUtc: "2026-12-12T12:15:00Z",
        transactionTypeCode: "SalesReturn",
        descriptionAr: "إجمالي مرتجع مبيعات",
        descriptionEn: "Sales Return Total",
        isReversal: false,
        documentTaxAmount: 140,
        documentTotal: 1000,
        debit: 0,
        credit: 1000,
        balanceAfter: 2700,
        refundBalanceAfter: 1100,
        notes: "Refund payable return"
      },
      {
        rowType: STATEMENT_ROW_TYPE.ClosingBalance,
        documentId: null,
        documentNumber: null,
        transactionDateUtc: "2026-12-31T23:59:59Z",
        transactionTypeCode: "ClosingBalance",
        descriptionAr: "الرصيد الختامي",
        descriptionEn: "Closing Balance",
        isReversal: false,
        balanceAfter: 2700,
        refundBalanceAfter: 1100
      }
    ]
  };
}

function countRowColumns(trHtml) {
  const tds = [...trHtml.matchAll(/<(?:td|th)\b([^>]*)>/g)];
  let total = 0;
  for (const m of tds) {
    const cs = m[1].match(/colspan="(\d+)"/);
    total += cs ? Number(cs[1]) : 1;
  }
  return total;
}

test("redesigned table uses explicit 15-column colgroup, 3 grouped headers, and aligned colspans on every row", () => {
  const html = renderCustomerFlatStatementTableHtml(makeSampleStatement(), makeOpts("en"));
  assert.ok(html.includes("table-fixed"));
  const cols = html.match(/<col\s+style="width:\d+px"\s*\/>/g) ?? [];
  assert.equal(cols.length, 15);

  assert.ok(html.includes("Document Information"));
  assert.ok(html.includes("Item Details"));
  assert.ok(html.includes("Financial Summary"));

  const rows = [...html.matchAll(/<tr\b[\s\S]*?<\/tr>/g)].map((m) => m[0]);
  assert.ok(rows.length >= 9); // 2 header rows + 8 data rows
  for (const row of rows) {
    assert.equal(countRowColumns(row), 15, `Row colspan sum mismatch:\n${row}`);
  }
});

test("multi-item invoice clamps long product name to 2 lines with full tooltip and shows authoritative DocumentTotal once", () => {
  const html = renderCustomerFlatStatementTableHtml(makeSampleStatement(), makeOpts("en"));
  const itemMatches = html.match(/data-row-type="Item" data-doc-number="SI-2026-001"/g) ?? [];
  const totalMatches = html.match(/data-row-type="DocumentTotal" data-doc-number="SI-2026-001"/g) ?? [];
  assert.equal(itemMatches.length, 2);
  assert.equal(totalMatches.length, 1);

  // Clamped product cell with full tooltip
  assert.ok(html.includes('class="line-clamp-2 overflow-hidden text-ellipsis break-words" data-col="product" title="P-A - Very Long Product Name A Used To Verify Two Line Clamping And Full Tooltip"'));
  // Authoritative total 3200.00 is rendered (NOT JS-summed 3400.00)
  assert.ok(html.includes('data-col="doc-total">3200.00<'));
  assert.ok(!html.includes(">3400.00<"));
  // Localized row-type labels (no raw enum names rendered inside visible cell text)
  assert.ok(html.includes(">Doc Total</td>"));
  assert.ok(!html.includes(">DocumentTotal</td>"));
  assert.ok(!html.includes(">Transaction</td>"));
});

test("financial columns stay empty on Item rows and no expandable controls exist", () => {
  const html = renderCustomerFlatStatementTableHtml(makeSampleStatement(), makeOpts("en"));
  const itemRowBlocks = [...html.matchAll(/<tr data-row-type="Item"[\s\S]*?<\/tr>/g)].map((m) => m[0]);
  assert.equal(itemRowBlocks.length, 3);
  for (const rowHtml of itemRowBlocks) {
    assert.ok(rowHtml.includes('data-col="debit"></td>'));
    assert.ok(rowHtml.includes('data-col="credit"></td>'));
    assert.ok(rowHtml.includes('data-col="balance-after"></td>'));
    assert.ok(rowHtml.includes('data-col="refund-after"></td>'));
  }
  assert.ok(!html.includes("<details"));
  assert.ok(!html.includes("data-expand"));
});

test("single-row collection, sales return items, and separate receivable/refund balances render accurately", () => {
  const html = renderCustomerFlatStatementTableHtml(makeSampleStatement(), makeOpts("en"));
  assert.equal((html.match(/data-row-type="Transaction" data-doc-number="RC-2026-001"/g) ?? []).length, 1);
  assert.equal((html.match(/data-row-type="Item" data-doc-number="SR-2026-001"/g) ?? []).length, 1);
  assert.equal((html.match(/data-row-type="DocumentTotal" data-doc-number="SR-2026-001"/g) ?? []).length, 1);

  const closingMatch = html.match(/<tr data-row-type="ClosingBalance"[\s\S]*?<\/tr>/);
  assert.ok(closingMatch);
  assert.ok(closingMatch[0].includes('data-col="balance-after">2700.00<'));
  assert.ok(closingMatch[0].includes('data-col="refund-after">1100.00<'));
});

test("OpeningBalance appears first, ClosingBalance appears last, and empty state aligns to 15 columns", () => {
  const html = renderCustomerFlatStatementTableHtml(makeSampleStatement(), makeOpts("en"));
  assert.ok(html.indexOf('data-row-type="OpeningBalance"') < html.indexOf('data-doc-number="SI-2026-001"'));
  assert.ok(html.lastIndexOf('data-doc-number="SR-2026-001"') < html.indexOf('data-row-type="ClosingBalance"'));

  const empty = {
    ...makeSampleStatement(),
    totalDocumentCount: 0,
    rows: [
      makeSampleStatement().rows[0],
      makeSampleStatement().rows[makeSampleStatement().rows.length - 1]
    ]
  };
  const emptyHtml = renderCustomerFlatStatementTableHtml(empty, makeOpts("en"));
  assert.ok(emptyHtml.includes('data-row-type="EmptyPeriod"'));
  assert.ok(emptyHtml.includes('colspan="15"'));
});

test("Arabic RTL and English LTR directions, LTR doc numbers/dates, and flat print HTML", () => {
  const arHtml = renderCustomerFlatStatementTableHtml(makeSampleStatement(), makeOpts("ar"));
  assert.ok(arHtml.includes('dir="rtl"'));
  assert.ok(arHtml.includes("بيانات المستند"));
  assert.ok(arHtml.includes("تفاصيل الصنف"));
  assert.ok(arHtml.includes("الملخص المالي"));
  assert.ok(arHtml.includes(">إجمالي مستند</td>"));
  assert.ok(arHtml.includes('<span dir="ltr">SI-2026-001</span>'));

  const printHtml = renderCustomerFlatStatementPrintHtml(
    makeSampleStatement(),
    "C-005 - Customer",
    "2026-12-01 → 2026-12-31",
    makeOpts("ar")
  );
  assert.ok(printHtml.includes('dir="rtl"'));
  assert.ok(printHtml.includes(".line-clamp-2"));
  assert.ok(printHtml.includes('data-row-type="Item"'));
  assert.ok(!printHtml.includes("<details"));
});

test("compact item column headers use exact EN/AR abbreviations, tooltips, keyboard focus, and Unit immediately after Product", () => {
  const arHtml = renderCustomerFlatStatementTableHtml(makeSampleStatement(), makeOpts("ar"));
  const enHtml = renderCustomerFlatStatementTableHtml(makeSampleStatement(), makeOpts("en"));

  // Exact header order in second thead row
  const getHeaderLabels = (html) => {
    const theadRows = [...html.matchAll(/<tr\b[\s\S]*?<\/tr>/g)].map((m) => m[0]);
    const colHeaderRow = theadRows[1];
    return [...colHeaderRow.matchAll(/<th\b[^>]*>([\s\S]*?)<\/th>/g)].map((m) => m[1].trim());
  };

  assert.deepEqual(getHeaderLabels(arHtml).slice(4, 11), ["الصنف", "الوحدة", "ك", "س", "خ", "ض", "إج"]);
  assert.deepEqual(getHeaderLabels(enHtml).slice(4, 11), ["Product", "Unit", "Qty", "Price", "Disc.", "Tax", "Total"]);

  // Full localized tooltips + aria-label + keyboard focus (tabindex="0")
  for (const [hdr, full] of [
    ["qty", "الكمية"],
    ["price", "سعر الوحدة"],
    ["disc", "الخصم"],
    ["tax", "الضريبة"],
    ["total", "إجمالي البند"]
  ]) {
    assert.ok(arHtml.includes(`tabindex="0" title="${full}" aria-label="${full}" data-hdr="${hdr}"`), `Missing AR tooltip for ${hdr}`);
  }
  for (const [hdr, full] of [
    ["qty", "Quantity"],
    ["price", "Unit Price"],
    ["disc", "Discount"],
    ["tax", "Tax"],
    ["total", "Item Total"]
  ]) {
    assert.ok(enHtml.includes(`tabindex="0" title="${full}" aria-label="${full}" data-hdr="${hdr}"`), `Missing EN tooltip for ${hdr}`);
  }

  // Row cell mapping matches new order: Product -> Unit -> Qty -> Unit Price -> Discount -> Tax -> Line Total
  const firstItemRow = enHtml.match(/<tr data-row-type="Item"[\s\S]*?<\/tr>/)[0];
  const order = ['data-col="product"', 'data-col="unit"', 'data-col="qty"', 'data-col="unit-price"', 'data-col="discount"', 'data-col="tax"', 'data-col="line-total"'];
  const indices = order.map((tok) => firstItemRow.indexOf(tok));
  assert.ok(indices.every((i) => i > -1));
  for (let i = 1; i < indices.length; i++) {
    assert.ok(indices[i] > indices[i - 1], `Cell ${order[i]} out of order`);
  }
  assert.ok(firstItemRow.includes('data-col="unit">Piece</td>'));
  assert.ok(firstItemRow.includes('data-col="qty">2</td>'));
});

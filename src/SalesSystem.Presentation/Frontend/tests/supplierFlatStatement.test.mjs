import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import test from "node:test";
import { fileURLToPath } from "node:url";
import ts from "typescript";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const helperPath = path.resolve(__dirname, "../src/pages/customerFlatStatement.ts");
const purchasingPath = path.resolve(__dirname, "../src/pages/purchasingPage.ts");

function loadHelperModule() {
  const source = fs.readFileSync(helperPath, "utf8");
  const transpiled = ts.transpileModule(source, {
    compilerOptions: {
      module: ts.ModuleKind.ESNext,
      target: ts.ScriptTarget.ES2022
    }
  }).outputText;
  const dataUrl = `data:text/javascript;base64,${Buffer.from(transpiled, "utf8").toString("base64")}`;
  return import(dataUrl);
}

const {
  STATEMENT_ROW_TYPE,
  renderCustomerFlatStatementTableHtml,
  renderCustomerFlatStatementPrintHtml
} = await loadHelperModule();

function esc(v) {
  return String(v ?? "")
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;");
}

function makeSupplierOpts(lang = "ar") {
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
      receivableAfter: lang === "ar" ? "المستحق للمورد" : "Payable Bal.",
      refundAfter: lang === "ar" ? "مستحق لنا من المورد" : "Refund Rec.",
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
      title: lang === "ar" ? "كشف حساب المورد" : "Supplier Statement of Account",
      customerLabel: lang === "ar" ? "المورد" : "Supplier",
      periodLabel: lang === "ar" ? "التاريخ" : "Period"
    },
    formatMoney: (n) => Number(n).toFixed(2),
    formatQty: (n) => String(n),
    escapeHtml: esc
  };
}

function makeSampleSupplierStatement() {
  return {
    customerId: 7,
    fromDate: "2026-12-01",
    toDate: "2026-12-31",
    openingReceivableBalance: 0,
    openingRefundPayableBalance: 0,
    closingReceivableBalance: 1200,
    closingRefundPayableBalance: 1140,
    totalDocumentCount: 3,
    pageNumber: 1,
    pageSize: 20,
    rows: [
      {
        rowType: STATEMENT_ROW_TYPE.OpeningBalance,
        documentId: null, documentNumber: null, transactionDateUtc: "2026-12-01T00:00:00Z",
        transactionTypeCode: "OpeningBalance", descriptionAr: "الرصيد الافتتاحي", descriptionEn: "Opening Balance",
        isReversal: false, balanceAfter: 0, refundBalanceAfter: 0
      },
      {
        rowType: STATEMENT_ROW_TYPE.Item,
        documentId: 1, documentNumber: "PI-2026-001", transactionDateUtc: "2026-12-05T10:00:00Z",
        transactionTypeCode: "PurchaseInvoice", descriptionAr: "فاتورة مشتريات", descriptionEn: "Purchase Invoice",
        isReversal: false, productCode: "P-1", productNameAr: "صنف شراء أ", productNameEn: "Purchase Item A",
        unitNameAr: "قطعة", unitNameEn: "Piece", quantity: 2, unitPrice: 500, lineDiscountAmount: 100, lineTaxAmount: 0, lineTotal: 900
      },
      {
        rowType: STATEMENT_ROW_TYPE.Item,
        documentId: 1, documentNumber: "PI-2026-001", transactionDateUtc: "2026-12-05T10:00:00Z",
        transactionTypeCode: "PurchaseInvoice", descriptionAr: "فاتورة مشتريات", descriptionEn: "Purchase Invoice",
        isReversal: false, productCode: "P-2", productNameAr: "صنف شراء ب", productNameEn: "Purchase Item B",
        unitNameAr: "كرتونة", unitNameEn: "Box", quantity: 1, unitPrice: 800, lineDiscountAmount: 0, lineTaxAmount: 0, lineTotal: 800
      },
      {
        rowType: STATEMENT_ROW_TYPE.DocumentTotal,
        documentId: 1, documentNumber: "PI-2026-001", transactionDateUtc: "2026-12-05T10:00:00Z",
        transactionTypeCode: "PurchaseInvoice", descriptionAr: "إجمالي فاتورة مشتريات", descriptionEn: "Purchase Invoice Total",
        isReversal: false, documentTotal: 1700, debit: 0, credit: 1700, balanceAfter: 1700, refundBalanceAfter: 0
      },
      {
        rowType: STATEMENT_ROW_TYPE.Transaction,
        documentId: 2, documentNumber: "SP-2026-001", transactionDateUtc: "2026-12-07T09:00:00Z",
        transactionTypeCode: "SupplierPayment", descriptionAr: "دفعة مورد", descriptionEn: "Supplier Payment",
        isReversal: false, documentTotal: 500, debit: 500, credit: 0, balanceAfter: 1200, refundBalanceAfter: 0
      },
      {
        rowType: STATEMENT_ROW_TYPE.Item,
        documentId: 3, documentNumber: "PR-2026-001", transactionDateUtc: "2026-12-10T11:00:00Z",
        transactionTypeCode: "PurchaseReturn", descriptionAr: "مرتجع مشتريات", descriptionEn: "Purchase Return",
        isReversal: false, productCode: "P-1", productNameAr: "صنف شراء أ", productNameEn: "Purchase Item A",
        unitNameAr: "قطعة", unitNameEn: "Piece", quantity: 1, unitPrice: 1000, lineDiscountAmount: 0, lineTaxAmount: 0, lineTotal: 1140
      },
      {
        rowType: STATEMENT_ROW_TYPE.DocumentTotal,
        documentId: 3, documentNumber: "PR-2026-001", transactionDateUtc: "2026-12-10T11:00:00Z",
        transactionTypeCode: "PurchaseReturn", descriptionAr: "إجمالي مرتجع مشتريات", descriptionEn: "Purchase Return Total",
        isReversal: false, documentTaxAmount: 140, documentTotal: 1140, debit: 1140, credit: 0, balanceAfter: 1200, refundBalanceAfter: 1140
      },
      {
        rowType: STATEMENT_ROW_TYPE.ClosingBalance,
        documentId: null, documentNumber: null, transactionDateUtc: "2026-12-31T23:59:59Z",
        transactionTypeCode: "ClosingBalance", descriptionAr: "الرصيد الختامي", descriptionEn: "Closing Balance",
        isReversal: false, balanceAfter: 1200, refundBalanceAfter: 1140
      }
    ]
  };
}

test("purchasingPage.ts integrates /suppliers/ledger/flat, reuses shared flat renderer, and preserves exports", () => {
  const src = fs.readFileSync(purchasingPath, "utf8");
  assert.ok(src.includes("api/v1/purchasing/suppliers/ledger/flat"));
  assert.ok(!src.includes("api/v1/purchasing/suppliers/ledger${"));
  assert.ok(src.includes("renderCustomerFlatStatementTableHtml"));
  assert.ok(src.includes("renderCustomerFlatStatementPrintHtml"));
  assert.ok(src.includes("api/v1/purchasing/suppliers/ledger/export/excel"));
  assert.ok(src.includes("api/v1/purchasing/suppliers/ledger/export/pdf"));
  assert.ok(src.includes('t("payableAfterCol")'));
  assert.ok(src.includes('t("refundRecAfterCol")'));
});

test("supplier flat statement renders 15 columns, Arabic/English labels, separate balances, and blank item financials", () => {
  const arHtml = renderCustomerFlatStatementTableHtml(makeSampleSupplierStatement(), makeSupplierOpts("ar"));
  assert.ok(arHtml.includes('dir="rtl"'));
  assert.ok(arHtml.includes("المستحق للمورد"));
  assert.ok(arHtml.includes("مستحق لنا من المورد"));
  assert.ok(arHtml.includes('data-row-type="OpeningBalance"'));
  assert.ok(arHtml.includes('data-row-type="ClosingBalance"'));
  assert.ok(arHtml.includes('data-col="doc-total">1700.00<'));
  assert.ok(arHtml.includes('data-col="doc-total">1140.00<'));

  // Tax-inclusive purchase return item has blank tax and zero financial movements
  const retItem = arHtml.match(/<tr data-row-type="Item" data-doc-number="PR-2026-001"[\s\S]*?<\/tr>/)[0];
  assert.ok(retItem.includes('data-col="tax"></td>'));
  assert.ok(retItem.includes('data-col="line-total">1140.00<'));
  assert.ok(retItem.includes('data-col="debit"></td>'));
  assert.ok(retItem.includes('data-col="credit"></td>'));
  assert.ok(retItem.includes('data-col="balance-after"></td>'));
  assert.ok(retItem.includes('data-col="refund-after"></td>'));

  // Closing balance keeps Payable (1200) and Refund Receivable (1140) separate
  const closing = arHtml.match(/<tr data-row-type="ClosingBalance"[\s\S]*?<\/tr>/)[0];
  assert.ok(closing.includes('data-col="balance-after">1200.00<'));
  assert.ok(closing.includes('data-col="refund-after">1140.00<'));

  // English LTR + print HTML
  const enHtml = renderCustomerFlatStatementTableHtml(makeSampleSupplierStatement(), makeSupplierOpts("en"));
  assert.ok(enHtml.includes('dir="ltr"'));
  assert.ok(enHtml.includes("Payable Bal."));
  assert.ok(enHtml.includes("Refund Rec."));

  const printHtml = renderCustomerFlatStatementPrintHtml(
    makeSampleSupplierStatement(),
    "S-007 - Supplier",
    "2026-12-01 → 2026-12-31",
    makeSupplierOpts("ar")
  );
  assert.ok(printHtml.includes("كشف حساب المورد"));
  assert.ok(printHtml.includes('data-row-type="Item"'));
  assert.ok(!printHtml.includes("<details"));
});

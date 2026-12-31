import type { CustomerFlatStatementDto, StatementFlatRowDto } from "../types";

export const STATEMENT_ROW_TYPE = {
  OpeningBalance: 1,
  Item: 2,
  DocumentTotal: 3,
  Transaction: 4,
  ClosingBalance: 5
} as const;

export interface FlatStatementRenderLabels {
  rowType: string;
  docDate: string;
  docNumber: string;
  description: string;
  product: string;
  unit: string;
  quantity: string;
  unitPrice: string;
  discount: string;
  tax: string;
  lineTotal: string;
  docTotal: string;
  debit: string;
  credit: string;
  receivableAfter: string;
  refundAfter: string;
  reversal: string;
  emptyPeriod: string;
  openingBalance: string;
  closingBalance: string;
  groupDocInfo: string;
  groupItemInfo: string;
  groupFinancialInfo: string;
  rowTypeOpening: string;
  rowTypeItem: string;
  rowTypeDocTotal: string;
  rowTypeTransaction: string;
  rowTypeClosing: string;
  authoritativeTotalLabel: string;
  title: string;
  customerLabel: string;
  periodLabel: string;
}

export interface FlatStatementRenderOptions {
  lang: "ar" | "en";
  labels: FlatStatementRenderLabels;
  formatMoney: (value: number) => string;
  formatQty: (value: number) => string;
  escapeHtml: (value: unknown) => string;
}

function fmtOptMoney(val: number | null | undefined, formatMoney: (v: number) => string, esc: (v: unknown) => string): string {
  if (val === null || val === undefined) return "";
  return esc(formatMoney(val));
}

function fmtOptQty(val: number | null | undefined, formatQty: (v: number) => string, esc: (v: unknown) => string): string {
  if (val === null || val === undefined) return "";
  return esc(formatQty(val));
}

export function formatFlatStatementDateParts(iso: string | null | undefined): { date: string; time: string } {
  if (!iso) return { date: "", time: "" };
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return { date: String(iso), time: "" };
  const pad = (n: number) => String(n).padStart(2, "0");
  return {
    date: `${d.getUTCFullYear()}-${pad(d.getUTCMonth() + 1)}-${pad(d.getUTCDate())}`,
    time: `${pad(d.getUTCHours())}:${pad(d.getUTCMinutes())}`
  };
}

export function formatFlatStatementDate(iso: string | null | undefined): string {
  const { date, time } = formatFlatStatementDateParts(iso);
  if (!date) return "";
  return time ? `${date} ${time}` : date;
}

export function getFlatRowTypeName(rowType: number): "opening" | "item" | "doc-total" | "transaction" | "closing" {
  switch (rowType) {
    case STATEMENT_ROW_TYPE.OpeningBalance:
      return "opening";
    case STATEMENT_ROW_TYPE.Item:
      return "item";
    case STATEMENT_ROW_TYPE.DocumentTotal:
      return "doc-total";
    case STATEMENT_ROW_TYPE.ClosingBalance:
      return "closing";
    default:
      return "transaction";
  }
}

export function getLocalizedRowTypeLabel(rowType: number, labels: FlatStatementRenderLabels): string {
  switch (getFlatRowTypeName(rowType)) {
    case "opening":
      return labels.rowTypeOpening;
    case "item":
      return labels.rowTypeItem;
    case "doc-total":
      return labels.rowTypeDocTotal;
    case "closing":
      return labels.rowTypeClosing;
    default:
      return labels.rowTypeTransaction;
  }
}

function renderDateCell(iso: string | null | undefined, esc: (v: unknown) => string): string {
  const { date, time } = formatFlatStatementDateParts(iso);
  if (!date) return "";
  return `<div dir="ltr" class="tabular-nums leading-tight">
    <div class="whitespace-nowrap">${esc(date)}</div>
    ${time ? `<div class="text-[10px] text-ink-muted whitespace-nowrap">${esc(time)}</div>` : ""}
  </div>`;
}

function renderFlatRowHtml(row: StatementFlatRowDto, opts: FlatStatementRenderOptions): string {
  const { lang, labels, formatMoney, formatQty, escapeHtml: esc } = opts;
  const rowKind = getFlatRowTypeName(row.rowType);
  const typeLabel = getLocalizedRowTypeLabel(row.rowType, labels);
  const desc = lang === "ar" ? row.descriptionAr : row.descriptionEn;
  const docNumRaw = row.documentNumber ?? "";
  const docNum = docNumRaw ? esc(docNumRaw) : "";
  const reversalSuffix = row.isReversal
    ? ` <span class="text-[10px] font-medium text-danger">(${esc(labels.reversal)})</span>`
    : "";
  const notesTitle = row.notes ? ` title="${esc(row.notes)}"` : "";

  const prodFull = row.productNameAr || row.productNameEn
    ? `${row.productCode ? `${row.productCode} - ` : ""}${lang === "ar" ? (row.productNameAr || row.productNameEn) : (row.productNameEn || row.productNameAr)}`
    : "";
  const unitName = lang === "ar" ? (row.unitNameAr || row.unitNameEn || "") : (row.unitNameEn || row.unitNameAr || "");

  // Opening Balance — subtle neutral highlight at top
  if (rowKind === "opening") {
    return `
      <tr data-row-type="OpeningBalance" class="bg-slate-100 dark:bg-slate-800/70 font-semibold border-b-2 border-border text-ink">
        <td class="px-1.5 py-2 text-[11px] whitespace-nowrap">${esc(typeLabel)}</td>
        <td class="px-1.5 py-2 text-[11px]"></td>
        <td class="px-1.5 py-2 text-[11px]">${renderDateCell(row.transactionDateUtc, esc)}</td>
        <td class="px-1.5 py-2 text-[11px]">${esc(desc || labels.openingBalance)}</td>
        <td class="px-1.5 py-2 border-s border-border/70" colspan="7"></td>
        <td class="px-1.5 py-2 border-s border-border/70 text-end tabular-nums whitespace-nowrap" data-col="debit"></td>
        <td class="px-1.5 py-2 text-end tabular-nums whitespace-nowrap" data-col="credit"></td>
        <td class="px-1.5 py-2 text-end tabular-nums whitespace-nowrap font-bold" data-col="balance-after">${fmtOptMoney(row.balanceAfter, formatMoney, esc)}</td>
        <td class="px-1.5 py-2 text-end tabular-nums whitespace-nowrap font-bold text-amber-700 dark:text-amber-400" data-col="refund-after">${fmtOptMoney(row.refundBalanceAfter, formatMoney, esc)}</td>
      </tr>`;
  }

  // Closing Balance — strong visual emphasis at bottom
  if (rowKind === "closing") {
    return `
      <tr data-row-type="ClosingBalance" class="bg-teal-50 dark:bg-teal-950/50 font-bold border-t-2 border-teal-700 text-teal-950 dark:text-teal-100">
        <td class="px-1.5 py-2.5 text-[11px] whitespace-nowrap">${esc(typeLabel)}</td>
        <td class="px-1.5 py-2.5 text-[11px]"></td>
        <td class="px-1.5 py-2.5 text-[11px]">${renderDateCell(row.transactionDateUtc, esc)}</td>
        <td class="px-1.5 py-2.5 text-[11px]">${esc(desc || labels.closingBalance)}</td>
        <td class="px-1.5 py-2.5 border-s border-teal-600/30" colspan="7"></td>
        <td class="px-1.5 py-2.5 border-s border-teal-600/30 text-end tabular-nums whitespace-nowrap" data-col="debit"></td>
        <td class="px-1.5 py-2.5 text-end tabular-nums whitespace-nowrap" data-col="credit"></td>
        <td class="px-1.5 py-2.5 text-end tabular-nums whitespace-nowrap text-teal-900 dark:text-teal-100" data-col="balance-after">${fmtOptMoney(row.balanceAfter, formatMoney, esc)}</td>
        <td class="px-1.5 py-2.5 text-end tabular-nums whitespace-nowrap text-amber-800 dark:text-amber-300" data-col="refund-after">${fmtOptMoney(row.refundBalanceAfter, formatMoney, esc)}</td>
      </tr>`;
  }

  // Item row — compact, clean, item fields only, NO financial movements
  if (rowKind === "item") {
    return `
      <tr data-row-type="Item" data-doc-number="${docNum}" class="bg-surface border-b border-border/40 text-ink hover:bg-slate-50/70 dark:hover:bg-slate-800/30">
        <td class="px-1.5 py-1.5 text-[10px] text-ink-muted whitespace-nowrap">${esc(typeLabel)}</td>
        <td class="px-1.5 py-1.5 font-mono text-[10.5px] text-ink-secondary whitespace-nowrap"><span dir="ltr">${docNum}</span></td>
        <td class="px-1.5 py-1.5 text-[10.5px] text-ink-secondary">${renderDateCell(row.transactionDateUtc, esc)}</td>
        <td class="px-1.5 py-1.5 text-[11px] text-ink-secondary leading-snug"><div class="line-clamp-2" title="${esc(desc)}">${esc(desc)}${reversalSuffix}</div></td>
        <td class="px-1.5 py-1.5 border-s border-border/70 text-[11px] font-medium leading-snug max-w-[180px]">
          <div class="line-clamp-2 overflow-hidden text-ellipsis break-words" data-col="product" title="${esc(prodFull)}">${esc(prodFull)}</div>
        </td>
        <td class="px-1.5 py-1.5 text-[10.5px] text-ink-secondary whitespace-nowrap" data-col="unit">${esc(unitName)}</td>
        <td class="px-1.5 py-1.5 text-end tabular-nums text-[11px] whitespace-nowrap" data-col="qty">${fmtOptQty(row.quantity, formatQty, esc)}</td>
        <td class="px-1.5 py-1.5 text-end tabular-nums text-[11px] whitespace-nowrap" data-col="unit-price">${fmtOptMoney(row.unitPrice, formatMoney, esc)}</td>
        <td class="px-1.5 py-1.5 text-end tabular-nums text-[11px] whitespace-nowrap text-ink-secondary" data-col="discount">${row.lineDiscountAmount ? fmtOptMoney(row.lineDiscountAmount, formatMoney, esc) : ""}</td>
        <td class="px-1.5 py-1.5 text-end tabular-nums text-[11px] whitespace-nowrap text-ink-secondary" data-col="tax">${row.lineTaxAmount ? fmtOptMoney(row.lineTaxAmount, formatMoney, esc) : ""}</td>
        <td class="px-1.5 py-1.5 text-end tabular-nums text-[11px] font-medium whitespace-nowrap" data-col="line-total">${fmtOptMoney(row.lineTotal, formatMoney, esc)}</td>
        <td class="px-1.5 py-1.5 border-s border-border/70 text-end tabular-nums whitespace-nowrap" data-col="debit"></td>
        <td class="px-1.5 py-1.5 text-end tabular-nums whitespace-nowrap" data-col="credit"></td>
        <td class="px-1.5 py-1.5 text-end tabular-nums whitespace-nowrap" data-col="balance-after"></td>
        <td class="px-1.5 py-1.5 text-end tabular-nums whitespace-nowrap" data-col="refund-after"></td>
      </tr>`;
  }

  // DocumentTotal row — visually distinct grouping footer with authoritative total & balances once
  if (rowKind === "doc-total") {
    return `
      <tr data-row-type="DocumentTotal" data-doc-number="${docNum}" class="bg-slate-50/90 dark:bg-slate-800/45 border-t border-border border-b-2 border-b-border font-semibold text-ink">
        <td class="px-1.5 py-1.5 text-[10.5px] font-semibold text-teal-800 dark:text-teal-300 whitespace-nowrap">${esc(typeLabel)}</td>
        <td class="px-1.5 py-1.5 font-mono text-[10.5px] whitespace-nowrap"><span dir="ltr">${docNum}</span></td>
        <td class="px-1.5 py-1.5 text-[10.5px]">${renderDateCell(row.transactionDateUtc, esc)}</td>
        <td class="px-1.5 py-1.5 text-[11px] leading-snug"${notesTitle}><div class="line-clamp-2">${esc(desc)}${reversalSuffix}</div></td>
        <td class="px-1.5 py-1.5 border-s border-border/70 text-[11px]" colspan="4">
          <div class="flex items-center justify-between gap-2">
            <span class="text-ink-secondary font-medium">${esc(labels.authoritativeTotalLabel)}</span>
            <span class="tabular-nums font-bold whitespace-nowrap" data-col="doc-total">${fmtOptMoney(row.documentTotal, formatMoney, esc)}</span>
          </div>
        </td>
        <td class="px-1.5 py-1.5 text-end tabular-nums text-[10.5px] whitespace-nowrap text-ink-secondary">${row.headerDiscountAmount ? fmtOptMoney(row.headerDiscountAmount, formatMoney, esc) : ""}</td>
        <td class="px-1.5 py-1.5 text-end tabular-nums text-[10.5px] whitespace-nowrap text-ink-secondary">${row.documentTaxAmount ? fmtOptMoney(row.documentTaxAmount, formatMoney, esc) : ""}</td>
        <td class="px-1.5 py-1.5 text-end tabular-nums whitespace-nowrap"></td>
        <td class="px-1.5 py-1.5 border-s border-border/70 text-end tabular-nums text-[11px] whitespace-nowrap text-amber-800 dark:text-amber-300" data-col="debit">${fmtOptMoney(row.debit, formatMoney, esc)}</td>
        <td class="px-1.5 py-1.5 text-end tabular-nums text-[11px] whitespace-nowrap text-teal-700 dark:text-teal-300" data-col="credit">${fmtOptMoney(row.credit, formatMoney, esc)}</td>
        <td class="px-1.5 py-1.5 text-end tabular-nums text-[11px] whitespace-nowrap font-bold" data-col="balance-after">${fmtOptMoney(row.balanceAfter, formatMoney, esc)}</td>
        <td class="px-1.5 py-1.5 text-end tabular-nums text-[11px] whitespace-nowrap font-bold text-amber-700 dark:text-amber-400" data-col="refund-after">${fmtOptMoney(row.refundBalanceAfter, formatMoney, esc)}</td>
      </tr>`;
  }

  // Transaction row — single-row financial movement (collections, refunds, opening tx, reversals)
  return `
    <tr data-row-type="Transaction" data-doc-number="${docNum}" class="bg-surface border-b border-border text-ink hover:bg-slate-50/70 dark:hover:bg-slate-800/30">
      <td class="px-1.5 py-2 text-[10.5px] text-ink-secondary whitespace-nowrap">${esc(typeLabel)}</td>
      <td class="px-1.5 py-2 font-mono text-[10.5px] whitespace-nowrap"><span dir="ltr">${docNum}</span></td>
      <td class="px-1.5 py-2 text-[10.5px]">${renderDateCell(row.transactionDateUtc, esc)}</td>
      <td class="px-1.5 py-2 text-[11px] font-medium leading-snug"${notesTitle}><div class="line-clamp-2">${esc(desc)}${reversalSuffix}</div></td>
      <td class="px-1.5 py-2 border-s border-border/70 text-[10.5px] text-ink-muted" colspan="7"></td>
      <td class="px-1.5 py-2 border-s border-border/70 text-end tabular-nums text-[11px] whitespace-nowrap text-amber-800 dark:text-amber-300 font-medium" data-col="debit">${fmtOptMoney(row.debit, formatMoney, esc)}</td>
      <td class="px-1.5 py-2 text-end tabular-nums text-[11px] whitespace-nowrap text-teal-700 dark:text-teal-300 font-medium" data-col="credit">${fmtOptMoney(row.credit, formatMoney, esc)}</td>
      <td class="px-1.5 py-2 text-end tabular-nums text-[11px] whitespace-nowrap font-semibold" data-col="balance-after">${fmtOptMoney(row.balanceAfter, formatMoney, esc)}</td>
      <td class="px-1.5 py-2 text-end tabular-nums text-[11px] whitespace-nowrap font-semibold text-amber-700 dark:text-amber-400" data-col="refund-after">${fmtOptMoney(row.refundBalanceAfter, formatMoney, esc)}</td>
    </tr>`;
}

export function renderCustomerFlatStatementTableHtml(
  statement: CustomerFlatStatementDto,
  opts: FlatStatementRenderOptions
): string {
  const { lang, labels, escapeHtml: esc } = opts;
  const dir = lang === "ar" ? "rtl" : "ltr";
  const rows = statement.rows ?? [];

  let bodyHtml = "";
  if (statement.totalDocumentCount === 0) {
    const opening = rows.find((r) => r.rowType === STATEMENT_ROW_TYPE.OpeningBalance);
    const closing = rows.find((r) => r.rowType === STATEMENT_ROW_TYPE.ClosingBalance);
    if (opening) bodyHtml += renderFlatRowHtml(opening, opts);
    bodyHtml += `
      <tr data-row-type="EmptyPeriod">
        <td colspan="15" class="px-4 py-6 text-center text-xs text-ink-muted">${esc(labels.emptyPeriod)}</td>
      </tr>`;
    if (closing) bodyHtml += renderFlatRowHtml(closing, opts);
  } else {
    bodyHtml = rows.map((r) => renderFlatRowHtml(r, opts)).join("");
  }

  const compactItemHeaders = lang === "ar"
    ? {
        qty: { short: "ك", full: "الكمية" },
        price: { short: "س", full: "سعر الوحدة" },
        disc: { short: "خ", full: "الخصم" },
        tax: { short: "ض", full: "الضريبة" },
        total: { short: "إج", full: "إجمالي البند" }
      }
    : {
        qty: { short: "Qty", full: "Quantity" },
        price: { short: "Price", full: "Unit Price" },
        disc: { short: "Disc.", full: "Discount" },
        tax: { short: "Tax", full: "Tax" },
        total: { short: "Total", full: "Item Total" }
      };

  return `
    <div dir="${dir}" class="overflow-x-auto rounded-card border border-border bg-surface">
      <table class="w-full min-w-[1180px] table-fixed border-collapse text-[11px]">
        <colgroup>
          <col style="width:68px" />
          <col style="width:96px" />
          <col style="width:80px" />
          <col style="width:112px" />
          <col style="width:180px" />
          <col style="width:56px" />
          <col style="width:44px" />
          <col style="width:68px" />
          <col style="width:62px" />
          <col style="width:58px" />
          <col style="width:78px" />
          <col style="width:74px" />
          <col style="width:74px" />
          <col style="width:84px" />
          <col style="width:80px" />
        </colgroup>
        <thead>
          <tr class="border-b border-border/80 bg-slate-200/70 dark:bg-slate-800/90 text-[10.5px] font-bold text-ink">
            <th colspan="4" class="px-2 py-1 text-center tracking-wide">${esc(labels.groupDocInfo)}</th>
            <th colspan="7" class="px-2 py-1 border-s border-border text-center tracking-wide">${esc(labels.groupItemInfo)}</th>
            <th colspan="4" class="px-2 py-1 border-s border-border text-center tracking-wide">${esc(labels.groupFinancialInfo)}</th>
          </tr>
          <tr class="border-b border-border bg-slate-100 dark:bg-slate-800 text-[10.5px] font-semibold text-ink-secondary">
            <th class="px-1.5 py-2 text-start whitespace-nowrap">${esc(labels.rowType)}</th>
            <th class="px-1.5 py-2 text-start whitespace-nowrap">${esc(labels.docNumber)}</th>
            <th class="px-1.5 py-2 text-start whitespace-nowrap">${esc(labels.docDate)}</th>
            <th class="px-1.5 py-2 text-start whitespace-nowrap">${esc(labels.description)}</th>
            <th class="px-1.5 py-2 border-s border-border/70 text-start whitespace-nowrap">${esc(labels.product)}</th>
            <th class="px-1.5 py-2 text-start whitespace-nowrap">${esc(labels.unit)}</th>
            <th class="px-1.5 py-2 text-end whitespace-nowrap cursor-help focus:outline-none focus:ring-1 focus:ring-inset focus:ring-teal-600" tabindex="0" title="${esc(compactItemHeaders.qty.full)}" aria-label="${esc(compactItemHeaders.qty.full)}" data-hdr="qty">${esc(compactItemHeaders.qty.short)}</th>
            <th class="px-1.5 py-2 text-end whitespace-nowrap cursor-help focus:outline-none focus:ring-1 focus:ring-inset focus:ring-teal-600" tabindex="0" title="${esc(compactItemHeaders.price.full)}" aria-label="${esc(compactItemHeaders.price.full)}" data-hdr="price">${esc(compactItemHeaders.price.short)}</th>
            <th class="px-1.5 py-2 text-end whitespace-nowrap cursor-help focus:outline-none focus:ring-1 focus:ring-inset focus:ring-teal-600" tabindex="0" title="${esc(compactItemHeaders.disc.full)}" aria-label="${esc(compactItemHeaders.disc.full)}" data-hdr="disc">${esc(compactItemHeaders.disc.short)}</th>
            <th class="px-1.5 py-2 text-end whitespace-nowrap cursor-help focus:outline-none focus:ring-1 focus:ring-inset focus:ring-teal-600" tabindex="0" title="${esc(compactItemHeaders.tax.full)}" aria-label="${esc(compactItemHeaders.tax.full)}" data-hdr="tax">${esc(compactItemHeaders.tax.short)}</th>
            <th class="px-1.5 py-2 text-end whitespace-nowrap cursor-help focus:outline-none focus:ring-1 focus:ring-inset focus:ring-teal-600" tabindex="0" title="${esc(compactItemHeaders.total.full)}" aria-label="${esc(compactItemHeaders.total.full)}" data-hdr="total">${esc(compactItemHeaders.total.short)}</th>
            <th class="px-1.5 py-2 border-s border-border/70 text-end whitespace-nowrap">${esc(labels.debit)}</th>
            <th class="px-1.5 py-2 text-end whitespace-nowrap">${esc(labels.credit)}</th>
            <th class="px-1.5 py-2 text-end whitespace-nowrap">${esc(labels.receivableAfter)}</th>
            <th class="px-1.5 py-2 text-end whitespace-nowrap">${esc(labels.refundAfter)}</th>
          </tr>
        </thead>
        <tbody>
          ${bodyHtml}
        </tbody>
      </table>
    </div>`;
}

export function renderCustomerFlatStatementPrintHtml(
  statement: CustomerFlatStatementDto,
  customerDisplay: string,
  periodDisplay: string,
  opts: FlatStatementRenderOptions
): string {
  const { lang, labels, formatMoney, escapeHtml: esc } = opts;
  const dir = lang === "ar" ? "rtl" : "ltr";
  const tableHtml = renderCustomerFlatStatementTableHtml(statement, opts);

  return `
    <div dir="${dir}" style="font-family: 'Segoe UI', Tahoma, Arial, sans-serif; color: #1e293b; font-size: 10.5px;">
      <style>
        @media print { @page { size: A4 landscape; margin: 8mm; } }
        table { width: 100%; border-collapse: collapse; min-width: 0 !important; table-layout: fixed; font-size: 9px; }
        th, td { border: 1px solid #cbd5e1; padding: 3px 4px; vertical-align: top; }
        th { background: #f1f5f9; font-weight: 700; }
        tr[data-row-type="OpeningBalance"] td { background: #f1f5f9; font-weight: 700; }
        tr[data-row-type="DocumentTotal"] td { background: #f8fafc; font-weight: 700; border-top: 1px solid #94a3b8; border-bottom: 1.5px solid #94a3b8; }
        tr[data-row-type="ClosingBalance"] td { background: #ecfdf5; font-weight: 700; border-top: 2px solid #0f766e; }
        .line-clamp-2 { display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
        .text-end { text-align: end; }
        .text-start { text-align: start; }
      </style>
      <div style="display:flex; justify-content:space-between; align-items:flex-start; margin-bottom:8px; border-bottom:2px solid #0f766e; padding-bottom:6px;">
        <div>
          <h2 style="margin:0; font-size:15px; color:#0f766e;">${esc(labels.title)}</h2>
          <div style="margin-top:3px; font-size:10.5px;"><strong>${esc(labels.customerLabel)}:</strong> ${esc(customerDisplay)}</div>
          <div style="margin-top:2px; font-size:10.5px;"><strong>${esc(labels.periodLabel)}:</strong> ${esc(periodDisplay)}</div>
        </div>
        <div style="text-align:${dir === "rtl" ? "left" : "right"}; font-size:9.5px;">
          <div><strong>${esc(labels.openingBalance)} (${esc(labels.receivableAfter)}):</strong> ${esc(formatMoney(statement.openingReceivableBalance))}</div>
          <div><strong>${esc(labels.openingBalance)} (${esc(labels.refundAfter)}):</strong> ${esc(formatMoney(statement.openingRefundPayableBalance))}</div>
          <div><strong>${esc(labels.closingBalance)} (${esc(labels.receivableAfter)}):</strong> ${esc(formatMoney(statement.closingReceivableBalance))}</div>
          <div><strong>${esc(labels.closingBalance)} (${esc(labels.refundAfter)}):</strong> ${esc(formatMoney(statement.closingRefundPayableBalance))}</div>
        </div>
      </div>
      ${tableHtml}
    </div>`;
}

import { esc } from "./ui";
import { getLang, localizedName, t } from "../i18n/translations";
import { formatCurrencyPreview, getRuntimeSettings } from "../state/runtimeSettings";
import { formatInventoryQuantity } from "../utils/quantityFormat";

export interface PrintLineItem {
  code: string;
  nameAr: string;
  nameEn: string;
  unitAr?: string;
  unitEn?: string;
  batchNumber?: string | null;
  quantity: number;
  unitPrice: number;
  discountAmount?: number;
  netAmount: number;
  notes?: string | null;
}

export interface PrintFinancialSummary {
  goodsSubtotal: number;
  discountTotal: number;
  netGoodsTotal: number;
  expensesTotal?: number;
  taxRate?: number;
  taxAmount?: number;
  grandTotal: number;
  paidAmount?: number;
  remainingAmount?: number;
}

export interface DocumentPrintOptions {
  documentTypeTitleAr: string;
  documentTypeTitleEn: string;
  documentNumber: string;
  documentDate: string;
  status: string;
  warehouseNameAr?: string;
  warehouseNameEn?: string;
  repNameAr?: string;
  repNameEn?: string;
  counterpartyLabelAr?: string;
  counterpartyLabelEn?: string;
  counterpartyCode?: string;
  counterpartyNameAr?: string;
  counterpartyNameEn?: string;
  counterpartyTaxNumber?: string | null;
  counterpartyPhone?: string | null;
  counterpartyAddress?: string | null;
  paymentTypeLabel?: string;
  paymentReference?: string | null;
  notes?: string | null;
  lines: PrintLineItem[];
  summary?: PrintFinancialSummary;
  customMetadata?: { labelAr: string; labelEn: string; value: string }[];
}

export function renderDocumentPrintHtml(doc: DocumentPrintOptions): string {
  const runtime = getRuntimeSettings();
  const lang = getLang();
  const companyTitle = localizedName(runtime.companyNameAr, runtime.companyNameEn) || "Sales Management System";
  const docTitle = localizedName(doc.documentTypeTitleAr, doc.documentTypeTitleEn);
  const statusUpper = doc.status.toUpperCase();

  const logoHtml = runtime.logoBase64 && runtime.logoContentType
    ? `<img src="data:${esc(runtime.logoContentType)};base64,${runtime.logoBase64}" alt="" style="max-height: 60px; max-width: 140px; object-fit: contain;" />`
    : `<div style="font-size: 16pt; font-weight: bold; color: #0f766e;">${esc(companyTitle)}</div>`;

  const statusColor = statusUpper === "APPROVED" || statusUpper === "PAID"
    ? "#16a34a"
    : statusUpper === "DRAFT" || statusUpper === "PENDING"
    ? "#d97706"
    : "#dc2626";

  return `
    <div>
      <!-- Official Header -->
      <div class="doc-header">
        <div style="display: flex; align-items: center; gap: 14px;">
          ${logoHtml}
          <div>
            <h1 class="doc-title">${esc(docTitle)}</h1>
            <div style="font-size: 11pt; font-weight: bold; color: #334155; margin-top: 2px;"># ${esc(doc.documentNumber)}</div>
          </div>
        </div>

        <div style="text-align: end; font-size: 8.5pt; color: #64748b;">
          <div style="display: inline-block; padding: 3px 10px; border-radius: 9999px; border: 1.5px solid ${statusColor}; color: ${statusColor}; font-weight: bold; font-size: 9pt; margin-bottom: 6px;">
            ${esc(doc.status)}
          </div>
          <div><strong>${esc(companyTitle)}</strong></div>
          ${runtime.taxRegistrationNumber ? `<div>${esc(t("taxNumber"))}: ${esc(runtime.taxRegistrationNumber)}</div>` : ""}
          ${runtime.primaryPhone ? `<div>${esc(runtime.primaryPhone)}</div>` : ""}
          ${runtime.companyAddressAr || runtime.companyAddressEn ? `<div>${esc(localizedName(runtime.companyAddressAr ?? "", runtime.companyAddressEn ?? ""))}</div>` : ""}
        </div>
      </div>

      <!-- Metadata Two-Column Grid -->
      <div class="doc-meta-grid">
        <!-- Document Details -->
        <div class="meta-box">
          <div style="font-weight: bold; color: #0f766e; margin-bottom: 6px; font-size: 9.5pt; border-bottom: 1px solid #cbd5e1; padding-bottom: 3px;">
            ${lang === "ar" ? "بيانات المستند" : "Document Information"}
          </div>
          <div style="display: flex; justify-content: space-between; padding: 2px 0;">
            <span class="text-muted">${esc(t("docDate"))}:</span>
            <strong>${esc(doc.documentDate)}</strong>
          </div>
          ${doc.warehouseNameAr || doc.warehouseNameEn ? `
            <div style="display: flex; justify-content: space-between; padding: 2px 0;">
              <span class="text-muted">${esc(t("warehouse"))}:</span>
              <strong>${esc(localizedName(doc.warehouseNameAr ?? "", doc.warehouseNameEn ?? ""))}</strong>
            </div>
          ` : ""}
          ${doc.repNameAr || doc.repNameEn ? `
            <div style="display: flex; justify-content: space-between; padding: 2px 0;">
              <span class="text-muted">${esc(t("salesRep"))}:</span>
              <strong>${esc(localizedName(doc.repNameAr ?? "", doc.repNameEn ?? ""))}</strong>
            </div>
          ` : ""}
          ${doc.paymentTypeLabel ? `
            <div style="display: flex; justify-content: space-between; padding: 2px 0;">
              <span class="text-muted">${esc(t("paymentType"))}:</span>
              <strong>${esc(doc.paymentTypeLabel)}</strong>
            </div>
          ` : ""}
          ${doc.paymentReference ? `
            <div style="display: flex; justify-content: space-between; padding: 2px 0;">
              <span class="text-muted">${esc(t("paymentReference"))}:</span>
              <strong>${esc(doc.paymentReference)}</strong>
            </div>
          ` : ""}
          ${(doc.customMetadata ?? []).map(m => `
            <div style="display: flex; justify-content: space-between; padding: 2px 0;">
              <span class="text-muted">${esc(localizedName(m.labelAr, m.labelEn))}:</span>
              <strong>${esc(m.value)}</strong>
            </div>
          `).join("")}
        </div>

        <!-- Counterparty Details -->
        <div class="meta-box">
          <div style="font-weight: bold; color: #0f766e; margin-bottom: 6px; font-size: 9.5pt; border-bottom: 1px solid #cbd5e1; padding-bottom: 3px;">
            ${esc(localizedName(doc.counterpartyLabelAr ?? "الطرف الثاني", doc.counterpartyLabelEn ?? "Party Details"))}
          </div>
          ${doc.counterpartyNameAr || doc.counterpartyNameEn ? `
            <div style="display: flex; justify-content: space-between; padding: 2px 0;">
              <span class="text-muted">${esc(t("partyName"))}:</span>
              <strong>${esc(localizedName(doc.counterpartyNameAr ?? "", doc.counterpartyNameEn ?? ""))}</strong>
            </div>
          ` : ""}
          ${doc.counterpartyCode ? `
            <div style="display: flex; justify-content: space-between; padding: 2px 0;">
              <span class="text-muted">${esc(t("code"))}:</span>
              <strong>${esc(doc.counterpartyCode)}</strong>
            </div>
          ` : ""}
          ${doc.counterpartyTaxNumber ? `
            <div style="display: flex; justify-content: space-between; padding: 2px 0;">
              <span class="text-muted">${esc(t("taxNumber"))}:</span>
              <strong>${esc(doc.counterpartyTaxNumber)}</strong>
            </div>
          ` : ""}
          ${doc.counterpartyPhone ? `
            <div style="display: flex; justify-content: space-between; padding: 2px 0;">
              <span class="text-muted">${esc(t("phone"))}:</span>
              <strong>${esc(doc.counterpartyPhone)}</strong>
            </div>
          ` : ""}
          ${doc.counterpartyAddress ? `
            <div style="display: flex; justify-content: space-between; padding: 2px 0;">
              <span class="text-muted">${esc(t("address"))}:</span>
              <span style="font-size: 8.5pt;">${esc(doc.counterpartyAddress)}</span>
            </div>
          ` : ""}
        </div>
      </div>

      <!-- Line Items Table -->
      <table>
        <thead>
          <tr>
            <th style="width: 36px; text-align: center;">#</th>
            <th style="text-align: start;">${esc(t("product"))}</th>
            ${doc.lines.some(l => l.batchNumber) ? `<th style="width: 90px; text-align: center;">${esc(t("batchNumber"))}</th>` : ""}
            <th style="width: 80px; text-align: center;">${esc(t("quantity"))}</th>
            <th style="width: 95px; text-align: end;">${esc(t("salesUnitPrice"))}</th>
            ${doc.lines.some(l => (l.discountAmount ?? 0) > 0) ? `<th style="width: 85px; text-align: end;">${esc(t("discount"))}</th>` : ""}
            <th style="width: 105px; text-align: end;">${esc(t("total"))}</th>
          </tr>
        </thead>
        <tbody>
          ${doc.lines.map((l, i) => `
            <tr>
              <td style="text-align: center;">${i + 1}</td>
              <td>
                <div style="font-weight: 600;">${esc(l.code)} - ${esc(localizedName(l.nameAr, l.nameEn))}</div>
                ${l.notes ? `<div class="text-muted">${esc(l.notes)}</div>` : ""}
              </td>
              ${doc.lines.some(x => x.batchNumber) ? `<td style="text-align: center;">${esc(l.batchNumber ?? "-")}</td>` : ""}
              <td style="text-align: center; font-weight: 600;">${formatInventoryQuantity(l.quantity)} ${esc(localizedName(l.unitAr ?? "", l.unitEn ?? ""))}</td>
              <td style="text-align: end;">${esc(formatCurrencyPreview(l.unitPrice))}</td>
              ${doc.lines.some(x => (x.discountAmount ?? 0) > 0) ? `<td style="text-align: end; color: #b45309;">${esc(formatCurrencyPreview(l.discountAmount ?? 0))}</td>` : ""}
              <td style="text-align: end; font-weight: bold;">${esc(formatCurrencyPreview(l.netAmount))}</td>
            </tr>
          `).join("")}
        </tbody>
      </table>

      <!-- Financial Summary & Notes -->
      <div style="display: flex; justify-content: space-between; align-items: flex-start; gap: 20px; margin-top: 14px;">
        <div style="flex: 1; font-size: 8.5pt; color: #64748b;">
          ${doc.notes ? `
            <div style="border: 1px solid #e2e8f0; border-radius: 6px; padding: 10px; background-color: #f8fafc;">
              <strong>${esc(t("notes"))}:</strong>
              <div style="margin-top: 4px; white-space: pre-wrap; color: #334155;">${esc(doc.notes)}</div>
            </div>
          ` : ""}
        </div>

        ${doc.summary ? `
          <div class="summary-table">
            <div class="summary-row"><span>${esc(t("goodsSubtotal"))}:</span> <strong>${esc(formatCurrencyPreview(doc.summary.goodsSubtotal))}</strong></div>
            ${doc.summary.discountTotal > 0 ? `<div class="summary-row" style="color: #b45309;"><span>${esc(t("totalDiscount"))}:</span> <strong>-${esc(formatCurrencyPreview(doc.summary.discountTotal))}</strong></div>` : ""}
            <div class="summary-row"><span>${esc(t("netGoodsTotal"))}:</span> <strong>${esc(formatCurrencyPreview(doc.summary.netGoodsTotal))}</strong></div>
            ${(doc.summary.expensesTotal ?? 0) > 0 ? `<div class="summary-row"><span>${esc(t("sellingExpenses"))}:</span> <strong>${esc(formatCurrencyPreview(doc.summary.expensesTotal!))}</strong></div>` : ""}
            ${(doc.summary.taxAmount ?? 0) > 0 ? `<div class="summary-row"><span>${esc(t("tax"))} (${doc.summary.taxRate ?? 0}%):</span> <strong>${esc(formatCurrencyPreview(doc.summary.taxAmount!))}</strong></div>` : ""}
            <div class="grand-total-row"><span>${esc(t("grandTotal"))}:</span> <span>${esc(formatCurrencyPreview(doc.summary.grandTotal))}</span></div>
            ${doc.summary.paidAmount !== undefined ? `<div class="summary-row" style="color: #16a34a;"><span>${esc(t("paidAmount"))}:</span> <strong>${esc(formatCurrencyPreview(doc.summary.paidAmount))}</strong></div>` : ""}
            ${doc.summary.remainingAmount !== undefined ? `<div class="summary-row" style="color: #b45309;"><span>${esc(t("remainingAmount"))}:</span> <strong>${esc(formatCurrencyPreview(doc.summary.remainingAmount))}</strong></div>` : ""}
          </div>
        ` : ""}
      </div>

      <!-- Signature Authorization Block -->
      <div class="signature-block">
        <div>
          <div>${lang === "ar" ? "المُعد" : "Prepared By"}</div>
          <div class="signature-line">${lang === "ar" ? "التوقيع" : "Signature"}</div>
        </div>
        <div>
          <div>${lang === "ar" ? "المعتمد / المحاسب" : "Approved / Accountant"}</div>
          <div class="signature-line">${lang === "ar" ? "التوقيع والختم" : "Signature & Stamp"}</div>
        </div>
        <div>
          <div>${lang === "ar" ? "المستلم" : "Received By"}</div>
          <div class="signature-line">${lang === "ar" ? "الاسم والتوقيع" : "Name & Signature"}</div>
        </div>
      </div>
    </div>
  `;
}

export interface StatementPrintItemLine {
  productCode: string;
  productNameAr: string;
  productNameEn: string;
  unitNameAr: string;
  unitNameEn: string;
  quantity: number;
  unitPrice: number;
  lineTotal: number;
}

export interface StatementPrintLine {
  date: string;
  typeLabel: string;
  reference: string;
  debit: number;
  credit: number;
  balance: number;
  notes?: string | null;
  itemLines?: StatementPrintItemLine[] | null;
}

export interface StatementPrintOptions {
  partyTypeAr: string;
  partyTypeEn: string;
  partyName: string;
  partyCode: string;
  fromDate?: string;
  toDate?: string;
  openingBalance: number;
  totalDebits: number;
  totalCredits: number;
  totalReturns?: number;
  closingBalance: number;
  lines: StatementPrintLine[];
}

export function renderStatementPrintHtml(st: StatementPrintOptions): string {
  const runtime = getRuntimeSettings();
  const lang = getLang();
  const companyTitle = localizedName(runtime.companyNameAr, runtime.companyNameEn) || "Sales Management System";
  const docTitle = localizedName(st.partyTypeAr, st.partyTypeEn);

  const logoHtml = runtime.logoBase64 && runtime.logoContentType
    ? `<img src="data:${esc(runtime.logoContentType)};base64,${runtime.logoBase64}" alt="" style="max-height: 60px; max-width: 140px; object-fit: contain;" />`
    : `<div style="font-size: 16pt; font-weight: bold; color: #0f766e;">${esc(companyTitle)}</div>`;

  return `
    <div style="font-family: inherit; color: #0f172a; max-width: 800px; margin: 0 auto; padding: 10px;">
      <!-- Document Header -->
      <div style="display: flex; justify-content: space-between; align-items: center; border-bottom: 2px solid #0f766e; padding-bottom: 12px; margin-bottom: 16px;">
        <div style="display: flex; align-items: center; gap: 14px;">
          ${logoHtml}
          <div>
            <h1 style="font-size: 14pt; font-weight: bold; margin: 0; color: #0f172a;">${esc(companyTitle)}</h1>
            <p style="font-size: 8.5pt; color: #64748b; margin: 2px 0 0 0;">${lang === "ar" ? "كشف حساب معتمد" : "Official Account Statement"}</p>
          </div>
        </div>
        <div style="text-align: ${lang === "ar" ? "left" : "right"};">
          <h2 style="font-size: 13pt; font-weight: 700; color: #0f766e; margin: 0;">${esc(docTitle)}</h2>
          <div style="font-size: 8pt; color: #64748b; margin-top: 4px;">${lang === "ar" ? "تاريخ الطباعة" : "Print Date"}: ${new Date().toLocaleDateString(lang === "ar" ? "ar-EG" : "en-US")}</div>
        </div>
      </div>

      <!-- Party Info and Period Box -->
      <div style="display: flex; justify-content: space-between; gap: 16px; margin-bottom: 16px; background-color: #f8fafc; border: 1px solid #e2e8f0; border-radius: 6px; padding: 12px;">
        <div>
          <div style="font-size: 8pt; color: #64748b;">${lang === "ar" ? "الطرف المعني" : "Account Party"}</div>
          <div style="font-size: 10.5pt; font-weight: bold; margin-top: 2px;">${esc(st.partyName)} <span style="font-size: 8.5pt; font-weight: normal; color: #64748b;">(${esc(st.partyCode)})</span></div>
        </div>
        <div style="text-align: ${lang === "ar" ? "left" : "right"};">
          <div style="font-size: 8pt; color: #64748b;">${lang === "ar" ? "الفترة المالية" : "Statement Period"}</div>
          <div style="font-size: 9pt; font-weight: 600; margin-top: 2px;">${esc(st.fromDate || "-")} &rarr; ${esc(st.toDate || "-")}</div>
        </div>
      </div>

      <!-- KPI Summary Cards -->
      <div style="display: grid; grid-template-columns: repeat(5, 1fr); gap: 8px; margin-bottom: 16px;">
        <div style="border: 1px solid #e2e8f0; border-radius: 6px; padding: 8px 10px; background: #fff;">
          <div style="font-size: 7.5pt; color: #64748b;">${esc(t("openingBalance"))}</div>
          <div style="font-size: 9.5pt; font-weight: bold; margin-top: 2px;">${esc(formatCurrencyPreview(st.openingBalance))}</div>
        </div>
        <div style="border: 1px solid #e2e8f0; border-radius: 6px; padding: 8px 10px; background: #fff;">
          <div style="font-size: 7.5pt; color: #64748b;">${esc(t("totalDebits"))}</div>
          <div style="font-size: 9.5pt; font-weight: bold; margin-top: 2px;">${esc(formatCurrencyPreview(st.totalDebits))}</div>
        </div>
        <div style="border: 1px solid #e2e8f0; border-radius: 6px; padding: 8px 10px; background: #fff;">
          <div style="font-size: 7.5pt; color: #64748b;">${esc(t("totalCredits"))}</div>
          <div style="font-size: 9.5pt; font-weight: bold; margin-top: 2px;">${esc(formatCurrencyPreview(st.totalCredits))}</div>
        </div>
        <div style="border: 1px solid #e2e8f0; border-radius: 6px; padding: 8px 10px; background: #fff;">
          <div style="font-size: 7.5pt; color: #64748b;">${esc(t("totalReturns"))}</div>
          <div style="font-size: 9.5pt; font-weight: bold; margin-top: 2px;">${esc(formatCurrencyPreview(st.totalReturns ?? 0))}</div>
        </div>
        <div style="border: 1px solid #0f766e; border-radius: 6px; padding: 8px 10px; background: #f0fdfa;">
          <div style="font-size: 7.5pt; color: #0f766e; font-weight: 600;">${esc(t("closingBalance"))}</div>
          <div style="font-size: 10pt; font-weight: bold; color: #0f766e; margin-top: 2px;">${esc(formatCurrencyPreview(st.closingBalance))}</div>
        </div>
      </div>

      <!-- Transactions Table -->
      <table style="width: 100%; border-collapse: collapse; font-size: 8.5pt; margin-bottom: 16px;">
        <thead>
          <tr style="background-color: #f1f5f9; border-top: 1px solid #cbd5e1; border-bottom: 1px solid #cbd5e1;">
            <th style="padding: 6px 8px; text-align: start;">${esc(t("docDate"))}</th>
            <th style="padding: 6px 8px; text-align: start;">${esc(t("type"))}</th>
            <th style="padding: 6px 8px; text-align: start;">${esc(t("reference"))}</th>
            <th style="padding: 6px 8px; text-align: end;">${esc(t("debitCol"))}</th>
            <th style="padding: 6px 8px; text-align: end;">${esc(t("creditCol"))}</th>
            <th style="padding: 6px 8px; text-align: end;">${esc(t("runningBalance"))}</th>
            <th style="padding: 6px 8px; text-align: start;">${esc(t("notes"))}</th>
          </tr>
        </thead>
        <tbody>
          ${st.lines.length === 0
            ? `<tr><td colspan="7" style="padding: 16px; text-align: center; color: #94a3b8;">${esc(t("empty"))}</td></tr>`
            : st.lines.map((l, i) => {
              const docRow = `
              <tr style="border-bottom: 1px solid #e2e8f0; background-color: ${i % 2 === 0 ? "#ffffff" : "#f8fafc"};">
                <td style="padding: 6px 8px;">${esc(l.date)}</td>
                <td style="padding: 6px 8px;">${esc(l.typeLabel)}</td>
                <td style="padding: 6px 8px; font-family: monospace;">${esc(l.reference)}</td>
                <td style="padding: 6px 8px; text-align: end;">${l.debit > 0 ? esc(formatCurrencyPreview(l.debit)) : "-"}</td>
                <td style="padding: 6px 8px; text-align: end;">${l.credit > 0 ? esc(formatCurrencyPreview(l.credit)) : "-"}</td>
                <td style="padding: 6px 8px; text-align: end; font-weight: bold;">${esc(formatCurrencyPreview(l.balance))}</td>
                <td style="padding: 6px 8px; color: #64748b;">${esc(l.notes ?? "-")}</td>
              </tr>`;
              const items = l.itemLines ?? [];
              const subRows = items.map((il) => `
              <tr style="border-bottom: 1px dotted #e2e8f0; background-color: #f8fafc; font-size: 7.5pt; color: #334155;">
                <td style="padding: 3px 8px;"></td>
                <td style="padding: 3px 8px;">${lang === "ar" ? "صنف" : "Item"}</td>
                <td style="padding: 3px 8px; font-family: monospace;">${esc(l.reference)}</td>
                <td colspan="4" style="padding: 3px 8px;">
                  ${esc(il.productCode)} — ${esc(localizedName(il.productNameAr, il.productNameEn))}
                  &nbsp;|&nbsp;
                  ${lang === "ar" ? "الكمية" : "Qty"}: <strong>${esc(String(il.quantity))}</strong> ${esc(localizedName(il.unitNameAr, il.unitNameEn))}
                  &nbsp;|&nbsp;
                  ${lang === "ar" ? "السعر" : "Price"}: ${esc(formatCurrencyPreview(il.unitPrice))}
                  &nbsp;|&nbsp;
                  ${lang === "ar" ? "الإجمالي" : "Total"}: <strong>${esc(formatCurrencyPreview(il.lineTotal))}</strong>
                </td>
              </tr>`).join("");
              return docRow + subRows;
            }).join("")}
        </tbody>
      </table>

      <!-- Signatures -->
      <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 40px; margin-top: 24px; padding-top: 16px; border-top: 1px solid #e2e8f0; font-size: 8.5pt;">
        <div>
          <div>${lang === "ar" ? "المحاسب المالي" : "Financial Accountant"}</div>
          <div style="margin-top: 35px; border-top: 1px dashed #cbd5e1; padding-top: 4px; color: #94a3b8;">${lang === "ar" ? "التوقيع والختم" : "Signature & Stamp"}</div>
        </div>
        <div style="text-align: ${lang === "ar" ? "left" : "right"};">
          <div>${lang === "ar" ? "اعتماد الإدارة المالية" : "Financial Management Approval"}</div>
          <div style="margin-top: 35px; border-top: 1px dashed #cbd5e1; padding-top: 4px; color: #94a3b8;">${lang === "ar" ? "التوقيع" : "Signature"}</div>
        </div>
      </div>
    </div>
  `;
}

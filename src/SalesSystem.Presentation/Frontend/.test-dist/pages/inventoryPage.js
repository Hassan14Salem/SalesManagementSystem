import { bridge, formatApiError, toQueryString } from "../bridge/apiClient";
import { bindAllIntegerQuantityInputs, confirmDelete, createDataTable, esc, openModal, printHtml, showToast } from "../components/ui";
import { renderDocumentPrintHtml } from "../components/documentTemplates";
import { getLang, localizedName, t } from "../i18n/translations";
import { formatCurrencyPreview, getRuntimeSettings } from "../state/runtimeSettings";
import { syncHub } from "../state/syncHub";
import { formatInventoryQuantity } from "../utils/quantityFormat";
function docTypeLabel(type) {
    switch (type) {
        case 1:
            return t("goodsReceipt");
        case 2:
            return t("goodsIssue");
        case 3:
            return t("warehouseTransfer");
        case 4:
            return t("statusAdjustment");
    }
}
function docStatusBadge(status) {
    if (status === 1)
        return `<span class="inline-flex rounded-full bg-surface-muted px-2.5 py-0.5 text-xs font-medium text-ink-secondary">${esc(t("draft"))}</span>`;
    if (status === 2)
        return `<span class="inline-flex rounded-full bg-success-soft px-2.5 py-0.5 text-xs font-medium text-success">${esc(t("approved"))}</span>`;
    return `<span class="inline-flex rounded-full bg-danger-soft px-2.5 py-0.5 text-xs font-medium text-danger">${esc(t("cancelled"))}</span>`;
}
function stockStatusBadge(status) {
    if (status === 1)
        return `<span class="inline-flex rounded-full bg-success-soft px-2.5 py-0.5 text-xs font-medium text-success">${esc(t("available"))}</span>`;
    if (status === 2)
        return `<span class="inline-flex rounded-full bg-amber-50 px-2.5 py-0.5 text-xs font-medium text-amber-700">${esc(t("damaged"))}</span>`;
    return `<span class="inline-flex rounded-full bg-danger-soft px-2.5 py-0.5 text-xs font-medium text-danger">${esc(t("expired"))}</span>`;
}
export function renderInventoryPage(container) {
    let activeTab = "documents";
    container.innerHTML = `
    <div class="space-y-4">
      <div class="flex flex-wrap gap-2">
        <button type="button" data-itab="documents" class="btn-primary min-h-[36px] text-xs sm:text-sm">${esc(t("inventoryDocs"))}</button>
        <button type="button" data-itab="balances" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("stockBalances"))}</button>
        <button type="button" data-itab="ledger" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("stockLedger"))}</button>
        <button type="button" data-itab="expiry" class="btn-secondary min-h-[36px] text-xs sm:text-sm">${esc(t("expiryReport"))}</button>
      </div>
      <div data-itab-content></div>
    </div>
  `;
    const host = container.querySelector("[data-itab-content]");
    function updateTabs() {
        container.querySelectorAll("[data-itab]").forEach((btn) => {
            const selected = btn.dataset.itab === activeTab;
            btn.className = `${selected ? "btn-primary" : "btn-secondary"} min-h-[36px] text-xs sm:text-sm`;
        });
        if (activeTab === "documents")
            void renderDocumentsTab(host);
        else if (activeTab === "balances")
            void renderBalancesTab(host);
        else if (activeTab === "ledger")
            void renderLedgerTab(host);
        else
            void renderExpiryTab(host);
    }
    container.querySelectorAll("[data-itab]").forEach((btn) => {
        btn.addEventListener("click", () => {
            activeTab = btn.dataset.itab;
            updateTabs();
        });
    });
    updateTabs();
}
async function fetchLookupWarehouses() {
    try {
        const res = await bridge.get("api/v1/warehouses?pageSize=100&isActive=true");
        return res.items;
    }
    catch {
        return [];
    }
}
async function fetchLookupProducts() {
    try {
        const res = await bridge.get("api/v1/products?pageSize=100&isActive=true");
        return res.items;
    }
    catch {
        return [];
    }
}
async function renderDocumentsTab(host) {
    const warehouses = await fetchLookupWarehouses();
    const whOpts = warehouses.map((w) => `<option value="${w.id}">${esc(localizedName(w.nameAr, w.nameEn))}</option>`).join("");
    let filterType = "";
    let filterStatus = "";
    let filterWh = "";
    const table = createDataTable({
        container: host,
        extraFiltersHtml: `
      <select data-filter-type class="input-field w-auto min-w-[150px]">
        <option value="">${esc(t("allDocTypes"))}</option>
        <option value="1">${esc(t("goodsReceipt"))}</option>
        <option value="2">${esc(t("goodsIssue"))}</option>
        <option value="3">${esc(t("warehouseTransfer"))}</option>
        <option value="4">${esc(t("statusAdjustment"))}</option>
      </select>
      <select data-filter-status class="input-field w-auto min-w-[120px]">
        <option value="">${esc(t("allStatuses"))}</option>
        <option value="1">${esc(t("draft"))}</option>
        <option value="2">${esc(t("approved"))}</option>
        <option value="3">${esc(t("cancelled"))}</option>
      </select>
      <select data-filter-wh class="input-field w-auto min-w-[150px]">
        <option value="">${esc(t("warehouse"))}</option>
        ${whOpts}
      </select>
    `,
        bindExtraFilters: (toolbar, reload) => {
            toolbar.querySelector("[data-filter-type]")?.addEventListener("change", (e) => {
                filterType = e.currentTarget.value;
                reload();
            });
            toolbar.querySelector("[data-filter-status]")?.addEventListener("change", (e) => {
                filterStatus = e.currentTarget.value;
                reload();
            });
            toolbar.querySelector("[data-filter-wh]")?.addEventListener("change", (e) => {
                filterWh = e.currentTarget.value;
                reload();
            });
        },
        columns: [
            { key: "docNo", label: t("docNumber"), sortKey: "documentNumber", render: (r) => `<span class="font-mono text-xs font-semibold">${esc(r.documentNumber)}</span>` },
            { key: "type", label: t("docType"), render: (r) => esc(docTypeLabel(r.documentType)) },
            { key: "date", label: t("docDate"), sortKey: "documentDate", render: (r) => esc(r.documentDate) },
            {
                key: "wh",
                label: t("warehouse"),
                render: (r) => {
                    const src = localizedName(r.warehouseNameAr, r.warehouseNameEn);
                    if (!r.destinationWarehouseId)
                        return esc(src);
                    const dst = localizedName(r.destinationWarehouseNameAr ?? "", r.destinationWarehouseNameEn ?? "");
                    return `${esc(src)} → ${esc(dst)}`;
                }
            },
            { key: "val", label: t("totalValue"), render: (r) => esc(formatCurrencyPreview(r.totalValue)) },
            { key: "status", label: t("status"), render: (r) => docStatusBadge(r.status) },
            {
                key: "workflow",
                label: t("actions"),
                render: (r) => `
          <div class="inline-flex flex-wrap gap-1.5">
            <button type="button" data-doc-view="${r.id}" class="rounded-control border border-border px-2 py-1 text-xs hover:bg-surface-muted">${esc(t("view"))}</button>
            ${r.status === 1
                    ? `<button type="button" data-doc-edit="${r.id}" class="rounded-control border border-border px-2 py-1 text-xs hover:bg-surface-muted">${esc(t("edit"))}</button>
                   <button type="button" data-doc-approve="${r.id}" class="rounded-control border border-emerald-200 bg-success-soft px-2 py-1 text-xs font-medium text-success hover:bg-emerald-100">${esc(t("approve"))}</button>
                   <button type="button" data-doc-del="${r.id}" class="rounded-control border border-red-200 bg-danger-soft px-2 py-1 text-xs text-danger hover:bg-red-100">${esc(t("delete"))}</button>`
                    : ""}
            ${r.status === 2
                    ? `<button type="button" data-doc-cancel="${r.id}" class="rounded-control border border-red-200 bg-danger-soft px-2 py-1 text-xs text-danger hover:bg-red-100">${esc(t("cancelDoc"))}</button>`
                    : ""}
          </div>
        `
            }
        ],
        fetchPage: (p) => bridge.get(`api/v1/inventory/documents${toQueryString({
            pageNumber: p.pageNumber,
            pageSize: p.pageSize,
            search: p.search,
            sortBy: p.sortBy,
            sortDescending: p.sortDescending,
            documentType: filterType,
            status: filterStatus,
            warehouseId: filterWh
        })}`),
        onExportExcel: async (search) => {
            await bridge.exportFile(`api/v1/inventory/documents/export/excel${toQueryString({
                search,
                documentType: filterType,
                status: filterStatus,
                warehouseId: filterWh,
                lang: getLang()
            })}`);
            showToast(t("exportedSuccess"));
        },
        onExportPdf: async (search) => {
            await bridge.exportFile(`api/v1/inventory/documents/export/pdf${toQueryString({
                search,
                documentType: filterType,
                status: filterStatus,
                warehouseId: filterWh,
                lang: getLang()
            })}`);
            showToast(t("exportedSuccess"));
        },
        onAdd: () => void openDocumentFormModal(null, () => {
            table.reload();
            syncHub.publishMultiple(["inventory:changed", "dashboard:changed"]);
        })
    });
    // Hide redundant empty Status filter added by generic createDataTable toolbar
    host.querySelector("[data-active-filter]")?.classList.add("hidden");
    host.addEventListener("click", async (ev) => {
        const target = ev.target;
        const viewId = target.closest("[data-doc-view]")?.dataset.docView;
        const editId = target.closest("[data-doc-edit]")?.dataset.docEdit;
        const approveId = target.closest("[data-doc-approve]")?.dataset.docApprove;
        const delId = target.closest("[data-doc-del]")?.dataset.docDel;
        const cancelId = target.closest("[data-doc-cancel]")?.dataset.docCancel;
        if (viewId) {
            try {
                const detail = await bridge.get(`api/v1/inventory/documents/${viewId}`);
                openDocumentDetailModal(detail);
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        }
        else if (editId) {
            try {
                const detail = await bridge.get(`api/v1/inventory/documents/${editId}`);
                await openDocumentFormModal(detail, () => {
                    table.reload();
                    syncHub.publishMultiple(["inventory:changed", "dashboard:changed"]);
                });
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        }
        else if (approveId) {
            try {
                const detail = await bridge.get(`api/v1/inventory/documents/${approveId}`);
                await bridge.post(`api/v1/inventory/documents/${approveId}/approve`, { rowVersion: detail.rowVersion });
                showToast(t("approvedSuccess"));
                table.reload();
                syncHub.publishMultiple(["inventory:changed", "dashboard:changed"]);
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        }
        else if (delId) {
            confirmDelete(async () => {
                await bridge.delete(`api/v1/inventory/documents/${delId}`);
                showToast(t("deletedSuccess"));
                table.reload();
                syncHub.publishMultiple(["inventory:changed", "dashboard:changed"]);
            });
        }
        else if (cancelId) {
            try {
                const detail = await bridge.get(`api/v1/inventory/documents/${cancelId}`);
                openCancelDocumentModal(detail, () => {
                    table.reload();
                    syncHub.publishMultiple(["inventory:changed", "dashboard:changed"]);
                });
            }
            catch (err) {
                showToast(formatApiError(err), "error");
            }
        }
    });
    syncHub.subscribe("inventory:changed", () => {
        table.reload();
    });
}
function openDocumentDetailModal(doc) {
    const src = localizedName(doc.warehouseNameAr, doc.warehouseNameEn);
    const dst = doc.destinationWarehouseId
        ? ` → ${localizedName(doc.destinationWarehouseNameAr ?? "", doc.destinationWarehouseNameEn ?? "")}`
        : "";
    openModal({
        title: `${docTypeLabel(doc.documentType)} — ${doc.documentNumber}`,
        maxWidthClass: "max-w-4xl",
        bodyHtml: `
      <div class="space-y-4 text-sm">
        <div class="grid grid-cols-2 md:grid-cols-4 gap-3 p-3 rounded-control bg-surface-muted/50 border border-border">
          <div><div class="text-xs text-ink-muted">${esc(t("docDate"))}</div><div class="font-medium">${esc(doc.documentDate)}</div></div>
          <div><div class="text-xs text-ink-muted">${esc(t("warehouse"))}</div><div class="font-medium">${esc(src + dst)}</div></div>
          <div><div class="text-xs text-ink-muted">${esc(t("status"))}</div><div>${docStatusBadge(doc.status)}</div></div>
          <div><div class="text-xs text-ink-muted">${esc(t("totalValue"))}</div><div class="font-semibold">${esc(formatCurrencyPreview(doc.lines.reduce((s, l) => s + l.lineTotal, 0)))}</div></div>
        </div>
        ${doc.reason ? `<div><span class="text-xs text-ink-muted">${esc(t("reason"))}:</span> ${esc(doc.reason)}</div>` : ""}
        ${doc.cancellationReason ? `<div class="rounded-control bg-danger-soft px-3 py-2 text-xs text-danger">${esc(t("cancellationReason"))}: ${esc(doc.cancellationReason)}</div>` : ""}
        <div class="overflow-x-auto border border-border rounded-control">
          <table class="w-full text-start border-collapse text-xs">
            <thead>
              <tr class="border-b border-border bg-surface-muted/60 text-ink-secondary">
                <th class="px-3 py-2 text-start">${esc(t("product"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("batch"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("unit"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("quantity"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("stockStatus"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("unitCost"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("totalValue"))}</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-border">
              ${doc.lines
            .map((l) => `
                  <tr>
                    <td class="px-3 py-2">${esc(l.productCode)} - ${esc(localizedName(l.productNameAr, l.productNameEn))}</td>
                    <td class="px-3 py-2">${esc(l.batchNumber ?? "—")}</td>
                    <td class="px-3 py-2">${esc(localizedName(l.unitNameAr, l.unitNameEn))}</td>
                    <td class="px-3 py-2">${formatInventoryQuantity(l.quantity)} (${formatInventoryQuantity(l.baseQuantity)})</td>
                    <td class="px-3 py-2">${stockStatusBadge(l.stockStatus)}${l.targetStockStatus ? ` → ${stockStatusBadge(l.targetStockStatus)}` : ""}</td>
                    <td class="px-3 py-2">${esc(formatCurrencyPreview(l.unitCost))}</td>
                    <td class="px-3 py-2 font-medium">${esc(formatCurrencyPreview(l.lineTotal))}</td>
                  </tr>`)
            .join("")}
            </tbody>
          </table>
        </div>

        <div class="flex items-center justify-between gap-2 pt-2 border-t border-border">
          <button type="button" data-inv-print class="btn-secondary btn-sm">🖨️ ${esc(t("printDocument"))}</button>
          <div class="text-xs text-ink-muted"># ${esc(doc.documentNumber)}</div>
        </div>
      </div>
    `,
        onMount: (el) => {
            el.querySelector("[data-inv-print]")?.addEventListener("click", () => {
                const docTotal = doc.lines.reduce((s, l) => s + l.lineTotal, 0);
                const printContent = renderDocumentPrintHtml({
                    documentTypeTitleAr: docTypeLabel(doc.documentType),
                    documentTypeTitleEn: docTypeLabel(doc.documentType),
                    documentNumber: doc.documentNumber,
                    documentDate: doc.documentDate,
                    status: doc.status === 2 ? t("approved") : doc.status === 3 ? t("cancelled") : t("draft"),
                    warehouseNameAr: doc.warehouseNameAr,
                    warehouseNameEn: doc.warehouseNameEn,
                    counterpartyLabelAr: doc.destinationWarehouseNameAr ? "المستودع المحول إليه" : "بيانات المستند",
                    counterpartyLabelEn: doc.destinationWarehouseNameEn ? "Destination Warehouse" : "Document Details",
                    counterpartyNameAr: doc.destinationWarehouseNameAr ?? undefined,
                    counterpartyNameEn: doc.destinationWarehouseNameEn ?? undefined,
                    notes: doc.reason,
                    lines: doc.lines.map((l) => ({
                        code: l.productCode,
                        nameAr: l.productNameAr,
                        nameEn: l.productNameEn,
                        unitAr: l.unitNameAr,
                        unitEn: l.unitNameEn,
                        batchNumber: l.batchNumber,
                        quantity: l.quantity,
                        unitPrice: l.unitCost,
                        discountAmount: 0,
                        netAmount: l.lineTotal
                    })),
                    summary: {
                        goodsSubtotal: docTotal,
                        discountTotal: 0,
                        netGoodsTotal: docTotal,
                        grandTotal: docTotal
                    }
                });
                printHtml(printContent, `${doc.documentNumber} - Inventory Document`);
            });
        }
    });
}
function openCancelDocumentModal(doc, onDone) {
    openModal({
        title: `${t("cancelDoc")} — ${doc.documentNumber}`,
        maxWidthClass: "max-w-md",
        bodyHtml: `
      <form data-cancel-form class="space-y-4">
        <div>
          <label class="label-text">${esc(t("cancellationReason"))} *</label>
          <textarea name="reason" rows="3" class="input-field" required></textarea>
        </div>
        <div class="flex justify-end gap-2">
          <button type="button" data-close class="btn-secondary">${esc(t("cancel"))}</button>
          <button type="submit" class="btn-danger">${esc(t("cancelDoc"))}</button>
        </div>
      </form>
    `,
        onMount: (el, close) => {
            el.querySelector("[data-close]")?.addEventListener("click", close);
            el.querySelector("[data-cancel-form]")?.addEventListener("submit", async (e) => {
                e.preventDefault();
                const reason = el.querySelector('[name="reason"]').value.trim();
                try {
                    await bridge.post(`api/v1/inventory/documents/${doc.id}/cancel`, {
                        rowVersion: doc.rowVersion,
                        reason
                    });
                    showToast(t("cancelledSuccess"));
                    close();
                    onDone();
                }
                catch (err) {
                    showToast(formatApiError(err), "error");
                }
            });
        }
    });
}
async function openDocumentFormModal(existing, onSaved) {
    const [warehouses, products] = await Promise.all([fetchLookupWarehouses(), fetchLookupProducts()]);
    if (warehouses.length === 0 || products.length === 0) {
        showToast(t("empty"), "error");
        return;
    }
    let docType = existing?.documentType ?? 1;
    let docDate = existing?.documentDate ?? new Date().toISOString().slice(0, 10);
    let warehouseId = existing?.warehouseId ?? warehouses[0].id;
    let destinationWarehouseId = existing?.destinationWarehouseId ?? (warehouses[1]?.id ?? warehouses[0].id);
    let reason = existing?.reason ?? "";
    let notes = existing?.notes ?? "";
    const productDetailCache = new Map();
    const batchCache = new Map();
    async function ensureProductMeta(pid) {
        if (!productDetailCache.has(pid)) {
            productDetailCache.set(pid, await bridge.get(`api/v1/products/${pid}`));
        }
        if (!batchCache.has(pid)) {
            const b = await bridge.get(`api/v1/product-batches?productId=${pid}&pageSize=100&isActive=true`);
            batchCache.set(pid, b.items);
        }
    }
    const lines = existing
        ? existing.lines.map((l) => ({
            productId: l.productId,
            productBatchId: l.productBatchId ?? null,
            unitId: l.unitId,
            quantity: l.quantity,
            unitCost: l.unitCost,
            stockStatus: l.stockStatus,
            targetStockStatus: l.targetStockStatus ?? 2,
            reason: l.reason ?? ""
        }))
        : [
            {
                productId: products[0].id,
                productBatchId: null,
                unitId: products[0].baseUnitId,
                quantity: 1,
                unitCost: 0,
                stockStatus: 1,
                targetStockStatus: 2,
                reason: ""
            }
        ];
    await Promise.all(lines.map((l) => ensureProductMeta(l.productId)));
    openModal({
        title: existing ? `${t("edit")} — ${existing.documentNumber}` : t("addNew"),
        maxWidthClass: "max-w-4xl",
        bodyHtml: `<div data-doc-form-host></div>`,
        onMount: (el, close) => {
            const formHost = el.querySelector("[data-doc-form-host]");
            function syncHeader() {
                const dtEl = formHost.querySelector('[name="docType"]');
                if (dtEl)
                    docType = Number(dtEl.value);
                docDate = formHost.querySelector('[name="docDate"]')?.value ?? docDate;
                warehouseId = Number(formHost.querySelector('[name="warehouseId"]')?.value ?? warehouseId);
                destinationWarehouseId = Number(formHost.querySelector('[name="destinationWarehouseId"]')?.value ?? destinationWarehouseId);
                reason = formHost.querySelector('[name="reason"]')?.value ?? reason;
                notes = formHost.querySelector('[name="notes"]')?.value ?? notes;
            }
            function renderForm() {
                const isTransfer = docType === 3;
                const isStatusAdj = docType === 4;
                const showCost = docType === 1;
                formHost.innerHTML = `
          <form data-inv-form class="space-y-4">
            <div class="grid grid-cols-1 md:grid-cols-3 gap-3">
              <div>
                <label class="label-text">${esc(t("docType"))}</label>
                <select name="docType" class="input-field" ${existing ? "disabled" : ""}>
                  <option value="1" ${docType === 1 ? "selected" : ""}>${esc(t("goodsReceipt"))}</option>
                  <option value="2" ${docType === 2 ? "selected" : ""}>${esc(t("goodsIssue"))}</option>
                  <option value="3" ${docType === 3 ? "selected" : ""}>${esc(t("warehouseTransfer"))}</option>
                  <option value="4" ${docType === 4 ? "selected" : ""}>${esc(t("statusAdjustment"))}</option>
                </select>
              </div>
              <div>
                <label class="label-text">${esc(t("docDate"))}</label>
                <input name="docDate" type="date" value="${esc(docDate)}" class="input-field" required />
              </div>
              <div>
                <label class="label-text">${esc(isTransfer ? t("sourceWarehouse") : t("warehouse"))}</label>
                <select name="warehouseId" class="input-field">
                  ${warehouses
                    .map((w) => `<option value="${w.id}" ${warehouseId === w.id ? "selected" : ""}>${esc(localizedName(w.nameAr, w.nameEn))}</option>`)
                    .join("")}
                </select>
              </div>
              ${isTransfer
                    ? `
                <div>
                  <label class="label-text">${esc(t("destinationWarehouse"))}</label>
                  <select name="destinationWarehouseId" class="input-field">
                    ${warehouses
                        .map((w) => `<option value="${w.id}" ${destinationWarehouseId === w.id ? "selected" : ""}>${esc(localizedName(w.nameAr, w.nameEn))}</option>`)
                        .join("")}
                  </select>
                </div>`
                    : ""}
              <div>
                <label class="label-text">${esc(t("reason"))}</label>
                <input name="reason" value="${esc(reason)}" class="input-field" />
              </div>
              <div>
                <label class="label-text">${esc(t("notes"))}</label>
                <input name="notes" value="${esc(notes)}" class="input-field" />
              </div>
            </div>

            <div class="space-y-2">
              <div class="flex items-center justify-between">
                <span class="text-sm font-semibold text-ink">${esc(t("lines"))}</span>
                <button type="button" data-add-line class="btn-secondary min-h-[32px] px-3 text-xs">+ ${esc(t("addLine"))}</button>
              </div>
              <div class="space-y-2 max-h-[42vh] overflow-y-auto pe-1">
                ${lines
                    .map((line, idx) => {
                    const detail = productDetailCache.get(line.productId);
                    const batches = batchCache.get(line.productId) ?? [];
                    const unitOptions = detail
                        ? [
                            { id: detail.baseUnitId, name: localizedName(detail.baseUnitNameAr, detail.baseUnitNameEn) },
                            ...detail.additionalUnits.map((u) => ({
                                id: u.unitId,
                                name: `${localizedName(u.unitNameAr, u.unitNameEn)} (×${u.conversionFactor})`
                            }))
                        ]
                        : [];
                    return `
                    <div class="grid grid-cols-12 gap-2 items-end rounded-control border border-border p-2.5 bg-surface-muted/30" data-line-idx="${idx}">
                      <div class="col-span-12 md:col-span-3">
                        <label class="text-[11px] text-ink-muted">${esc(t("product"))}</label>
                        <select data-l-prod="${idx}" class="input-field min-h-[34px] text-xs">
                          ${products
                        .map((p) => `<option value="${p.id}" ${line.productId === p.id ? "selected" : ""}>${esc(p.code)} - ${esc(localizedName(p.nameAr, p.nameEn))}</option>`)
                        .join("")}
                        </select>
                      </div>
                      <div class="col-span-6 md:col-span-2">
                        <label class="text-[11px] text-ink-muted">${esc(t("batch"))}</label>
                        <select data-l-batch="${idx}" class="input-field min-h-[34px] text-xs">
                          <option value="">—</option>
                          ${batches
                        .map((b) => `<option value="${b.id}" ${line.productBatchId === b.id ? "selected" : ""}>${esc(b.batchNumber)}</option>`)
                        .join("")}
                        </select>
                      </div>
                      <div class="col-span-6 md:col-span-2">
                        <label class="text-[11px] text-ink-muted">${esc(t("unit"))}</label>
                        <select data-l-unit="${idx}" class="input-field min-h-[34px] text-xs">
                          ${unitOptions
                        .map((u) => `<option value="${u.id}" ${line.unitId === u.id ? "selected" : ""}>${esc(u.name)}</option>`)
                        .join("")}
                        </select>
                      </div>
                      <div class="col-span-4 md:col-span-1">
                        <label class="text-[11px] text-ink-muted">${esc(t("quantity"))}</label>
                        <input data-l-qty="${idx}" data-qty type="number" min="1" step="1" inputmode="numeric" pattern="[0-9]*" value="${Math.floor(line.quantity) || 1}" class="input-field min-h-[34px] text-xs" />
                      </div>
                      ${showCost
                        ? `<div class="col-span-4 md:col-span-2">
                              <label class="text-[11px] text-ink-muted">${esc(t("unitCost"))}</label>
                              <input data-l-cost="${idx}" type="number" min="0" step="0.01" value="${line.unitCost}" class="input-field min-h-[34px] text-xs" />
                            </div>`
                        : ""}
                      <div class="col-span-4 md:col-span-1">
                        <label class="text-[11px] text-ink-muted">${esc(t("stockStatus"))}</label>
                        <select data-l-status="${idx}" class="input-field min-h-[34px] text-xs">
                          <option value="1" ${line.stockStatus === 1 ? "selected" : ""}>${esc(t("available"))}</option>
                          <option value="2" ${line.stockStatus === 2 ? "selected" : ""}>${esc(t("damaged"))}</option>
                          <option value="3" ${line.stockStatus === 3 ? "selected" : ""}>${esc(t("expired"))}</option>
                        </select>
                      </div>
                      ${isStatusAdj
                        ? `<div class="col-span-4 md:col-span-2">
                              <label class="text-[11px] text-ink-muted">${esc(t("targetStatus"))}</label>
                              <select data-l-tstatus="${idx}" class="input-field min-h-[34px] text-xs">
                                <option value="1" ${line.targetStockStatus === 1 ? "selected" : ""}>${esc(t("available"))}</option>
                                <option value="2" ${line.targetStockStatus === 2 ? "selected" : ""}>${esc(t("damaged"))}</option>
                                <option value="3" ${line.targetStockStatus === 3 ? "selected" : ""}>${esc(t("expired"))}</option>
                              </select>
                            </div>`
                        : ""}
                      <div class="col-span-2 md:col-span-1 flex justify-end">
                        <button type="button" data-l-rem="${idx}" class="btn-danger min-h-[34px] px-2 text-xs" ${lines.length <= 1 ? "disabled" : ""}>✕</button>
                      </div>
                    </div>`;
                })
                    .join("")}
              </div>
            </div>

            <div class="flex justify-end gap-2 pt-2">
              <button type="button" data-close class="btn-secondary">${esc(t("cancel"))}</button>
              <button type="submit" class="btn-primary">${esc(t("save"))}</button>
            </div>
          </form>
        `;
                formHost.querySelector('[name="docType"]')?.addEventListener("change", () => {
                    syncHeader();
                    renderForm();
                });
                formHost.querySelector("[data-close]")?.addEventListener("click", close);
                formHost.querySelector("[data-add-line]")?.addEventListener("click", async () => {
                    syncHeader();
                    const pid = products[0].id;
                    await ensureProductMeta(pid);
                    lines.push({
                        productId: pid,
                        productBatchId: null,
                        unitId: products[0].baseUnitId,
                        quantity: 1,
                        unitCost: 0,
                        stockStatus: 1,
                        targetStockStatus: 2,
                        reason: ""
                    });
                    renderForm();
                });
                formHost.querySelectorAll("[data-l-prod]").forEach((sel) => {
                    sel.addEventListener("change", async () => {
                        syncHeader();
                        const idx = Number(sel.dataset.lProd);
                        const pid = Number(sel.value);
                        await ensureProductMeta(pid);
                        const prod = products.find((p) => p.id === pid);
                        lines[idx].productId = pid;
                        lines[idx].productBatchId = null;
                        lines[idx].unitId = prod.baseUnitId;
                        renderForm();
                    });
                });
                formHost.querySelectorAll("[data-l-batch]").forEach((sel) => {
                    sel.addEventListener("change", () => {
                        lines[Number(sel.dataset.lBatch)].productBatchId = sel.value ? Number(sel.value) : null;
                    });
                });
                formHost.querySelectorAll("[data-l-unit]").forEach((sel) => {
                    sel.addEventListener("change", () => {
                        lines[Number(sel.dataset.lUnit)].unitId = Number(sel.value);
                    });
                });
                formHost.querySelectorAll("[data-l-qty]").forEach((inp) => {
                    const syncQty = () => {
                        const raw = Math.floor(Number(inp.value) || 0);
                        const val = Math.max(1, raw);
                        inp.value = String(val);
                        lines[Number(inp.dataset.lQty)].quantity = val;
                    };
                    inp.addEventListener("input", () => {
                        const val = Math.floor(Number(inp.value) || 0);
                        if (val > 0) {
                            lines[Number(inp.dataset.lQty)].quantity = val;
                        }
                    });
                    inp.addEventListener("change", syncQty);
                });
                formHost.querySelectorAll("[data-l-cost]").forEach((inp) => {
                    inp.addEventListener("change", () => {
                        lines[Number(inp.dataset.lCost)].unitCost = Number(inp.value);
                    });
                });
                formHost.querySelectorAll("[data-l-status]").forEach((sel) => {
                    sel.addEventListener("change", () => {
                        lines[Number(sel.dataset.lStatus)].stockStatus = Number(sel.value);
                    });
                });
                formHost.querySelectorAll("[data-l-tstatus]").forEach((sel) => {
                    sel.addEventListener("change", () => {
                        lines[Number(sel.dataset.lTstatus)].targetStockStatus = Number(sel.value);
                    });
                });
                formHost.querySelectorAll("[data-l-rem]").forEach((btn) => {
                    btn.addEventListener("click", () => {
                        syncHeader();
                        lines.splice(Number(btn.dataset.lRem), 1);
                        renderForm();
                    });
                });
                bindAllIntegerQuantityInputs(formHost);
                formHost.querySelector("[data-inv-form]")?.addEventListener("submit", async (e) => {
                    e.preventDefault();
                    syncHeader();
                    for (const l of lines) {
                        if (l.quantity <= 0 || l.quantity !== Math.floor(l.quantity)) {
                            showToast(t("quantityMustBePositiveInteger") || "الكمية يجب أن تكون عدداً صحيحاً موجباً", "error");
                            return;
                        }
                    }
                    const payloadLines = lines.map((l) => ({
                        productId: l.productId,
                        productBatchId: l.productBatchId,
                        unitId: l.unitId,
                        quantity: l.quantity,
                        unitCost: l.unitCost,
                        stockStatus: l.stockStatus,
                        targetStockStatus: docType === 4 ? l.targetStockStatus : null,
                        reason: l.reason || null,
                        notes: null
                    }));
                    try {
                        if (existing) {
                            await bridge.put(`api/v1/inventory/documents/${existing.id}`, {
                                documentDate: docDate,
                                warehouseId,
                                destinationWarehouseId: docType === 3 ? destinationWarehouseId : null,
                                reason: reason || null,
                                notes: notes || null,
                                rowVersion: existing.rowVersion,
                                lines: payloadLines
                            });
                        }
                        else {
                            await bridge.post("api/v1/inventory/documents", {
                                documentType: docType,
                                documentNumber: null,
                                documentDate: docDate,
                                warehouseId,
                                destinationWarehouseId: docType === 3 ? destinationWarehouseId : null,
                                reason: reason || null,
                                notes: notes || null,
                                lines: payloadLines
                            });
                        }
                        showToast(t("savedSuccess"));
                        close();
                        onSaved();
                    }
                    catch (err) {
                        showToast(formatApiError(err), "error");
                    }
                });
            }
            renderForm();
        }
    });
}
async function renderBalancesTab(host) {
    const warehouses = await fetchLookupWarehouses();
    const whOpts = warehouses.map((w) => `<option value="${w.id}">${esc(localizedName(w.nameAr, w.nameEn))}</option>`).join("");
    let filterWh = "";
    let filterStatus = "";
    let availableOnly = false;
    const table = createDataTable({
        container: host,
        extraFiltersHtml: `
      <select data-b-wh class="input-field w-auto min-w-[150px]">
        <option value="">${esc(t("warehouse"))}</option>
        ${whOpts}
      </select>
      <select data-b-status class="input-field w-auto min-w-[130px]">
        <option value="">${esc(t("stockStatus"))}</option>
        <option value="1">${esc(t("available"))}</option>
        <option value="2">${esc(t("damaged"))}</option>
        <option value="3">${esc(t("expired"))}</option>
      </select>
      <label class="inline-flex items-center gap-2 text-xs text-ink px-2">
        <input type="checkbox" data-b-avail class="h-4 w-4 accent-teal-700" />
        ${esc(t("availableForSaleOnly"))}
      </label>
    `,
        bindExtraFilters: (toolbar, reload) => {
            toolbar.querySelector("[data-b-wh]")?.addEventListener("change", (e) => {
                filterWh = e.currentTarget.value;
                reload();
            });
            toolbar.querySelector("[data-b-status]")?.addEventListener("change", (e) => {
                filterStatus = e.currentTarget.value;
                reload();
            });
            toolbar.querySelector("[data-b-avail]")?.addEventListener("change", (e) => {
                availableOnly = e.currentTarget.checked;
                reload();
            });
        },
        columns: [
            { key: "wh", label: t("warehouse"), render: (r) => esc(localizedName(r.warehouseNameAr, r.warehouseNameEn)) },
            { key: "prod", label: t("product"), render: (r) => `${esc(r.productCode)} - ${esc(localizedName(r.productNameAr, r.productNameEn))}` },
            { key: "batch", label: t("batch"), render: (r) => (r.batchNumber ? `${esc(r.batchNumber)} (${esc(r.expirationDate ?? "")})` : "—") },
            { key: "status", label: t("stockStatus"), render: (r) => stockStatusBadge(r.stockStatus) },
            {
                key: "qty",
                label: t("quantity"),
                sortKey: "quantity",
                render: (r) => `
          <span class="font-semibold">${formatInventoryQuantity(r.quantityOnHand)}</span>
          <span class="text-xs text-ink-muted">${esc(localizedName(r.baseUnitNameAr, r.baseUnitNameEn))}</span>
          ${r.isLowStock ? `<span class="ms-1 rounded-full bg-danger-soft px-2 py-0.5 text-[10px] font-medium text-danger">${esc(t("lowStock"))}</span>` : ""}
        `
            },
            { key: "avg", label: t("avgCost"), render: (r) => esc(formatCurrencyPreview(r.averageCost)) },
            { key: "val", label: t("totalValue"), render: (r) => esc(formatCurrencyPreview(r.totalValue)) }
        ],
        fetchPage: (p) => bridge.get(`api/v1/inventory/balances${toQueryString({
            pageNumber: p.pageNumber,
            pageSize: p.pageSize,
            search: p.search,
            sortBy: p.sortBy,
            sortDescending: p.sortDescending,
            warehouseId: filterWh,
            stockStatus: filterStatus,
            availableForSaleOnly: availableOnly ? "true" : undefined
        })}`),
        onExportExcel: async (search) => {
            await bridge.exportFile(`api/v1/inventory/balances/export/excel${toQueryString({
                search,
                warehouseId: filterWh,
                stockStatus: filterStatus,
                availableForSaleOnly: availableOnly ? "true" : undefined,
                lang: getLang()
            })}`);
            showToast(t("exportedSuccess"));
        },
        onExportPdf: async (search) => {
            await bridge.exportFile(`api/v1/inventory/balances/export/pdf${toQueryString({
                search,
                warehouseId: filterWh,
                stockStatus: filterStatus,
                availableForSaleOnly: availableOnly ? "true" : undefined,
                lang: getLang()
            })}`);
            showToast(t("exportedSuccess"));
        }
    });
    host.querySelector("[data-active-filter]")?.classList.add("hidden");
    syncHub.subscribe("inventory:changed", () => {
        table.reload();
    });
}
async function renderLedgerTab(host) {
    const warehouses = await fetchLookupWarehouses();
    const runtime = getRuntimeSettings();
    const whOpts = warehouses.map((w) => `<option value="${w.id}">${esc(localizedName(w.nameAr, w.nameEn))}</option>`).join("");
    let filterWh = "";
    let fromDate = runtime.financialYearStartDate;
    let toDate = runtime.financialYearEndDate;
    createDataTable({
        container: host,
        extraFiltersHtml: `
      <select data-l-wh class="input-field w-auto min-w-[140px]">
        <option value="">${esc(t("warehouse"))}</option>
        ${whOpts}
      </select>
      <input type="date" data-l-from value="${esc(fromDate)}" class="input-field w-auto" title="${esc(t("fromDate"))}" />
      <input type="date" data-l-to value="${esc(toDate)}" class="input-field w-auto" title="${esc(t("toDate"))}" />
    `,
        bindExtraFilters: (toolbar, reload) => {
            toolbar.querySelector("[data-l-wh]")?.addEventListener("change", (e) => {
                filterWh = e.currentTarget.value;
                reload();
            });
            toolbar.querySelector("[data-l-from]")?.addEventListener("change", (e) => {
                fromDate = e.currentTarget.value;
                reload();
            });
            toolbar.querySelector("[data-l-to]")?.addEventListener("change", (e) => {
                toDate = e.currentTarget.value;
                reload();
            });
        },
        columns: [
            { key: "ref", label: t("reference"), render: (r) => `<span class="font-mono text-xs">${esc(r.referenceNumber)}</span> ${r.isReversal ? `<span class="rounded bg-danger-soft px-1.5 py-0.5 text-[10px] text-danger">${esc(t("reversal"))}</span>` : ""}` },
            { key: "wh", label: t("warehouse"), render: (r) => esc(localizedName(r.warehouseNameAr, r.warehouseNameEn)) },
            { key: "prod", label: t("product"), render: (r) => `${esc(r.productCode)} - ${esc(localizedName(r.productNameAr, r.productNameEn))}` },
            { key: "status", label: t("stockStatus"), render: (r) => stockStatusBadge(r.stockStatus) },
            {
                key: "dir",
                label: t("direction"),
                render: (r) => r.direction === 1
                    ? `<span class="text-success font-medium">+${formatInventoryQuantity(r.baseQuantity)} (${esc(t("inbound"))})</span>`
                    : `<span class="text-danger font-medium">-${formatInventoryQuantity(r.baseQuantity)} (${esc(t("outbound"))})</span>`
            },
            { key: "cost", label: t("unitCost"), render: (r) => esc(formatCurrencyPreview(r.unitCost)) },
            { key: "bal", label: t("balanceAfter"), render: (r) => `<span class="font-semibold">${formatInventoryQuantity(r.balanceAfter)}</span>` }
        ],
        fetchPage: (p) => bridge.get(`api/v1/inventory/ledger${toQueryString({
            pageNumber: p.pageNumber,
            pageSize: p.pageSize,
            search: p.search,
            warehouseId: filterWh,
            fromDate,
            toDate
        })}`),
        onExportExcel: async (search) => {
            await bridge.exportFile(`api/v1/inventory/ledger/export/excel${toQueryString({ search, warehouseId: filterWh, fromDate, toDate, lang: getLang() })}`);
            showToast(t("exportedSuccess"));
        },
        onExportPdf: async (search) => {
            await bridge.exportFile(`api/v1/inventory/ledger/export/pdf${toQueryString({ search, warehouseId: filterWh, fromDate, toDate, lang: getLang() })}`);
            showToast(t("exportedSuccess"));
        }
    });
    host.querySelector("[data-active-filter]")?.classList.add("hidden");
}
async function renderExpiryTab(host) {
    const warehouses = await fetchLookupWarehouses();
    const runtime = getRuntimeSettings();
    const whOpts = warehouses.map((w) => `<option value="${w.id}">${esc(localizedName(w.nameAr, w.nameEn))}</option>`).join("");
    let filterWh = "";
    let expiredOnly = false;
    let withinDays = String(runtime.expiryWarningDays || 30);
    createDataTable({
        container: host,
        extraFiltersHtml: `
      <select data-e-wh class="input-field w-auto min-w-[140px]">
        <option value="">${esc(t("warehouse"))}</option>
        ${whOpts}
      </select>
      <input type="number" min="0" max="3650" data-e-days value="${esc(withinDays)}" class="input-field w-24" placeholder="${esc(t("withinDays"))}" />
      <label class="inline-flex items-center gap-2 text-xs text-ink px-2">
        <input type="checkbox" data-e-expired class="h-4 w-4 accent-teal-700" />
        ${esc(t("expiredOnly"))}
      </label>
    `,
        bindExtraFilters: (toolbar, reload) => {
            toolbar.querySelector("[data-e-wh]")?.addEventListener("change", (e) => {
                filterWh = e.currentTarget.value;
                reload();
            });
            toolbar.querySelector("[data-e-days]")?.addEventListener("change", (e) => {
                withinDays = e.currentTarget.value;
                reload();
            });
            toolbar.querySelector("[data-e-expired]")?.addEventListener("change", (e) => {
                expiredOnly = e.currentTarget.checked;
                reload();
            });
        },
        columns: [
            { key: "wh", label: t("warehouse"), render: (r) => esc(localizedName(r.warehouseNameAr, r.warehouseNameEn)) },
            { key: "prod", label: t("product"), render: (r) => `${esc(r.productCode)} - ${esc(localizedName(r.productNameAr, r.productNameEn))}` },
            { key: "batch", label: t("batchNumber"), render: (r) => esc(r.batchNumber) },
            { key: "exp", label: t("expirationDate"), render: (r) => esc(r.expirationDate) },
            {
                key: "days",
                label: t("daysLeft"),
                render: (r) => r.isExpired
                    ? `<span class="rounded-full bg-danger-soft px-2 py-0.5 text-xs font-medium text-danger">${esc(t("expired"))} (${r.daysUntilExpiry})</span>`
                    : `<span class="font-medium">${r.daysUntilExpiry}</span>`
            },
            { key: "status", label: t("stockStatus"), render: (r) => stockStatusBadge(r.stockStatus) },
            { key: "qty", label: t("quantity"), render: (r) => `<span class="font-semibold">${formatInventoryQuantity(r.quantityOnHand)}</span>` }
        ],
        fetchPage: (p) => bridge.get(`api/v1/inventory/expiry-report${toQueryString({
            pageNumber: p.pageNumber,
            pageSize: p.pageSize,
            search: p.search,
            warehouseId: filterWh,
            withinDays,
            expiredOnly: expiredOnly ? "true" : undefined
        })}`),
        onExportExcel: async (search) => {
            await bridge.exportFile(`api/v1/inventory/expiry-report/export/excel${toQueryString({ search, warehouseId: filterWh, withinDays, expiredOnly: expiredOnly ? "true" : undefined, lang: getLang() })}`);
            showToast(t("exportedSuccess"));
        },
        onExportPdf: async (search) => {
            await bridge.exportFile(`api/v1/inventory/expiry-report/export/pdf${toQueryString({ search, warehouseId: filterWh, withinDays, expiredOnly: expiredOnly ? "true" : undefined, lang: getLang() })}`);
            showToast(t("exportedSuccess"));
        }
    });
    host.querySelector("[data-active-filter]")?.classList.add("hidden");
}

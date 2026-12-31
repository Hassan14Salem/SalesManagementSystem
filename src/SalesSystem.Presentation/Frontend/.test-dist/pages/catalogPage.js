import { bridge, formatApiError, toQueryString } from "../bridge/apiClient";
import { confirmDelete, createDataTable, esc, openModal, showToast, statusBadge } from "../components/ui";
import { isRtl, localizedName, t } from "../i18n/translations";
export function renderCatalogPage(container) {
    let tab = "products";
    function render() {
        container.innerHTML = `
      <div class="space-y-4">
        <div class="flex flex-wrap gap-2 border-b border-border pb-3">
          <button type="button" data-tab="products" class="${tab === "products" ? "btn-primary" : "btn-secondary"}">${esc(t("products"))}</button>
          <button type="button" data-tab="categories" class="${tab === "categories" ? "btn-primary" : "btn-secondary"}">${esc(t("categories"))}</button>
          <button type="button" data-tab="units" class="${tab === "units" ? "btn-primary" : "btn-secondary"}">${esc(t("units"))}</button>
          <button type="button" data-tab="batches" class="${tab === "batches" ? "btn-primary" : "btn-secondary"}">${esc(t("batches"))}</button>
        </div>
        <div data-tab-body></div>
      </div>
    `;
        container.querySelectorAll("[data-tab]").forEach((btn) => {
            btn.addEventListener("click", () => {
                tab = btn.dataset.tab;
                render();
            });
        });
        const body = container.querySelector("[data-tab-body]");
        if (tab === "products")
            mountProducts(body);
        else if (tab === "categories")
            mountCategories(body);
        else if (tab === "units")
            mountUnits(body);
        else
            mountBatches(body);
    }
    render();
}
function mountCategories(container) {
    const table = createDataTable({
        container,
        columns: [
            { key: "nameAr", label: t("nameAr"), sortKey: "namear", render: (r) => esc(r.nameAr) },
            { key: "nameEn", label: t("nameEn"), sortKey: "nameen", render: (r) => esc(r.nameEn) },
            { key: "status", label: t("status"), render: (r) => statusBadge(r.isActive) }
        ],
        fetchPage: (p) => bridge.get(`api/v1/categories${toQueryString(p)}`),
        onAdd: () => openSimpleNamedModal("api/v1/categories", t("categories"), undefined, () => table.reload()),
        onEdit: (row) => openSimpleNamedModal("api/v1/categories", t("categories"), row, () => table.reload()),
        onDelete: (row) => confirmDelete(async () => {
            await bridge.delete(`api/v1/categories/${row.id}`);
            showToast(t("deletedSuccess"));
            table.reload();
        })
    });
}
function mountUnits(container) {
    const table = createDataTable({
        container,
        columns: [
            { key: "nameAr", label: t("nameAr"), sortKey: "namear", render: (r) => esc(r.nameAr) },
            { key: "nameEn", label: t("nameEn"), sortKey: "nameen", render: (r) => esc(r.nameEn) },
            { key: "status", label: t("status"), render: (r) => statusBadge(r.isActive) }
        ],
        fetchPage: (p) => bridge.get(`api/v1/units${toQueryString(p)}`),
        onAdd: () => openSimpleNamedModal("api/v1/units", t("units"), undefined, () => table.reload()),
        onEdit: (row) => openSimpleNamedModal("api/v1/units", t("units"), row, () => table.reload()),
        onDelete: (row) => confirmDelete(async () => {
            await bridge.delete(`api/v1/units/${row.id}`);
            showToast(t("deletedSuccess"));
            table.reload();
        })
    });
}
function openSimpleNamedModal(endpoint, title, existing, onSaved) {
    openModal({
        title: `${existing ? t("edit") : t("addNew")} - ${title}`,
        bodyHtml: `
      <form data-form class="space-y-4">
        <div>
          <label class="label-text">${esc(t("nameAr"))} *</label>
          <input name="nameAr" required class="input-field" value="${esc(existing?.nameAr)}" />
        </div>
        <div>
          <label class="label-text">${esc(t("nameEn"))} *</label>
          <input name="nameEn" required class="input-field" value="${esc(existing?.nameEn)}" />
        </div>
        <label class="inline-flex items-center gap-2 text-sm text-ink">
          <input type="checkbox" name="isActive" ${existing?.isActive ?? true ? "checked" : ""} class="h-4 w-4 rounded border-border text-primary" />
          ${esc(t("active"))}
        </label>
        <div class="flex justify-end gap-2 pt-2">
          <button type="button" data-close class="btn-secondary">${esc(t("cancel"))}</button>
          <button type="submit" class="btn-primary">${esc(t("save"))}</button>
        </div>
      </form>
    `,
        onMount: (el, close) => {
            el.querySelector("[data-close]")?.addEventListener("click", close);
            const form = el.querySelector("[data-form]");
            form.addEventListener("submit", async (e) => {
                e.preventDefault();
                const fd = new FormData(form);
                const payload = {
                    nameAr: String(fd.get("nameAr") || "").trim(),
                    nameEn: String(fd.get("nameEn") || "").trim(),
                    isActive: fd.get("isActive") === "on",
                    rowVersion: existing?.rowVersion
                };
                try {
                    if (existing)
                        await bridge.put(`${endpoint}/${existing.id}`, payload);
                    else
                        await bridge.post(endpoint, payload);
                    showToast(t("savedSuccess"));
                    close();
                    onSaved();
                }
                catch (err) {
                    showToast(formatApiError(err), "error");
                }
            });
        }
    });
}
function mountProducts(container) {
    const table = createDataTable({
        container,
        columns: [
            { key: "code", label: t("code"), sortKey: "code", render: (r) => `<span class="font-mono text-xs">${esc(r.code)}</span>` },
            { key: "nameAr", label: t("nameAr"), sortKey: "namear", render: (r) => esc(r.nameAr) },
            { key: "nameEn", label: t("nameEn"), render: (r) => esc(r.nameEn) },
            { key: "category", label: t("category"), render: (r) => esc(localizedName(r.categoryNameAr, r.categoryNameEn)) },
            { key: "baseUnit", label: t("baseUnit"), render: (r) => esc(localizedName(r.baseUnitNameAr, r.baseUnitNameEn)) },
            { key: "price", label: t("sellingPrice"), sortKey: "price", render: (r) => r.defaultSellingPrice.toFixed(2) },
            { key: "status", label: t("status"), render: (r) => statusBadge(r.isActive) }
        ],
        fetchPage: (p) => bridge.get(`api/v1/products${toQueryString(p)}`),
        onAdd: () => void openProductModal(undefined, () => table.reload()),
        onEdit: (row) => void openProductModal(row.id, () => table.reload()),
        onDelete: (row) => confirmDelete(async () => {
            await bridge.delete(`api/v1/products/${row.id}`);
            showToast(t("deletedSuccess"));
            table.reload();
        }),
        onExportExcel: async (search, isActive) => {
            await bridge.exportFile(`api/v1/products/export/excel${toQueryString({ search, isActive })}`);
        },
        onExportPdf: async (search, isActive) => {
            await bridge.exportFile(`api/v1/products/export/pdf${toQueryString({ search, isActive, isRtl: isRtl() })}`);
        }
    });
}
async function openProductModal(productId, onSaved) {
    const [categories, units, existing] = await Promise.all([
        bridge.get("api/v1/categories?pageSize=100&isActive=true"),
        bridge.get("api/v1/units?pageSize=100&isActive=true"),
        productId ? bridge.get(`api/v1/products/${productId}`) : Promise.resolve(undefined)
    ]);
    const unitRows = (existing?.additionalUnits ?? []).map((u) => ({
        unitId: u.unitId,
        conversionFactor: u.conversionFactor,
        isPurchaseUnit: u.isPurchaseUnit,
        isSalesUnit: u.isSalesUnit
    }));
    openModal({
        title: `${existing ? t("edit") : t("addNew")} - ${t("products")}`,
        maxWidthClass: "max-w-2xl",
        bodyHtml: `
      <form data-form class="space-y-4">
        <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div>
            <label class="label-text">${esc(t("code"))} *</label>
            <input name="code" required class="input-field" value="${esc(existing?.code)}" />
          </div>
          <div>
            <label class="label-text">${esc(t("sellingPrice"))} *</label>
            <input name="defaultSellingPrice" type="number" step="0.01" min="0" required class="input-field" value="${existing?.defaultSellingPrice ?? 0}" />
          </div>
        </div>
        <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div>
            <label class="label-text">${esc(t("nameAr"))} *</label>
            <input name="nameAr" required class="input-field" value="${esc(existing?.nameAr)}" />
          </div>
          <div>
            <label class="label-text">${esc(t("nameEn"))} *</label>
            <input name="nameEn" required class="input-field" value="${esc(existing?.nameEn)}" />
          </div>
        </div>
        <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div>
            <label class="label-text">${esc(t("category"))} *</label>
            <select name="categoryId" required class="input-field">
              ${categories.items
            .map((c) => `<option value="${c.id}" ${c.id === existing?.categoryId ? "selected" : ""}>${esc(localizedName(c.nameAr, c.nameEn))}</option>`)
            .join("")}
            </select>
          </div>
          <div>
            <label class="label-text">${esc(t("baseUnit"))} *</label>
            <select name="baseUnitId" required class="input-field">
              ${units.items
            .map((u) => `<option value="${u.id}" ${u.id === existing?.baseUnitId ? "selected" : ""}>${esc(localizedName(u.nameAr, u.nameEn))}</option>`)
            .join("")}
            </select>
          </div>
        </div>
        <div>
          <label class="label-text">${esc(t("description"))}</label>
          <textarea name="description" rows="2" class="input-field">${esc(existing?.description)}</textarea>
        </div>

        <div class="border border-border rounded-control p-3 bg-surface-muted/40 space-y-2">
          <div class="flex items-center justify-between">
            <span class="text-sm font-medium text-ink">${esc(t("additionalUnits"))}</span>
            <button type="button" data-add-unit class="btn-secondary min-h-[32px] px-3 text-xs">+ ${esc(t("addUnitRow"))}</button>
          </div>
          <div data-unit-rows class="space-y-2"></div>
        </div>

        <label class="inline-flex items-center gap-2 text-sm text-ink">
          <input type="checkbox" name="isActive" ${existing?.isActive ?? true ? "checked" : ""} class="h-4 w-4 rounded border-border text-primary" />
          ${esc(t("active"))}
        </label>
        <div class="flex justify-end gap-2 pt-2">
          <button type="button" data-close class="btn-secondary">${esc(t("cancel"))}</button>
          <button type="submit" class="btn-primary">${esc(t("save"))}</button>
        </div>
      </form>
    `,
        onMount: (el, close) => {
            el.querySelector("[data-close]")?.addEventListener("click", close);
            const form = el.querySelector("[data-form]");
            const rowsHost = el.querySelector("[data-unit-rows]");
            function renderUnitRows() {
                rowsHost.innerHTML = unitRows
                    .map((row, idx) => `
            <div class="grid grid-cols-12 gap-2 items-center bg-surface p-2 rounded border border-border">
              <div class="col-span-4">
                <select data-u-id="${idx}" class="input-field min-h-[34px] py-1">
                  ${units.items
                    .map((u) => `<option value="${u.id}" ${u.id === row.unitId ? "selected" : ""}>${esc(localizedName(u.nameAr, u.nameEn))}</option>`)
                    .join("")}
                </select>
              </div>
              <div class="col-span-3">
                <input data-u-factor="${idx}" type="number" step="0.0001" min="0.0001" class="input-field min-h-[34px] py-1" placeholder="${esc(t("conversionFactor"))}" value="${row.conversionFactor}" />
              </div>
              <label class="col-span-2 flex items-center gap-1 text-xs">
                <input data-u-pur="${idx}" type="checkbox" ${row.isPurchaseUnit ? "checked" : ""} /> ${esc(t("purchaseUnit"))}
              </label>
              <label class="col-span-2 flex items-center gap-1 text-xs">
                <input data-u-sal="${idx}" type="checkbox" ${row.isSalesUnit ? "checked" : ""} /> ${esc(t("salesUnit"))}
              </label>
              <button type="button" data-u-del="${idx}" class="col-span-1 text-danger text-xs font-bold">✕</button>
            </div>`)
                    .join("");
                rowsHost.querySelectorAll("[data-u-id]").forEach((s) => s.addEventListener("change", () => (unitRows[Number(s.dataset.uId)].unitId = Number(s.value))));
                rowsHost.querySelectorAll("[data-u-factor]").forEach((i) => i.addEventListener("input", () => (unitRows[Number(i.dataset.uFactor)].conversionFactor = Number(i.value))));
                rowsHost.querySelectorAll("[data-u-pur]").forEach((c) => c.addEventListener("change", () => (unitRows[Number(c.dataset.uPur)].isPurchaseUnit = c.checked)));
                rowsHost.querySelectorAll("[data-u-sal]").forEach((c) => c.addEventListener("change", () => (unitRows[Number(c.dataset.uSal)].isSalesUnit = c.checked)));
                rowsHost.querySelectorAll("[data-u-del]").forEach((b) => b.addEventListener("click", () => {
                    unitRows.splice(Number(b.dataset.uDel), 1);
                    renderUnitRows();
                }));
            }
            el.querySelector("[data-add-unit]")?.addEventListener("click", () => {
                const firstUnit = units.items[0]?.id ?? 0;
                unitRows.push({ unitId: firstUnit, conversionFactor: 1, isPurchaseUnit: true, isSalesUnit: true });
                renderUnitRows();
            });
            renderUnitRows();
            form.addEventListener("submit", async (e) => {
                e.preventDefault();
                const fd = new FormData(form);
                const payload = {
                    code: String(fd.get("code") || "").trim(),
                    nameAr: String(fd.get("nameAr") || "").trim(),
                    nameEn: String(fd.get("nameEn") || "").trim(),
                    description: String(fd.get("description") || "").trim() || null,
                    categoryId: Number(fd.get("categoryId")),
                    baseUnitId: Number(fd.get("baseUnitId")),
                    defaultSellingPrice: Number(fd.get("defaultSellingPrice")),
                    isActive: fd.get("isActive") === "on",
                    rowVersion: existing?.rowVersion,
                    additionalUnits: unitRows
                };
                try {
                    if (existing)
                        await bridge.put(`api/v1/products/${existing.id}`, payload);
                    else
                        await bridge.post("api/v1/products", payload);
                    showToast(t("savedSuccess"));
                    close();
                    onSaved();
                }
                catch (err) {
                    showToast(formatApiError(err), "error");
                }
            });
        }
    });
}
function mountBatches(container) {
    const table = createDataTable({
        container,
        columns: [
            { key: "product", label: t("product"), render: (r) => `${esc(r.productCode)} - ${esc(localizedName(r.productNameAr, r.productNameEn))}` },
            { key: "batchNumber", label: t("batchNumber"), sortKey: "batchnumber", render: (r) => `<span class="font-mono text-xs">${esc(r.batchNumber)}</span>` },
            { key: "productionDate", label: t("productionDate"), render: (r) => esc(r.productionDate || "-") },
            { key: "expirationDate", label: t("expirationDate"), sortKey: "expirationdate", render: (r) => esc(r.expirationDate || "-") },
            { key: "status", label: t("status"), render: (r) => statusBadge(r.isActive) }
        ],
        fetchPage: (p) => bridge.get(`api/v1/product-batches${toQueryString(p)}`),
        onAdd: () => void openBatchModal(undefined, () => table.reload()),
        onEdit: (row) => void openBatchModal(row, () => table.reload()),
        onDelete: (row) => confirmDelete(async () => {
            await bridge.delete(`api/v1/product-batches/${row.id}`);
            showToast(t("deletedSuccess"));
            table.reload();
        }),
        onExportExcel: async (search, isActive) => {
            await bridge.exportFile(`api/v1/product-batches/export/excel${toQueryString({ search, isActive })}`);
        }
    });
}
async function openBatchModal(existing, onSaved) {
    const products = await bridge.get("api/v1/products?pageSize=100&isActive=true");
    openModal({
        title: `${existing ? t("edit") : t("addNew")} - ${t("batches")}`,
        bodyHtml: `
      <form data-form class="space-y-4">
        <div>
          <label class="label-text">${esc(t("product"))} *</label>
          <select name="productId" required class="input-field">
            ${products.items
            .map((p) => `<option value="${p.id}" ${p.id === existing?.productId ? "selected" : ""}>${esc(p.code)} - ${esc(localizedName(p.nameAr, p.nameEn))}</option>`)
            .join("")}
          </select>
        </div>
        <div>
          <label class="label-text">${esc(t("batchNumber"))} *</label>
          <input name="batchNumber" required class="input-field" value="${esc(existing?.batchNumber)}" />
        </div>
        <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div>
            <label class="label-text">${esc(t("productionDate"))}</label>
            <input name="productionDate" type="date" class="input-field" value="${esc(existing?.productionDate)}" />
          </div>
          <div>
            <label class="label-text">${esc(t("expirationDate"))}</label>
            <input name="expirationDate" type="date" class="input-field" value="${esc(existing?.expirationDate)}" />
          </div>
        </div>
        <label class="inline-flex items-center gap-2 text-sm text-ink">
          <input type="checkbox" name="isActive" ${existing?.isActive ?? true ? "checked" : ""} class="h-4 w-4 rounded border-border text-primary" />
          ${esc(t("active"))}
        </label>
        <div class="flex justify-end gap-2 pt-2">
          <button type="button" data-close class="btn-secondary">${esc(t("cancel"))}</button>
          <button type="submit" class="btn-primary">${esc(t("save"))}</button>
        </div>
      </form>
    `,
        onMount: (el, close) => {
            el.querySelector("[data-close]")?.addEventListener("click", close);
            const form = el.querySelector("[data-form]");
            form.addEventListener("submit", async (e) => {
                e.preventDefault();
                const fd = new FormData(form);
                const payload = {
                    productId: Number(fd.get("productId")),
                    batchNumber: String(fd.get("batchNumber") || "").trim(),
                    productionDate: String(fd.get("productionDate") || "") || null,
                    expirationDate: String(fd.get("expirationDate") || "") || null,
                    isActive: fd.get("isActive") === "on",
                    rowVersion: existing?.rowVersion
                };
                try {
                    if (existing)
                        await bridge.put(`api/v1/product-batches/${existing.id}`, payload);
                    else
                        await bridge.post("api/v1/product-batches", payload);
                    showToast(t("savedSuccess"));
                    close();
                    onSaved();
                }
                catch (err) {
                    showToast(formatApiError(err), "error");
                }
            });
        }
    });
}

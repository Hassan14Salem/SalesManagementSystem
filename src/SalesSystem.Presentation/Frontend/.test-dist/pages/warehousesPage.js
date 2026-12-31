import { bridge, formatApiError, toQueryString } from "../bridge/apiClient";
import { confirmDelete, createDataTable, esc, openModal, showToast, statusBadge } from "../components/ui";
import { isRtl, localizedName, t } from "../i18n/translations";
export function renderWarehousesPage(container) {
    let tab = "warehouses";
    function render() {
        container.innerHTML = `
      <div class="space-y-4">
        <div class="flex flex-wrap gap-2 border-b border-border pb-3">
          <button type="button" data-tab="warehouses" class="${tab === "warehouses" ? "btn-primary" : "btn-secondary"}">${esc(t("warehouses"))}</button>
          <button type="button" data-tab="reps" class="${tab === "reps" ? "btn-primary" : "btn-secondary"}">${esc(t("salesReps"))}</button>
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
        if (tab === "warehouses")
            mountWarehouses(body);
        else
            mountReps(body);
    }
    render();
}
function mountWarehouses(container) {
    const table = createDataTable({
        container,
        columns: [
            { key: "code", label: t("code"), sortKey: "code", render: (r) => `<span class="font-mono text-xs">${esc(r.code)}</span>` },
            { key: "nameAr", label: t("nameAr"), sortKey: "namear", render: (r) => esc(r.nameAr) },
            { key: "nameEn", label: t("nameEn"), render: (r) => esc(r.nameEn) },
            {
                key: "type",
                label: t("type"),
                sortKey: "type",
                render: (r) => r.type === 1
                    ? `<span class="rounded-full bg-primary-soft px-2.5 py-0.5 text-xs font-medium text-primary">${esc(t("mainWarehouse"))}</span>`
                    : `<span class="rounded-full bg-surface-muted px-2.5 py-0.5 text-xs font-medium text-ink-secondary">${esc(t("subWarehouse"))}</span>`
            },
            {
                key: "rep",
                label: t("salesRep"),
                render: (r) => (r.salesRepresentativeId ? esc(localizedName(r.salesRepresentativeNameAr ?? "", r.salesRepresentativeNameEn ?? "")) : "-")
            },
            { key: "status", label: t("status"), render: (r) => statusBadge(r.isActive) }
        ],
        fetchPage: (p) => bridge.get(`api/v1/warehouses${toQueryString(p)}`),
        onAdd: () => void openWarehouseModal(undefined, () => table.reload()),
        onEdit: (row) => void openWarehouseModal(row, () => table.reload()),
        onDelete: (row) => confirmDelete(async () => {
            await bridge.delete(`api/v1/warehouses/${row.id}`);
            showToast(t("deletedSuccess"));
            table.reload();
        }),
        onExportExcel: async (search, isActive) => {
            await bridge.exportFile(`api/v1/warehouses/export/excel${toQueryString({ search, isActive })}`);
        },
        onExportPdf: async (search, isActive) => {
            await bridge.exportFile(`api/v1/warehouses/export/pdf${toQueryString({ search, isActive, isRtl: isRtl() })}`);
        }
    });
}
async function openWarehouseModal(existing, onSaved) {
    const reps = await bridge.get("api/v1/sales-representatives?pageSize=100&isActive=true");
    openModal({
        title: `${existing ? t("edit") : t("addNew")} - ${t("warehouses")}`,
        bodyHtml: `
      <form data-form class="space-y-4">
        <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div>
            <label class="label-text">${esc(t("code"))} *</label>
            <input name="code" required class="input-field" value="${esc(existing?.code)}" />
          </div>
          <div>
            <label class="label-text">${esc(t("type"))} *</label>
            <select name="type" class="input-field">
              <option value="1" ${existing?.type === 1 ? "selected" : ""}>${esc(t("mainWarehouse"))}</option>
              <option value="2" ${(existing?.type ?? 2) === 2 ? "selected" : ""}>${esc(t("subWarehouse"))}</option>
            </select>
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
        <div data-rep-wrapper>
          <label class="label-text">${esc(t("salesRep"))}</label>
          <select name="salesRepresentativeId" class="input-field">
            <option value="">--</option>
            ${reps.items
            .map((r) => `<option value="${r.id}" ${r.id === existing?.salesRepresentativeId ? "selected" : ""}>${esc(r.code)} - ${esc(localizedName(r.nameAr, r.nameEn))}</option>`)
            .join("")}
          </select>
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
            const typeSelect = form.querySelector('select[name="type"]');
            const repWrap = form.querySelector("[data-rep-wrapper]");
            const repSelect = form.querySelector('select[name="salesRepresentativeId"]');
            const syncRepVisibility = () => {
                const isMain = Number(typeSelect.value) === 1;
                repWrap.classList.toggle("hidden", isMain);
                if (isMain)
                    repSelect.value = "";
            };
            typeSelect.addEventListener("change", syncRepVisibility);
            syncRepVisibility();
            form.addEventListener("submit", async (e) => {
                e.preventDefault();
                const fd = new FormData(form);
                const typeVal = Number(fd.get("type"));
                const repVal = fd.get("salesRepresentativeId");
                const payload = {
                    code: String(fd.get("code") || "").trim(),
                    nameAr: String(fd.get("nameAr") || "").trim(),
                    nameEn: String(fd.get("nameEn") || "").trim(),
                    type: typeVal,
                    salesRepresentativeId: typeVal === 2 && repVal ? Number(repVal) : null,
                    isActive: fd.get("isActive") === "on",
                    rowVersion: existing?.rowVersion
                };
                try {
                    if (existing)
                        await bridge.put(`api/v1/warehouses/${existing.id}`, payload);
                    else
                        await bridge.post("api/v1/warehouses", payload);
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
function mountReps(container) {
    const table = createDataTable({
        container,
        columns: [
            { key: "code", label: t("code"), sortKey: "code", render: (r) => `<span class="font-mono text-xs">${esc(r.code)}</span>` },
            { key: "nameAr", label: t("nameAr"), sortKey: "namear", render: (r) => esc(r.nameAr) },
            { key: "nameEn", label: t("nameEn"), render: (r) => esc(r.nameEn) },
            { key: "phone", label: t("phone"), render: (r) => esc(r.phone || "-") },
            { key: "status", label: t("status"), render: (r) => statusBadge(r.isActive) }
        ],
        fetchPage: (p) => bridge.get(`api/v1/sales-representatives${toQueryString(p)}`),
        onAdd: () => openRepModal(undefined, () => table.reload()),
        onEdit: (row) => openRepModal(row, () => table.reload()),
        onDelete: (row) => confirmDelete(async () => {
            await bridge.delete(`api/v1/sales-representatives/${row.id}`);
            showToast(t("deletedSuccess"));
            table.reload();
        })
    });
}
function openRepModal(existing, onSaved) {
    openModal({
        title: `${existing ? t("edit") : t("addNew")} - ${t("salesReps")}`,
        bodyHtml: `
      <form data-form class="space-y-4">
        <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div>
            <label class="label-text">${esc(t("code"))} *</label>
            <input name="code" required class="input-field" value="${esc(existing?.code)}" />
          </div>
          <div>
            <label class="label-text">${esc(t("phone"))}</label>
            <input name="phone" class="input-field" value="${esc(existing?.phone)}" />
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
                    code: String(fd.get("code") || "").trim(),
                    nameAr: String(fd.get("nameAr") || "").trim(),
                    nameEn: String(fd.get("nameEn") || "").trim(),
                    phone: String(fd.get("phone") || "").trim() || null,
                    userId: null,
                    isActive: fd.get("isActive") === "on",
                    rowVersion: existing?.rowVersion
                };
                try {
                    if (existing)
                        await bridge.put(`api/v1/sales-representatives/${existing.id}`, payload);
                    else
                        await bridge.post("api/v1/sales-representatives", payload);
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

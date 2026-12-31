import { bridge, formatApiError, toQueryString } from "../bridge/apiClient";
import { confirmDelete, createDataTable, esc, openModal, showToast, statusBadge } from "../components/ui";
import { localizedName, t } from "../i18n/translations";
export function renderGeographyPage(container) {
    let tab = "countries";
    function render() {
        container.innerHTML = `
      <div class="space-y-4">
        <div class="flex flex-wrap gap-2 border-b border-border pb-3">
          <button type="button" data-tab="countries" class="${tab === "countries" ? "btn-primary" : "btn-secondary"}">${esc(t("countries"))}</button>
          <button type="button" data-tab="cities" class="${tab === "cities" ? "btn-primary" : "btn-secondary"}">${esc(t("cities"))}</button>
          <button type="button" data-tab="areas" class="${tab === "areas" ? "btn-primary" : "btn-secondary"}">${esc(t("areas"))}</button>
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
        if (tab === "countries")
            mountCountries(body);
        else if (tab === "cities")
            mountCities(body);
        else
            mountAreas(body);
    }
    render();
}
function mountCountries(container) {
    const table = createDataTable({
        container,
        columns: [
            { key: "nameAr", label: t("nameAr"), sortKey: "namear", render: (r) => esc(r.nameAr) },
            { key: "nameEn", label: t("nameEn"), sortKey: "nameen", render: (r) => esc(r.nameEn) },
            { key: "status", label: t("status"), sortKey: "isactive", render: (r) => statusBadge(r.isActive) }
        ],
        fetchPage: (p) => bridge.get(`api/v1/countries${toQueryString(p)}`),
        onAdd: () => openCountryModal(undefined, () => table.reload()),
        onEdit: (row) => openCountryModal(row, () => table.reload()),
        onDelete: (row) => confirmDelete(async () => {
            await bridge.delete(`api/v1/countries/${row.id}`);
            showToast(t("deletedSuccess"));
            table.reload();
        })
    });
}
function openCountryModal(existing, onSaved) {
    openModal({
        title: `${existing ? t("edit") : t("addNew")} - ${t("countries")}`,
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
                        await bridge.put(`api/v1/countries/${existing.id}`, payload);
                    else
                        await bridge.post("api/v1/countries", payload);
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
function mountCities(container) {
    const table = createDataTable({
        container,
        columns: [
            { key: "country", label: t("country"), sortKey: "country", render: (r) => esc(localizedName(r.countryNameAr, r.countryNameEn)) },
            { key: "nameAr", label: t("nameAr"), sortKey: "namear", render: (r) => esc(r.nameAr) },
            { key: "nameEn", label: t("nameEn"), sortKey: "nameen", render: (r) => esc(r.nameEn) },
            { key: "status", label: t("status"), render: (r) => statusBadge(r.isActive) }
        ],
        fetchPage: (p) => bridge.get(`api/v1/cities${toQueryString(p)}`),
        onAdd: () => void openCityModal(undefined, () => table.reload()),
        onEdit: (row) => void openCityModal(row, () => table.reload()),
        onDelete: (row) => confirmDelete(async () => {
            await bridge.delete(`api/v1/cities/${row.id}`);
            showToast(t("deletedSuccess"));
            table.reload();
        })
    });
}
async function openCityModal(existing, onSaved) {
    const countries = await bridge.get("api/v1/countries?pageSize=100&isActive=true");
    openModal({
        title: `${existing ? t("edit") : t("addNew")} - ${t("cities")}`,
        bodyHtml: `
      <form data-form class="space-y-4">
        <div>
          <label class="label-text">${esc(t("country"))} *</label>
          <select name="countryId" required class="input-field">
            ${countries.items
            .map((c) => `<option value="${c.id}" ${c.id === existing?.countryId ? "selected" : ""}>${esc(localizedName(c.nameAr, c.nameEn))}</option>`)
            .join("")}
          </select>
        </div>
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
                    countryId: Number(fd.get("countryId")),
                    nameAr: String(fd.get("nameAr") || "").trim(),
                    nameEn: String(fd.get("nameEn") || "").trim(),
                    isActive: fd.get("isActive") === "on",
                    rowVersion: existing?.rowVersion
                };
                try {
                    if (existing)
                        await bridge.put(`api/v1/cities/${existing.id}`, payload);
                    else
                        await bridge.post("api/v1/cities", payload);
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
function mountAreas(container) {
    const table = createDataTable({
        container,
        columns: [
            { key: "country", label: t("country"), render: (r) => esc(localizedName(r.countryNameAr, r.countryNameEn)) },
            { key: "city", label: t("city"), sortKey: "city", render: (r) => esc(localizedName(r.cityNameAr, r.cityNameEn)) },
            { key: "nameAr", label: t("nameAr"), sortKey: "namear", render: (r) => esc(r.nameAr) },
            { key: "nameEn", label: t("nameEn"), sortKey: "nameen", render: (r) => esc(r.nameEn) },
            { key: "status", label: t("status"), render: (r) => statusBadge(r.isActive) }
        ],
        fetchPage: (p) => bridge.get(`api/v1/areas${toQueryString(p)}`),
        onAdd: () => void openAreaModal(undefined, () => table.reload()),
        onEdit: (row) => void openAreaModal(row, () => table.reload()),
        onDelete: (row) => confirmDelete(async () => {
            await bridge.delete(`api/v1/areas/${row.id}`);
            showToast(t("deletedSuccess"));
            table.reload();
        })
    });
}
async function openAreaModal(existing, onSaved) {
    const cities = await bridge.get("api/v1/cities?pageSize=100&isActive=true");
    openModal({
        title: `${existing ? t("edit") : t("addNew")} - ${t("areas")}`,
        bodyHtml: `
      <form data-form class="space-y-4">
        <div>
          <label class="label-text">${esc(t("city"))} *</label>
          <select name="cityId" required class="input-field">
            ${cities.items
            .map((c) => `<option value="${c.id}" ${c.id === existing?.cityId ? "selected" : ""}>${esc(localizedName(c.countryNameAr, c.countryNameEn))} - ${esc(localizedName(c.nameAr, c.nameEn))}</option>`)
            .join("")}
          </select>
        </div>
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
                    cityId: Number(fd.get("cityId")),
                    nameAr: String(fd.get("nameAr") || "").trim(),
                    nameEn: String(fd.get("nameEn") || "").trim(),
                    isActive: fd.get("isActive") === "on",
                    rowVersion: existing?.rowVersion
                };
                try {
                    if (existing)
                        await bridge.put(`api/v1/areas/${existing.id}`, payload);
                    else
                        await bridge.post("api/v1/areas", payload);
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

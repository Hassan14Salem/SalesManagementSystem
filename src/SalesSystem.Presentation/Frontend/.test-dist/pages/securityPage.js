import { bridge, formatApiError, toQueryString } from "../bridge/apiClient";
import { confirmDelete, createDataTable, esc, openModal, showToast, statusBadge } from "../components/ui";
import { localizedName, t } from "../i18n/translations";
export function renderSecurityPage(container) {
    let tab = "users";
    function render() {
        container.innerHTML = `
      <div class="space-y-4">
        <div class="flex flex-wrap gap-2 border-b border-border pb-3">
          <button type="button" data-tab="users" class="${tab === "users" ? "btn-primary" : "btn-secondary"}">${esc(t("users"))}</button>
          <button type="button" data-tab="roles" class="${tab === "roles" ? "btn-primary" : "btn-secondary"}">${esc(t("roles"))}</button>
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
        if (tab === "users")
            mountUsers(body);
        else
            mountRoles(body);
    }
    render();
}
function mountUsers(container) {
    const table = createDataTable({
        container,
        columns: [
            { key: "username", label: t("username"), sortKey: "username", render: (r) => `<span class="font-mono text-xs">${esc(r.username)}</span>` },
            { key: "fullName", label: t("fullNameEn"), sortKey: "fullnameen", render: (r) => esc(localizedName(r.fullNameAr, r.fullNameEn)) },
            { key: "role", label: t("role"), render: (r) => `<span class="rounded-full bg-primary-soft px-2.5 py-0.5 text-xs font-medium text-primary">${esc(localizedName(r.roleNameAr, r.roleNameEn))}</span>` },
            { key: "warehouses", label: t("assignedWarehouses"), render: (r) => String(r.assignedWarehouseIds.length) },
            {
                key: "rep",
                label: t("linkedSalesRep"),
                render: (r) => (r.salesRepresentativeId ? esc(localizedName(r.salesRepresentativeNameAr ?? "", r.salesRepresentativeNameEn ?? "")) : "-")
            },
            { key: "status", label: t("status"), render: (r) => statusBadge(r.isActive) }
        ],
        fetchPage: (p) => bridge.get(`api/v1/users${toQueryString(p)}`),
        onAdd: () => void openUserModal(undefined, () => table.reload()),
        onEdit: (row) => void openUserModal(row, () => table.reload()),
        onDelete: (row) => confirmDelete(async () => {
            await bridge.delete(`api/v1/users/${row.id}`);
            showToast(t("deletedSuccess"));
            table.reload();
        })
    });
}
async function openUserModal(existing, onSaved) {
    const [roles, warehouses, reps] = await Promise.all([
        bridge.get("api/v1/roles?pageSize=100&isActive=true"),
        bridge.get("api/v1/warehouses?pageSize=100"),
        bridge.get("api/v1/sales-representatives?pageSize=100")
    ]);
    const selectedWh = new Set(existing?.assignedWarehouseIds ?? []);
    openModal({
        title: `${existing ? t("edit") : t("addNew")} - ${t("users")}`,
        maxWidthClass: "max-w-2xl",
        bodyHtml: `
      <form data-form class="space-y-4">
        <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div>
            <label class="label-text">${esc(t("username"))} *</label>
            <input name="username" required class="input-field" value="${esc(existing?.username)}" />
          </div>
          <div>
            <label class="label-text">${esc(t("role"))} *</label>
            <select name="roleId" required class="input-field">
              ${roles.items
            .map((r) => `<option value="${r.id}" ${r.id === existing?.roleId ? "selected" : ""}>${esc(localizedName(r.nameAr, r.nameEn))}</option>`)
            .join("")}
            </select>
          </div>
        </div>
        <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div>
            <label class="label-text">${esc(t("fullNameAr"))} *</label>
            <input name="fullNameAr" required class="input-field" value="${esc(existing?.fullNameAr)}" />
          </div>
          <div>
            <label class="label-text">${esc(t("fullNameEn"))} *</label>
            <input name="fullNameEn" required class="input-field" value="${esc(existing?.fullNameEn)}" />
          </div>
        </div>

        ${!existing
            ? `<div>
                 <label class="label-text">${esc(t("password"))} * (min 8)</label>
                 <input name="password" type="password" minlength="8" required class="input-field" />
               </div>`
            : `<div class="flex items-center justify-between rounded-control border border-border bg-surface-muted/50 px-3 py-2">
                 <span class="text-xs text-ink-secondary">${esc(t("resetPassword"))}</span>
                 <button type="button" data-open-reset class="btn-secondary min-h-[32px] px-3 text-xs">${esc(t("resetPassword"))}</button>
               </div>`}

        <div>
          <label class="label-text">${esc(t("linkedSalesRep"))}</label>
          <select name="salesRepresentativeId" class="input-field">
            <option value="">--</option>
            ${reps.items
            .filter((r) => !r.userId || r.userId === existing?.id)
            .map((r) => `<option value="${r.id}" ${r.id === existing?.salesRepresentativeId ? "selected" : ""}>${esc(r.code)} - ${esc(localizedName(r.nameAr, r.nameEn))}</option>`)
            .join("")}
          </select>
        </div>

        <div>
          <label class="label-text">${esc(t("assignedWarehouses"))}</label>
          <div class="grid grid-cols-1 sm:grid-cols-2 gap-2 max-h-40 overflow-y-auto border border-border rounded-control p-3 bg-surface-muted/30">
            ${warehouses.items
            .map((w) => `
                <label class="inline-flex items-center gap-2 text-sm text-ink">
                  <input type="checkbox" name="wh" value="${w.id}" ${selectedWh.has(w.id) ? "checked" : ""} class="h-4 w-4 rounded border-border text-primary" />
                  <span>${esc(w.code)} - ${esc(localizedName(w.nameAr, w.nameEn))}</span>
                </label>`)
            .join("")}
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
            el.querySelector("[data-open-reset]")?.addEventListener("click", () => {
                if (existing)
                    openResetPasswordModal(existing.id, existing.username);
            });
            const form = el.querySelector("[data-form]");
            form.addEventListener("submit", async (e) => {
                e.preventDefault();
                const fd = new FormData(form);
                const assignedWarehouseIds = Array.from(form.querySelectorAll('input[name="wh"]:checked')).map((c) => Number(c.value));
                const repVal = fd.get("salesRepresentativeId");
                const payload = {
                    username: String(fd.get("username") || "").trim(),
                    fullNameAr: String(fd.get("fullNameAr") || "").trim(),
                    fullNameEn: String(fd.get("fullNameEn") || "").trim(),
                    password: existing ? undefined : String(fd.get("password") || ""),
                    roleId: Number(fd.get("roleId")),
                    isActive: fd.get("isActive") === "on",
                    assignedWarehouseIds,
                    salesRepresentativeId: repVal ? Number(repVal) : null,
                    rowVersion: existing?.rowVersion
                };
                try {
                    if (existing)
                        await bridge.put(`api/v1/users/${existing.id}`, payload);
                    else
                        await bridge.post("api/v1/users", payload);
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
function openResetPasswordModal(userId, username) {
    openModal({
        title: `${t("resetPassword")} - ${username}`,
        maxWidthClass: "max-w-md",
        bodyHtml: `
      <form data-form class="space-y-4">
        <div>
          <label class="label-text">${esc(t("newPassword"))} * (min 8)</label>
          <input name="newPassword" type="password" minlength="8" required class="input-field" />
        </div>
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
                try {
                    await bridge.post(`api/v1/users/${userId}/reset-password`, {
                        newPassword: String(fd.get("newPassword") || "")
                    });
                    showToast(t("savedSuccess"));
                    close();
                }
                catch (err) {
                    showToast(formatApiError(err), "error");
                }
            });
        }
    });
}
function mountRoles(container) {
    const table = createDataTable({
        container,
        columns: [
            { key: "nameAr", label: t("nameAr"), sortKey: "namear", render: (r) => esc(r.nameAr) },
            { key: "nameEn", label: t("nameEn"), sortKey: "nameen", render: (r) => esc(r.nameEn) },
            { key: "users", label: t("usersCount"), render: (r) => String(r.usersCount) },
            { key: "perms", label: t("permissionsCount"), render: (r) => String(r.permissionsCount) },
            {
                key: "sys",
                label: t("type"),
                render: (r) => r.isSystemRole
                    ? `<span class="rounded-full bg-primary-soft px-2.5 py-0.5 text-xs font-medium text-primary">${esc(t("systemRole"))}</span>`
                    : "-"
            },
            { key: "status", label: t("status"), render: (r) => statusBadge(r.isActive) }
        ],
        fetchPage: (p) => bridge.get(`api/v1/roles${toQueryString(p)}`),
        onAdd: () => void openRoleModal(undefined, () => table.reload()),
        onEdit: (row) => void openRoleModal(row.id, () => table.reload()),
        onDelete: (row) => confirmDelete(async () => {
            await bridge.delete(`api/v1/roles/${row.id}`);
            showToast(t("deletedSuccess"));
            table.reload();
        })
    });
}
async function openRoleModal(roleId, onSaved) {
    const [catalog, existing] = await Promise.all([
        bridge.get("api/v1/roles/permissions"),
        roleId ? bridge.get(`api/v1/roles/${roleId}`) : Promise.resolve(undefined)
    ]);
    const selectedPerms = new Set(existing?.permissionCodes ?? []);
    const grouped = new Map();
    for (const p of catalog) {
        const arr = grouped.get(p.moduleKey) ?? [];
        arr.push(p);
        grouped.set(p.moduleKey, arr);
    }
    openModal({
        title: `${existing ? t("edit") : t("addNew")} - ${t("roles")}`,
        maxWidthClass: "max-w-3xl",
        bodyHtml: `
      <form data-form class="space-y-4">
        <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div>
            <label class="label-text">${esc(t("nameAr"))} *</label>
            <input name="nameAr" required ${existing?.isSystemRole ? "readonly" : ""} class="input-field" value="${esc(existing?.nameAr)}" />
          </div>
          <div>
            <label class="label-text">${esc(t("nameEn"))} *</label>
            <input name="nameEn" required ${existing?.isSystemRole ? "readonly" : ""} class="input-field" value="${esc(existing?.nameEn)}" />
          </div>
        </div>
        <div>
          <label class="label-text">${esc(t("description"))}</label>
          <input name="description" class="input-field" value="${esc(existing?.description)}" />
        </div>

        <div class="border border-border rounded-control p-3 bg-surface-muted/30 space-y-3">
          <div class="flex items-center justify-between">
            <span class="text-sm font-semibold text-ink">${esc(t("permissions"))}</span>
            <div class="flex gap-2">
              <button type="button" data-select-all class="btn-secondary min-h-[30px] px-2.5 text-xs">${esc(t("selectAll"))}</button>
              <button type="button" data-clear-all class="btn-secondary min-h-[30px] px-2.5 text-xs">${esc(t("clearAll"))}</button>
            </div>
          </div>
          <div class="space-y-2.5 max-h-72 overflow-y-auto pe-1">
            ${Array.from(grouped.entries())
            .map(([, items]) => `
                <div class="rounded border border-border bg-surface p-3">
                  <div class="text-xs font-semibold text-primary mb-2">${esc(localizedName(items[0].moduleNameAr, items[0].moduleNameEn))}</div>
                  <div class="flex flex-wrap gap-3">
                    ${items
            .map((p) => `
                        <label class="inline-flex items-center gap-1.5 text-xs text-ink">
                          <input type="checkbox" name="perm" value="${esc(p.code)}" ${selectedPerms.has(p.code) ? "checked" : ""} class="h-4 w-4 rounded border-border text-primary" />
                          <span>${esc(localizedName(p.actionNameAr, p.actionNameEn))}</span>
                        </label>`)
            .join("")}
                  </div>
                </div>`)
            .join("")}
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
            const checkboxes = () => Array.from(form.querySelectorAll('input[name="perm"]'));
            el.querySelector("[data-select-all]")?.addEventListener("click", () => checkboxes().forEach((c) => (c.checked = true)));
            el.querySelector("[data-clear-all]")?.addEventListener("click", () => checkboxes().forEach((c) => (c.checked = false)));
            form.addEventListener("submit", async (e) => {
                e.preventDefault();
                const fd = new FormData(form);
                const permissionCodes = checkboxes().filter((c) => c.checked).map((c) => c.value);
                const payload = {
                    nameAr: String(fd.get("nameAr") || "").trim(),
                    nameEn: String(fd.get("nameEn") || "").trim(),
                    description: String(fd.get("description") || "").trim() || null,
                    isActive: fd.get("isActive") === "on",
                    rowVersion: existing?.rowVersion,
                    permissionCodes
                };
                try {
                    if (existing)
                        await bridge.put(`api/v1/roles/${existing.id}`, payload);
                    else
                        await bridge.post("api/v1/roles", payload);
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

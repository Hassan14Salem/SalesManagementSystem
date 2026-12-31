import { bridge, formatApiError, toQueryString } from "../bridge/apiClient";
import { confirmDelete, createDataTable, esc, openModal, showToast, statusBadge } from "../components/ui";
import { t } from "../i18n/translations";
export function renderEmployeesPage(container) {
    container.innerHTML = `
    <div class="space-y-4">
      <div class="flex flex-wrap items-center justify-between gap-3">
        <h1 class="text-xl font-bold">${esc(t("navEmployees"))}</h1>
      </div>
      <div data-employees-table></div>
    </div>
  `;
    const tableHost = container.querySelector("[data-employees-table]");
    const table = createDataTable({
        container: tableHost,
        columns: [
            { key: "code", label: t("code"), sortKey: "code", render: (r) => `<span class="font-mono text-xs font-semibold">${esc(r.code)}</span>` },
            { key: "nameAr", label: t("fullNameAr"), sortKey: "namear", render: (r) => esc(r.nameAr) },
            { key: "nameEn", label: t("fullNameEn"), sortKey: "nameen", render: (r) => esc(r.nameEn) },
            { key: "jobTitle", label: t("jobTitle"), sortKey: "jobtitle", render: (r) => esc(r.jobTitle) },
            { key: "department", label: t("department"), render: (r) => esc(r.department || "-") },
            { key: "phone", label: t("phone"), render: (r) => esc(r.phone || "-") },
            { key: "status", label: t("status"), render: (r) => statusBadge(r.isActive) }
        ],
        fetchPage: (p) => bridge.get(`api/v1/employees${toQueryString(p)}`),
        onAdd: () => void openEmployeeModal(undefined, () => table.reload()),
        onEdit: (row) => void openEmployeeModal(row, () => table.reload()),
        onDelete: (row) => confirmDelete(async () => {
            await bridge.delete(`api/v1/employees/${row.id}`);
            showToast(t("deletedSuccess"));
            table.reload();
        })
    });
}
function openEmployeeModal(existing, onSaved) {
    openModal({
        title: existing ? `${t("edit")} - ${existing.nameAr}` : `${t("addNew")} - ${t("navEmployees")}`,
        bodyHtml: `
      <form data-form class="space-y-3">
        <div class="grid grid-cols-1 sm:grid-cols-2 gap-3">
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("code"))} *</label>
            <input type="text" name="code" value="${esc(existing?.code ?? "")}" ${existing ? "disabled" : "required"} class="input-field ${existing ? "bg-surface-muted" : ""}" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("jobTitle"))} *</label>
            <input type="text" name="jobTitle" value="${esc(existing?.jobTitle ?? "")}" required class="input-field" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("fullNameAr"))} *</label>
            <input type="text" name="nameAr" value="${esc(existing?.nameAr ?? "")}" required class="input-field" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("fullNameEn"))} *</label>
            <input type="text" name="nameEn" value="${esc(existing?.nameEn ?? "")}" required class="input-field" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("department"))}</label>
            <input type="text" name="department" value="${esc(existing?.department ?? "")}" class="input-field" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("phone"))}</label>
            <input type="text" name="phone" value="${esc(existing?.phone ?? "")}" class="input-field" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("email"))}</label>
            <input type="email" name="email" value="${esc(existing?.email ?? "")}" class="input-field" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("nationalId"))}</label>
            <input type="text" name="nationalId" value="${esc(existing?.nationalId ?? "")}" class="input-field" />
          </div>
        </div>
        <label class="flex items-center gap-2 pt-1 text-xs cursor-pointer">
          <input type="checkbox" name="isActive" ${existing ? (existing.isActive ? "checked" : "") : "checked"} class="checkbox" />
          ${esc(t("active"))}
        </label>
        <div class="flex justify-end gap-2 pt-2 border-t border-border">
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
                if (existing) {
                    const payload = {
                        nameAr: String(fd.get("nameAr") || "").trim(),
                        nameEn: String(fd.get("nameEn") || "").trim(),
                        jobTitle: String(fd.get("jobTitle") || "").trim(),
                        department: String(fd.get("department") || "").trim() || null,
                        phone: String(fd.get("phone") || "").trim() || null,
                        email: String(fd.get("email") || "").trim() || null,
                        nationalId: String(fd.get("nationalId") || "").trim() || null,
                        userId: existing.userId,
                        isActive: fd.get("isActive") === "on",
                        rowVersion: existing.rowVersion
                    };
                    try {
                        await bridge.put(`api/v1/employees/${existing.id}`, payload);
                        showToast(t("savedSuccess"));
                        close();
                        onSaved();
                    }
                    catch (err) {
                        showToast(formatApiError(err), "error");
                    }
                }
                else {
                    const payload = {
                        code: String(fd.get("code") || "").trim(),
                        nameAr: String(fd.get("nameAr") || "").trim(),
                        nameEn: String(fd.get("nameEn") || "").trim(),
                        jobTitle: String(fd.get("jobTitle") || "").trim(),
                        department: String(fd.get("department") || "").trim() || null,
                        phone: String(fd.get("phone") || "").trim() || null,
                        email: String(fd.get("email") || "").trim() || null,
                        nationalId: String(fd.get("nationalId") || "").trim() || null,
                        userId: null,
                        isActive: fd.get("isActive") === "on"
                    };
                    try {
                        await bridge.post("api/v1/employees", payload);
                        showToast(t("savedSuccess"));
                        close();
                        onSaved();
                    }
                    catch (err) {
                        showToast(formatApiError(err), "error");
                    }
                }
            });
        }
    });
}

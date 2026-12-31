import { bridge, formatApiError, toQueryString } from "../bridge/apiClient";
import { confirmDelete, createDataTable, egyptianPhoneErrorMessage, egyptianPhonePlaceholder, esc, isValidEgyptianPhone, openModal, showToast, statusBadge } from "../components/ui";
import { getLang, isRtl, localizedName, t } from "../i18n/translations";
import type { AreaDto, CustomerDto, CustomerSalesRepresentativeAssignmentDto, PagedResult, SalesRepresentativeDto, SupplierDto } from "../types";

export function renderPartnersPage(container: HTMLElement): void {
  let tab: "customers" | "suppliers" = "customers";

  function render(): void {
    container.innerHTML = `
      <div class="space-y-4">
        <div class="flex flex-wrap gap-2 border-b border-border pb-3">
          <button type="button" data-tab="customers" class="${tab === "customers" ? "btn-primary" : "btn-secondary"}">${esc(t("customers"))}</button>
          <button type="button" data-tab="suppliers" class="${tab === "suppliers" ? "btn-primary" : "btn-secondary"}">${esc(t("suppliers"))}</button>
        </div>
        <div data-tab-body></div>
      </div>
    `;

    container.querySelectorAll<HTMLElement>("[data-tab]").forEach((btn) => {
      btn.addEventListener("click", () => {
        tab = btn.dataset.tab as typeof tab;
        render();
      });
    });

    const body = container.querySelector<HTMLElement>("[data-tab-body]")!;
    if (tab === "customers") mountCustomers(body);
    else mountSuppliers(body);
  }

  render();
}

function mountCustomers(container: HTMLElement): void {
  const table = createDataTable<CustomerDto>({
    container,
    columns: [
      { key: "code", label: t("code"), sortKey: "code", render: (r) => `<span class="font-mono text-xs">${esc(r.code)}</span>` },
      { key: "nameAr", label: t("nameAr"), sortKey: "namear", render: (r) => esc(r.nameAr) },
      { key: "nameEn", label: t("nameEn"), render: (r) => esc(r.nameEn) },
      { key: "phone", label: t("phone"), render: (r) => esc(r.phone || "-") },
      { key: "area", label: t("area"), render: (r) => `${esc(localizedName(r.cityNameAr, r.cityNameEn))} / ${esc(localizedName(r.areaNameAr, r.areaNameEn))}` },
      {
        key: "salesRep",
        label: t("salesRep"),
        render: (r) => {
          const repName = (r.salesRepresentativeNameAr || r.salesRepresentativeNameEn)
            ? esc(localizedName(r.salesRepresentativeNameAr || "", r.salesRepresentativeNameEn || ""))
            : `<span class="text-danger text-xs font-semibold">${esc(t("salesRepRequired"))}</span>`;
          return `
            <div class="flex items-center justify-between gap-1">
              <span>${repName}</span>
              <button type="button" data-rep-hist="${r.id}" class="rounded p-1 text-primary hover:bg-primary-soft/50 hover:underline" title="${esc(t("repHistory"))}">
                <svg class="h-3.5 w-3.5" fill="none" stroke="currentColor" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M12 8v4l3 3m6-3a9 9 0 11-18 0 9 9 0 0118 0z" /></svg>
              </button>
            </div>
          `;
        }
      },
      {
        key: "creditLimit",
        label: t("creditLimit"),
        sortKey: "creditlimit",
        render: (r) => (r.hasUnlimitedCredit ? `<span class="text-primary font-medium">${esc(t("unlimitedCredit"))}</span>` : r.creditLimit.toFixed(2))
      },
      { key: "status", label: t("status"), render: (r) => statusBadge(r.isActive) }
    ],
    fetchPage: (p) => bridge.get<PagedResult<CustomerDto>>(`api/v1/customers${toQueryString(p)}`),
    onAdd: () => void openCustomerModal(undefined, () => table.reload()),
    onEdit: (row) => void openCustomerModal(row, () => table.reload()),
    onDelete: (row) =>
      confirmDelete(async () => {
        await bridge.delete(`api/v1/customers/${row.id}`);
        showToast(t("deletedSuccess"));
        table.reload();
      }),
    onExportExcel: async (search, isActive) => {
      await bridge.exportFile(`api/v1/customers/export/excel${toQueryString({ search, isActive })}`);
    },
    onExportPdf: async (search, isActive) => {
      await bridge.exportFile(`api/v1/customers/export/pdf${toQueryString({ search, isActive, isRtl: isRtl() })}`);
    }
  });

  container.addEventListener("click", (e) => {
    const btn = (e.target as HTMLElement).closest<HTMLElement>("[data-rep-hist]");
    if (btn) {
      const customerId = Number(btn.dataset.repHist);
      if (customerId) void openRepHistoryModal(customerId);
    }
  });
}

async function openRepHistoryModal(customerId: number): Promise<void> {
  try {
    const history = await bridge.get<CustomerSalesRepresentativeAssignmentDto[]>(`api/v1/customers/${customerId}/rep-history`);
    openModal({
      title: t("repHistory"),
      maxWidthClass: "max-w-3xl",
      bodyHtml: `
        <div class="space-y-4">
          ${history.length === 0
            ? `<div class="p-6 text-center text-ink-muted text-sm">${esc(t("empty"))}</div>`
            : `
            <div class="overflow-x-auto rounded-lg border border-border">
              <table class="w-full text-start text-xs">
                <thead class="bg-surface-muted border-b border-border text-ink-secondary">
                  <tr>
                    <th class="px-3 py-2 text-start">${esc(t("salesRep"))}</th>
                    <th class="px-3 py-2 text-start">${esc(t("assignedAt"))}</th>
                    <th class="px-3 py-2 text-start">${esc(t("assignedBy"))}</th>
                    <th class="px-3 py-2 text-start">${esc(t("endedAt"))}</th>
                    <th class="px-3 py-2 text-start">${esc(t("endedBy"))}</th>
                    <th class="px-3 py-2 text-start">${esc(t("status"))}</th>
                    <th class="px-3 py-2 text-start">${esc(t("notes"))}</th>
                  </tr>
                </thead>
                <tbody class="divide-y divide-border bg-surface">
                  ${history.map((h) => `
                    <tr class="${h.isCurrent ? "bg-primary-soft/20 font-medium" : ""}">
                      <td class="px-3 py-2"><span class="font-mono text-ink-muted me-1">${esc(h.salesRepresentativeCode)}</span>${esc(localizedName(h.salesRepresentativeNameAr, h.salesRepresentativeNameEn))}</td>
                      <td class="px-3 py-2 text-ink-secondary">${new Date(h.assignedAtUtc).toLocaleString()}</td>
                      <td class="px-3 py-2 text-ink-secondary">${esc(h.assignedBy)}</td>
                      <td class="px-3 py-2 text-ink-secondary">${h.endedAtUtc ? new Date(h.endedAtUtc).toLocaleString() : "-"}</td>
                      <td class="px-3 py-2 text-ink-secondary">${esc(h.endedBy || "-")}</td>
                      <td class="px-3 py-2">
                        ${h.isCurrent
                          ? `<span class="rounded-full bg-success-soft px-2 py-0.5 text-xs text-success font-semibold">${esc(t("currentRep"))}</span>`
                          : `<span class="rounded-full bg-surface-muted px-2 py-0.5 text-xs text-ink-muted">${esc(t("inactive"))}</span>`}
                      </td>
                      <td class="px-3 py-2 text-ink-muted">${esc(h.notes || "-")}</td>
                    </tr>
                  `).join("")}
                </tbody>
              </table>
            </div>
            `
          }
        </div>
      `
    });
  } catch (err) {
    showToast(formatApiError(err), "error");
  }
}

async function openCustomerModal(existing: CustomerDto | undefined, onSaved: () => void): Promise<void> {
  const [areas, reps] = await Promise.all([
    bridge.get<PagedResult<AreaDto>>("api/v1/areas?pageSize=100&isActive=true"),
    bridge.get<PagedResult<SalesRepresentativeDto>>("api/v1/sales-representatives?pageSize=100&isActive=true")
  ]);
  openModal({
    title: `${existing ? t("edit") : t("addNew")} - ${t("customers")}`,
    maxWidthClass: "max-w-2xl",
    bodyHtml: `
      <form data-form class="space-y-4">
        <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div>
            <label class="label-text">${esc(t("code"))} *</label>
            <input name="code" required class="input-field" value="${esc(existing?.code)}" />
          </div>
          <div>
            <label class="label-text">${esc(t("area"))} *</label>
            <select name="areaId" required class="input-field">
              ${areas.items
                .map(
                  (a) =>
                    `<option value="${a.id}" ${a.id === existing?.areaId ? "selected" : ""}>${esc(localizedName(a.countryNameAr, a.countryNameEn))} / ${esc(localizedName(a.cityNameAr, a.cityNameEn))} / ${esc(localizedName(a.nameAr, a.nameEn))}</option>`
                )
                .join("")}
            </select>
          </div>
        </div>
        <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div>
            <div class="flex items-center justify-between mb-1">
              <label class="label-text">${esc(t("salesRep"))} *</label>
              ${existing ? `<button type="button" data-view-rep-hist class="text-xs text-primary hover:underline">${esc(t("repHistory"))}</button>` : ""}
            </div>
            <select name="salesRepresentativeId" required class="input-field">
              <option value="">${esc(t("selectSalesRep"))}</option>
              ${reps.items
                .map(
                  (r) =>
                    `<option value="${r.id}" ${r.id === existing?.salesRepresentativeId ? "selected" : ""}>${esc(r.code)} - ${esc(localizedName(r.nameAr, r.nameEn))}</option>`
                )
                .join("")}
            </select>
          </div>
          <div>
            <label class="label-text">${esc(t("address"))}</label>
            <input name="detailedAddress" class="input-field" value="${esc(existing?.detailedAddress)}" />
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
            <label class="label-text">${esc(t("phone"))}</label>
            <input name="phone" class="input-field" placeholder="${esc(egyptianPhonePlaceholder())}" value="${esc(existing?.phone)}" />
          </div>
          <div>
            <label class="label-text">${esc(t("email"))}</label>
            <input name="email" type="email" class="input-field" value="${esc(existing?.email)}" />
          </div>
        </div>
        <div class="grid grid-cols-1 md:grid-cols-2 gap-4 items-center">
          <div>
            <label class="label-text">${esc(t("creditLimit"))}</label>
            <input name="creditLimit" type="number" step="0.01" min="0" class="input-field" value="${existing?.creditLimit ?? 0}" />
          </div>
          <label class="inline-flex items-center gap-2 text-sm text-ink pt-5">
            <input type="checkbox" name="hasUnlimitedCredit" ${existing?.hasUnlimitedCredit ? "checked" : ""} class="h-4 w-4 rounded border-border text-primary" />
            ${esc(t("unlimitedCredit"))}
          </label>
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
      const form = el.querySelector<HTMLFormElement>("[data-form]")!;
      const unlimitedBox = form.querySelector<HTMLInputElement>('input[name="hasUnlimitedCredit"]')!;
      const limitInput = form.querySelector<HTMLInputElement>('input[name="creditLimit"]')!;
      const syncLimit = () => {
        limitInput.disabled = unlimitedBox.checked;
        if (unlimitedBox.checked) limitInput.value = "0";
      };
      unlimitedBox.addEventListener("change", syncLimit);
      syncLimit();

      if (existing) {
        el.querySelector("[data-view-rep-hist]")?.addEventListener("click", () => {
          void openRepHistoryModal(existing.id);
        });
      }

      form.addEventListener("submit", async (e) => {
        e.preventDefault();
        const fd = new FormData(form);
        const salesRepId = Number(fd.get("salesRepresentativeId"));
        if (!salesRepId || salesRepId <= 0) {
          showToast(t("salesRepRequired"), "error");
          return;
        }

        const phoneVal = String(fd.get("phone") || "").trim() || null;
        if (!isValidEgyptianPhone(phoneVal)) {
          showToast(egyptianPhoneErrorMessage(), "error");
          return;
        }

        const unlimited = fd.get("hasUnlimitedCredit") === "on";
        const payload = {
          code: String(fd.get("code") || "").trim(),
          nameAr: String(fd.get("nameAr") || "").trim(),
          nameEn: String(fd.get("nameEn") || "").trim(),
          phone: phoneVal,
          email: String(fd.get("email") || "").trim() || null,
          areaId: Number(fd.get("areaId")),
          salesRepresentativeId: salesRepId,
          detailedAddress: String(fd.get("detailedAddress") || "").trim() || null,
          hasUnlimitedCredit: unlimited,
          creditLimit: unlimited ? 0 : Number(fd.get("creditLimit") || 0),
          isActive: fd.get("isActive") === "on",
          rowVersion: existing?.rowVersion
        };
        if (existing && existing.isActive && !payload.isActive) {
          try {
            const balRes = await bridge.get<{ summary: { totalClosingBalance: number } }>(
              `api/v1/reports/party-balances?partyType=Customer&partyId=${existing.id}`
            );
            const outstanding = Number(balRes?.summary?.totalClosingBalance ?? 0);
            if (outstanding !== 0) {
              const msg = getLang() === "ar"
                ? `تنبيه: هذا العميل لديه رصيد مستحق قدره ${outstanding.toFixed(2)}. هل تريد المتابعة وإيقاف العميل؟ (ستظل التحصيلات والمرتجعات مسموحة)`
                : `Warning: This customer has an outstanding balance of ${outstanding.toFixed(2)}. Proceed with deactivating? (Collections and returns remain allowed.)`;
              if (!window.confirm(msg)) return;
            }
          } catch {
            // proceed if balance check fails
          }
        }
        try {
          if (existing) await bridge.put(`api/v1/customers/${existing.id}`, payload);
          else await bridge.post("api/v1/customers", payload);
          showToast(t("savedSuccess"));
          close();
          onSaved();
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });
    }
  });
}

function mountSuppliers(container: HTMLElement): void {
  const table = createDataTable<SupplierDto>({
    container,
    columns: [
      { key: "code", label: t("code"), sortKey: "code", render: (r) => `<span class="font-mono text-xs">${esc(r.code)}</span>` },
      { key: "nameAr", label: t("nameAr"), sortKey: "namear", render: (r) => esc(r.nameAr) },
      { key: "nameEn", label: t("nameEn"), render: (r) => esc(r.nameEn) },
      { key: "phone", label: t("phone"), render: (r) => esc(r.phone || "-") },
      { key: "area", label: t("area"), render: (r) => `${esc(localizedName(r.cityNameAr, r.cityNameEn))} / ${esc(localizedName(r.areaNameAr, r.areaNameEn))}` },
      { key: "status", label: t("status"), render: (r) => statusBadge(r.isActive) }
    ],
    fetchPage: (p) => bridge.get<PagedResult<SupplierDto>>(`api/v1/suppliers${toQueryString(p)}`),
    onAdd: () => void openSupplierModal(undefined, () => table.reload()),
    onEdit: (row) => void openSupplierModal(row, () => table.reload()),
    onDelete: (row) =>
      confirmDelete(async () => {
        await bridge.delete(`api/v1/suppliers/${row.id}`);
        showToast(t("deletedSuccess"));
        table.reload();
      }),
    onExportExcel: async (search, isActive) => {
      await bridge.exportFile(`api/v1/suppliers/export/excel${toQueryString({ search, isActive })}`);
    },
    onExportPdf: async (search, isActive) => {
      await bridge.exportFile(`api/v1/suppliers/export/pdf${toQueryString({ search, isActive, isRtl: isRtl() })}`);
    }
  });
}

async function openSupplierModal(existing: SupplierDto | undefined, onSaved: () => void): Promise<void> {
  const areas = await bridge.get<PagedResult<AreaDto>>("api/v1/areas?pageSize=100&isActive=true");
  openModal({
    title: `${existing ? t("edit") : t("addNew")} - ${t("suppliers")}`,
    maxWidthClass: "max-w-2xl",
    bodyHtml: `
      <form data-form class="space-y-4">
        <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div>
            <label class="label-text">${esc(t("code"))} *</label>
            <input name="code" required class="input-field" value="${esc(existing?.code)}" />
          </div>
          <div>
            <label class="label-text">${esc(t("area"))} *</label>
            <select name="areaId" required class="input-field">
              ${areas.items
                .map(
                  (a) =>
                    `<option value="${a.id}" ${a.id === existing?.areaId ? "selected" : ""}>${esc(localizedName(a.countryNameAr, a.countryNameEn))} / ${esc(localizedName(a.cityNameAr, a.cityNameEn))} / ${esc(localizedName(a.nameAr, a.nameEn))}</option>`
                )
                .join("")}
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
        <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div>
            <label class="label-text">${esc(t("phone"))}</label>
            <input name="phone" class="input-field" placeholder="${esc(egyptianPhonePlaceholder())}" value="${esc(existing?.phone)}" />
          </div>
          <div>
            <label class="label-text">${esc(t("email"))}</label>
            <input name="email" type="email" class="input-field" value="${esc(existing?.email)}" />
          </div>
        </div>
        <div>
          <label class="label-text">${esc(t("address"))}</label>
          <input name="detailedAddress" class="input-field" value="${esc(existing?.detailedAddress)}" />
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
      const form = el.querySelector<HTMLFormElement>("[data-form]")!;
      form.addEventListener("submit", async (e) => {
        e.preventDefault();
        const fd = new FormData(form);
        const phoneVal = String(fd.get("phone") || "").trim() || null;
        if (!isValidEgyptianPhone(phoneVal)) {
          showToast(egyptianPhoneErrorMessage(), "error");
          return;
        }
        const payload = {
          code: String(fd.get("code") || "").trim(),
          nameAr: String(fd.get("nameAr") || "").trim(),
          nameEn: String(fd.get("nameEn") || "").trim(),
          phone: phoneVal,
          email: String(fd.get("email") || "").trim() || null,
          areaId: Number(fd.get("areaId")),
          detailedAddress: String(fd.get("detailedAddress") || "").trim() || null,
          isActive: fd.get("isActive") === "on",
          rowVersion: existing?.rowVersion
        };
        if (existing && existing.isActive && !payload.isActive) {
          try {
            const balRes = await bridge.get<{ summary: { totalClosingBalance: number } }>(
              `api/v1/reports/party-balances?partyType=Supplier&partyId=${existing.id}`
            );
            const outstanding = Number(balRes?.summary?.totalClosingBalance ?? 0);
            if (outstanding !== 0) {
              const msg = getLang() === "ar"
                ? `تنبيه: هذا المورد لديه رصيد مستحق قدره ${outstanding.toFixed(2)}. هل تريد المتابعة وإيقاف المورد؟ (ستظل المدفوعات والمرتجعات مسموحة)`
                : `Warning: This supplier has an outstanding balance of ${outstanding.toFixed(2)}. Proceed with deactivating? (Payments and returns remain allowed.)`;
              if (!window.confirm(msg)) return;
            }
          } catch {
            // proceed if balance check fails
          }
        }
        try {
          if (existing) await bridge.put(`api/v1/suppliers/${existing.id}`, payload);
          else await bridge.post("api/v1/suppliers", payload);
          showToast(t("savedSuccess"));
          close();
          onSaved();
        } catch (err) {
          showToast(formatApiError(err), "error");
        }
      });
    }
  });
}

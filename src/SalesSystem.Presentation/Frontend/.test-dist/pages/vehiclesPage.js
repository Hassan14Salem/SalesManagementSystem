import { bridge, formatApiError, toQueryString } from "../bridge/apiClient";
import { confirmDelete, createDataTable, esc, openModal, renderStatusBadge, showToast, statusBadge } from "../components/ui";
import { localizedName, t } from "../i18n/translations";
import { formatCurrencyPreview, toLocalIsoDate } from "../state/runtimeSettings";
import { VehicleExpenseCategoryType, VehicleStatus, WeeklyCustodyStatus } from "../types";
export function renderVehiclesPage(container) {
    let activeTab = "vehicles";
    function render() {
        container.innerHTML = `
      <div class="space-y-4">
        <div class="flex flex-wrap items-center justify-between gap-3 border-b border-border pb-3">
          <div class="flex flex-wrap gap-2">
            <button type="button" data-vtab="vehicles" class="${activeTab === "vehicles" ? "btn-primary" : "btn-secondary"} min-h-[36px] text-xs sm:text-sm">${esc(t("vehicles"))}</button>
            <button type="button" data-vtab="custodies" class="${activeTab === "custodies" ? "btn-primary" : "btn-secondary"} min-h-[36px] text-xs sm:text-sm">${esc(t("weeklyCustodies"))}</button>
            <button type="button" data-vtab="expenses" class="${activeTab === "expenses" ? "btn-primary" : "btn-secondary"} min-h-[36px] text-xs sm:text-sm">${esc(t("vehicleExpenses"))}</button>
            <button type="button" data-vtab="odometer" class="${activeTab === "odometer" ? "btn-primary" : "btn-secondary"} min-h-[36px] text-xs sm:text-sm">${esc(t("odometerLogs"))}</button>
            <button type="button" data-vtab="reports" class="${activeTab === "reports" ? "btn-primary" : "btn-secondary"} min-h-[36px] text-xs sm:text-sm">${esc(t("fleetReport"))}</button>
          </div>
        </div>
        <div data-vtab-host></div>
      </div>
    `;
        container.querySelectorAll("[data-vtab]").forEach((btn) => {
            btn.addEventListener("click", () => {
                activeTab = btn.dataset.vtab;
                render();
            });
        });
        const host = container.querySelector("[data-vtab-host]");
        if (activeTab === "vehicles")
            mountVehicles(host);
        else if (activeTab === "custodies")
            mountCustodies(host);
        else if (activeTab === "expenses")
            mountExpenses(host);
        else if (activeTab === "odometer")
            void mountOdometer(host);
        else
            void mountReports(host);
    }
    render();
}
// -------------------------------------------------------------
// TAB 1: VEHICLES
// -------------------------------------------------------------
function mountVehicles(container) {
    const table = createDataTable({
        container,
        columns: [
            { key: "plateNumber", label: t("plateNumber"), sortKey: "platenumber", render: (r) => `<span class="font-bold text-primary">${esc(r.plateNumber)}</span>` },
            { key: "make", label: t("make"), sortKey: "make", render: (r) => `${esc(r.make)} ${esc(r.model)} (${r.manufacturingYear})` },
            { key: "odometer", label: t("currentOdometer"), render: (r) => `<span class="font-mono text-xs">${r.currentOdometerReading.toLocaleString()} km</span>` },
            { key: "target", label: t("weeklyCustodyTarget"), render: (r) => formatCurrencyPreview(r.weeklyCustodyTarget) },
            {
                key: "responsible",
                label: t("currentResponsiblePerson"),
                render: (r) => {
                    if (!r.currentResponsiblePersonNameAr)
                        return `<span class="text-xs text-ink-muted">غير محدد</span>`;
                    const name = localizedName(r.currentResponsiblePersonNameAr, r.currentResponsiblePersonNameEn || "");
                    return `<span class="font-medium text-xs">${esc(name)}</span>`;
                }
            },
            { key: "status", label: t("status"), render: (r) => statusBadge(r.status === VehicleStatus.Active) },
            {
                key: "assign",
                label: "",
                render: (r) => `
          <div class="flex items-center justify-end gap-1">
            <button type="button" class="btn-secondary min-h-[28px] px-2 text-xs" data-assign-btn="${r.id}">${esc(t("assignVehicle"))}</button>
            <button type="button" class="btn-secondary min-h-[28px] px-2 text-xs" data-detail-btn="${r.id}">${esc(t("view"))}</button>
          </div>
        `
            }
        ],
        fetchPage: (p) => bridge.get(`api/v1/vehicles${toQueryString(p)}`),
        onAdd: () => void openVehicleModal(undefined, () => table.reload()),
        onEdit: (row) => void openVehicleModal(row, () => table.reload()),
        onDelete: (row) => confirmDelete(async () => {
            await bridge.delete(`api/v1/vehicles/${row.id}`);
            showToast(t("deletedSuccess"));
            table.reload();
        })
    });
    container.addEventListener("click", (e) => {
        const target = e.target;
        const assignId = target.getAttribute("data-assign-btn");
        if (assignId) {
            void openAssignModal(Number(assignId), () => table.reload());
            return;
        }
        const detailId = target.getAttribute("data-detail-btn");
        if (detailId) {
            void openDetailModal(Number(detailId), () => table.reload());
        }
    });
}
function openVehicleModal(existing, onSaved) {
    openModal({
        title: existing ? `${t("edit")} - ${existing.plateNumber}` : `${t("addNew")} - ${t("vehicles")}`,
        bodyHtml: `
      <form data-form class="space-y-3">
        <div class="grid grid-cols-1 sm:grid-cols-2 gap-3">
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("plateNumber"))} *</label>
            <input type="text" name="plateNumber" value="${esc(existing?.plateNumber ?? "")}" required class="input-field" placeholder="e.g. أ ب ج 123" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("make"))} *</label>
            <input type="text" name="make" value="${esc(existing?.make ?? "")}" required class="input-field" placeholder="Toyota" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("model"))} *</label>
            <input type="text" name="model" value="${esc(existing?.model ?? "")}" required class="input-field" placeholder="Hilux" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("manufacturingYear"))} *</label>
            <input type="number" name="manufacturingYear" value="${existing?.manufacturingYear ?? new Date().getFullYear()}" required class="input-field" />
          </div>
          ${!existing
            ? `
                <div>
                  <label class="block text-xs font-medium mb-1">${esc(t("initialOdometer"))} (KM) *</label>
                  <input type="number" step="0.01" name="initialOdometerReading" value="0" required class="input-field" />
                </div>
              `
            : ""}
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("weeklyCustodyTarget"))} *</label>
            <input type="number" step="0.01" name="weeklyCustodyTarget" value="${existing?.weeklyCustodyTarget ?? 1000}" required class="input-field" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("chassisNumber"))}</label>
            <input type="text" name="chassisNumber" value="${esc(existing?.chassisNumber ?? "")}" class="input-field" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("engineNumber"))}</label>
            <input type="text" name="engineNumber" value="${esc(existing?.engineNumber ?? "")}" class="input-field" />
          </div>
          ${existing
            ? `
                <div>
                  <label class="block text-xs font-medium mb-1">${esc(t("status"))}</label>
                  <select name="status" class="input-field">
                    <option value="1" ${existing.status === 1 ? "selected" : ""}>${esc(t("active"))}</option>
                    <option value="2" ${existing.status === 2 ? "selected" : ""}>${esc(t("inactive"))}</option>
                    <option value="3" ${existing.status === 3 ? "selected" : ""}>تحت الصيانة</option>
                    <option value="4" ${existing.status === 4 ? "selected" : ""}>خارج الخدمة</option>
                  </select>
                </div>
              `
            : ""}
        </div>
        <div>
          <label class="block text-xs font-medium mb-1">${esc(t("notes"))}</label>
          <textarea name="notes" rows="2" class="input-field">${esc(existing?.notes ?? "")}</textarea>
        </div>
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
                        plateNumber: String(fd.get("plateNumber") || "").trim(),
                        make: String(fd.get("make") || "").trim(),
                        model: String(fd.get("model") || "").trim(),
                        manufacturingYear: Number(fd.get("manufacturingYear")),
                        weeklyCustodyTarget: Number(fd.get("weeklyCustodyTarget")),
                        status: Number(fd.get("status")),
                        notes: String(fd.get("notes") || "").trim() || null,
                        rowVersion: existing.rowVersion
                    };
                    try {
                        await bridge.put(`api/v1/vehicles/${existing.id}`, payload);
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
                        plateNumber: String(fd.get("plateNumber") || "").trim(),
                        make: String(fd.get("make") || "").trim(),
                        model: String(fd.get("model") || "").trim(),
                        manufacturingYear: Number(fd.get("manufacturingYear")),
                        initialOdometerReading: Number(fd.get("initialOdometerReading") || 0),
                        weeklyCustodyTarget: Number(fd.get("weeklyCustodyTarget") || 1000),
                        chassisNumber: String(fd.get("chassisNumber") || "").trim() || null,
                        engineNumber: String(fd.get("engineNumber") || "").trim() || null,
                        notes: String(fd.get("notes") || "").trim() || null
                    };
                    try {
                        await bridge.post("api/v1/vehicles", payload);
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
async function openAssignModal(vehicleId, onSaved) {
    let v;
    let salesReps = [];
    let employees = [];
    let activeCustody;
    try {
        const [vehicleRes, repsRes, empsRes, custRes] = await Promise.all([
            bridge.get(`api/v1/vehicles/${vehicleId}`),
            bridge.get("api/v1/sales-representatives?pageSize=100&isActive=true"),
            bridge.get("api/v1/employees?pageSize=100&isActive=true"),
            bridge.get(`api/v1/vehicle-custodies?vehicleId=${vehicleId}&status=${WeeklyCustodyStatus.Active}&pageSize=1`)
        ]);
        v = vehicleRes;
        salesReps = repsRes.items || [];
        employees = empsRes.items || [];
        activeCustody = (custRes.items || [])[0];
    }
    catch (err) {
        showToast(formatApiError(err), "error");
        return;
    }
    const todayStr = toLocalIsoDate();
    openModal({
        title: activeCustody ? `${t("handoverCustody")} - ${v.plateNumber}` : `${t("assignVehicle")} - ${v.plateNumber}`,
        bodyHtml: `
      <form data-form class="space-y-3">
        <div class="bg-surface-muted p-2.5 rounded-control text-xs space-y-1">
          <div><strong>السيارة:</strong> ${esc(v.plateNumber)} (${esc(v.make)} ${esc(v.model)})</div>
          <div><strong>العداد الحالي:</strong> ${v.currentOdometerReading.toLocaleString()} km</div>
          ${v.currentResponsiblePersonNameAr || v.currentResponsiblePersonNameEn ? `<div class="text-ink-secondary">المسؤول الحالي: ${esc(localizedName(v.currentResponsiblePersonNameAr || "-", v.currentResponsiblePersonNameEn || "-"))} (سيتم إنهاء تسليمه تلقائياً)</div>` : ""}
        </div>

        ${activeCustody ? `
          <div class="bg-amber-50 border border-amber-300 p-2.5 rounded-control text-xs text-amber-900 space-y-1.5">
            <div class="font-bold">⚠️ توجد عهدة نشطة مفتوحة (#${activeCustody.id})</div>
            <div>صافي الرصيد المتبقي الحالي: <strong>${formatCurrencyPreview(activeCustody.liveRemainingBalance ?? activeCustody.totalAvailableFunds)}</strong> (من أصل ${formatCurrencyPreview(activeCustody.totalAvailableFunds)})</div>
            <label class="flex items-start gap-2 cursor-pointer pt-1">
              <input type="checkbox" name="handoverOpenCustody" checked class="checkbox mt-0.5" />
              <span class="font-medium">${esc(t("confirmOpenCustodyHandover"))}</span>
            </label>
          </div>
        ` : ""}

        <div class="grid grid-cols-1 sm:grid-cols-2 gap-3">
          <div>
            <label class="block text-xs font-medium mb-1">نوع المسؤول *</label>
            <select name="responsibleType" class="input-field">
              <option value="1">${esc(t("salesReps"))}</option>
              <option value="2">${esc(t("navEmployees"))}</option>
            </select>
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">اسم المسؤول *</label>
            <select name="responsiblePersonId" required class="input-field"></select>
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">تاريخ التسليم *</label>
            <input type="date" name="assignmentStartDate" value="${todayStr}" required class="input-field" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">العداد عند التسليم (KM) *</label>
            <input type="number" step="0.01" name="odometerAtHandover" value="${v.currentOdometerReading}" required class="input-field" />
          </div>
        </div>

        <div>
          <label class="block text-xs font-medium mb-1">${esc(t("conditionAtHandover"))}</label>
          <input type="text" name="condition" class="input-field" placeholder="حالة السيارة عند الاستلام والتسليم..." />
        </div>

        <div>
          <label class="block text-xs font-medium mb-1">${esc(t("notes"))}</label>
          <input type="text" name="notes" class="input-field" />
        </div>

        <div class="flex justify-end gap-2 pt-2 border-t border-border">
          <button type="button" data-close class="btn-secondary">${esc(t("cancel"))}</button>
          <button type="submit" class="btn-primary">${activeCustody ? esc(t("handoverCustody")) : "تسليم السيارة"}</button>
        </div>
      </form>
    `,
        onMount: (el, close) => {
            el.querySelector("[data-close]")?.addEventListener("click", close);
            const form = el.querySelector("[data-form]");
            const typeSelect = form.querySelector('[name="responsibleType"]');
            const personSelect = form.querySelector('[name="responsiblePersonId"]');
            const syncPersons = () => {
                const isRep = typeSelect.value === "1";
                personSelect.innerHTML = "";
                const list = isRep ? salesReps : employees;
                if (list.length === 0) {
                    const opt = document.createElement("option");
                    opt.value = "";
                    opt.textContent = isRep ? "لا يوجد مناديب مبيعات نشطين" : "لا يوجد موظفين نشطين مسجلين";
                    personSelect.appendChild(opt);
                    return;
                }
                if (isRep) {
                    salesReps.forEach(r => {
                        const opt = document.createElement("option");
                        opt.value = String(r.id);
                        opt.textContent = `${localizedName(r.nameAr, r.nameEn)} (${r.code})`;
                        personSelect.appendChild(opt);
                    });
                }
                else {
                    employees.forEach(e => {
                        const opt = document.createElement("option");
                        opt.value = String(e.id);
                        opt.textContent = `${localizedName(e.nameAr, e.nameEn)} (${e.jobTitle || ""})`;
                        personSelect.appendChild(opt);
                    });
                }
            };
            if (v.currentAssignment) {
                typeSelect.value = v.currentAssignment.responsiblePersonType === 2 ? "2" : "1";
            }
            typeSelect.addEventListener("change", syncPersons);
            syncPersons();
            if (v.currentAssignment && v.currentAssignment.responsiblePersonId) {
                personSelect.value = String(v.currentAssignment.responsiblePersonId);
            }
            form.addEventListener("submit", async (e) => {
                e.preventDefault();
                const fd = new FormData(form);
                const personId = Number(fd.get("responsiblePersonId"));
                if (!personId) {
                    showToast("يرجى اختيار المسؤول أولاً من القائمة", "warning");
                    return;
                }
                if (activeCustody) {
                    const confirmed = form.querySelector('[name="handoverOpenCustody"]')?.checked;
                    if (!confirmed) {
                        showToast(t("confirmOpenCustodyHandover"), "warning");
                        return;
                    }
                    const handoverReq = {
                        weeklyCustodyId: activeCustody.id,
                        newResponsiblePersonType: Number(fd.get("responsibleType")),
                        newResponsiblePersonId: personId,
                        handoverDate: String(fd.get("assignmentStartDate")),
                        odometerAtHandover: Number(fd.get("odometerAtHandover")),
                        vehicleConditionAtHandover: String(fd.get("condition") || "").trim() || null,
                        notes: String(fd.get("notes") || "").trim() || null,
                        rowVersion: activeCustody.rowVersion
                    };
                    try {
                        await bridge.post("api/v1/vehicle-custodies/handover", handoverReq);
                        showToast("تم تسليم السيارة والعهدة المفتوحة للمسؤول الجديد بنجاح");
                        close();
                        onSaved();
                    }
                    catch (err) {
                        showToast(formatApiError(err), "error");
                    }
                    return;
                }
                const req = {
                    vehicleId: v.id,
                    responsiblePersonType: Number(fd.get("responsibleType")),
                    responsiblePersonId: personId,
                    assignmentStartDate: String(fd.get("assignmentStartDate")),
                    odometerAtHandover: Number(fd.get("odometerAtHandover")),
                    vehicleConditionAtHandover: String(fd.get("condition") || "").trim() || null,
                    notes: String(fd.get("notes") || "").trim() || null
                };
                try {
                    await bridge.post("api/v1/vehicles/assignments", req);
                    showToast("تم تسليم السيارة للمسؤول بنجاح");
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
async function openDetailModal(vehicleId, onSaved) {
    let v;
    try {
        v = await bridge.get(`api/v1/vehicles/${vehicleId}`);
    }
    catch (err) {
        showToast(formatApiError(err), "error");
        return;
    }
    openModal({
        title: `تفاصيل السيارة - ${v.plateNumber}`,
        bodyHtml: `
      <div class="space-y-3">
        <div class="grid grid-cols-2 sm:grid-cols-4 gap-2 bg-surface-muted p-2.5 rounded-control text-xs">
          <div><span class="text-ink-muted block">${esc(t("plateNumber"))}</span><strong class="text-primary">${esc(v.plateNumber)}</strong></div>
          <div><span class="text-ink-muted block">${esc(t("make"))}</span>${esc(v.make)} ${esc(v.model)}</div>
          <div><span class="text-ink-muted block">${esc(t("currentOdometer"))}</span><span class="font-mono">${v.currentOdometerReading.toLocaleString()} km</span></div>
          <div><span class="text-ink-muted block">${esc(t("activeCustodyBalance"))}</span><strong class="text-emerald-600">${formatCurrencyPreview(v.activeCustodyBalance)}</strong></div>
        </div>

        <div class="card p-3 space-y-1 text-xs">
          <div class="flex items-center justify-between pb-1 border-b border-border">
            <span class="font-bold text-ink">المسؤول الحالي</span>
            ${v.currentAssignment ? `<button type="button" data-end-assign class="btn-danger text-xs px-2 py-0.5">إنهاء الاستلام وإرجاع السيارة</button>` : ""}
          </div>
          ${v.currentAssignment
            ? `
                <div><strong>الاسم:</strong> ${esc(v.currentAssignment.responsiblePersonNameAr || "-")}</div>
                <div><strong>تاريخ البدء:</strong> ${v.currentAssignment.assignmentStartDate}</div>
                <div><strong>العداد عند التسليم:</strong> ${v.currentAssignment.odometerAtHandover.toLocaleString()} km</div>
                ${v.currentAssignment.vehicleConditionAtHandover ? `<div><strong>الحالة عند التسليم:</strong> ${esc(v.currentAssignment.vehicleConditionAtHandover)}</div>` : ""}
              `
            : `<div class="text-ink-muted">لا يوجد مسؤول حالي للسيارة.</div>`}
        </div>
        <div class="flex justify-end pt-2">
          <button type="button" data-close class="btn-secondary">${esc(t("cancel"))}</button>
        </div>
      </div>
    `,
        onMount: (el, close) => {
            el.querySelector("[data-close]")?.addEventListener("click", close);
            el.querySelector("[data-end-assign]")?.addEventListener("click", () => {
                if (!v.currentAssignment)
                    return;
                close();
                void openEndAssignmentModal(v.currentAssignment.id, v.currentOdometerReading, v.plateNumber, () => {
                    if (onSaved)
                        onSaved();
                });
            });
        }
    });
}
async function openEndAssignmentModal(assignmentId, currentOdo, plateNumber, onSaved) {
    const todayStr = toLocalIsoDate();
    openModal({
        title: `إنهاء استلام السيارة - ${plateNumber}`,
        bodyHtml: `
      <form data-form class="space-y-3">
        <p class="text-xs text-ink-secondary">سيتم إنهاء عهدة السيارة من المسؤول الحالي وإعادتها كسيارة بدون مسؤول في الشركة.</p>
        <div class="grid grid-cols-1 sm:grid-cols-2 gap-3">
          <div>
            <label class="block text-xs font-medium mb-1">تاريخ الإرجاع *</label>
            <input type="date" name="endDate" value="${todayStr}" required class="input-field" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">العداد عند الإرجاع (KM) *</label>
            <input type="number" step="0.01" name="odometerAtReturn" value="${currentOdo}" required class="input-field" />
          </div>
        </div>
        <div>
          <label class="block text-xs font-medium mb-1">حالة السيارة عند الإرجاع</label>
          <input type="text" name="condition" class="input-field" placeholder="حالة السيارة والملاحظات..." />
        </div>
        <div class="flex justify-end gap-2 pt-2 border-t border-border">
          <button type="button" data-close class="btn-secondary">${esc(t("cancel"))}</button>
          <button type="submit" class="btn-danger">تأكيد إنهاء الاستلام</button>
        </div>
      </form>
    `,
        onMount: (el, close) => {
            el.querySelector("[data-close]")?.addEventListener("click", close);
            const form = el.querySelector("[data-form]");
            form.addEventListener("submit", async (e) => {
                e.preventDefault();
                const fd = new FormData(form);
                const req = {
                    assignmentId,
                    endDate: String(fd.get("endDate")),
                    odometerAtReturn: Number(fd.get("odometerAtReturn")),
                    vehicleConditionAtReturn: String(fd.get("condition") || "").trim() || null
                };
                try {
                    await bridge.post("api/v1/vehicles/assignments/end", req);
                    showToast("تم إنهاء استلام السيارة بنجاح");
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
function formatUtcTimestamp(ts) {
    if (!ts)
        return "-";
    return ts.replace("T", " ").substring(0, 16) + " UTC";
}
// -------------------------------------------------------------
// TAB 2: CUSTODIES & SETTLEMENTS
// -------------------------------------------------------------
function mountCustodies(container) {
    const table = createDataTable({
        container,
        columns: [
            {
                key: "plate",
                label: t("plateNumber"),
                render: (r) => `<span class="font-bold text-primary">#${r.id} - ${esc(r.vehiclePlateNumber || "-")}</span>`
            },
            {
                key: "period",
                label: t("custodyDisbursedAt"),
                render: (r) => `
          <div class="text-xs space-y-0.5">
            <div class="font-mono">${esc(formatUtcTimestamp(r.disbursedAtUtc))}</div>
            ${r.settledAtUtc
                    ? `<div class="font-mono text-[11px] text-emerald-700">${esc(t("custodySettledAt"))}: ${esc(formatUtcTimestamp(r.settledAtUtc))}</div>`
                    : `<div class="text-[11px] text-amber-600">${esc(t("active"))}</div>`}
          </div>
        `
            },
            { key: "driver", label: t("currentResponsiblePerson"), render: (r) => esc(localizedName(r.responsiblePersonNameAr || "-", r.responsiblePersonNameEn || "-")) },
            {
                key: "disbursed",
                label: t("disbursedAmount"),
                render: (r) => `
          <div class="text-xs">
            <div>${formatCurrencyPreview(r.disbursedAmount)}</div>
            ${r.carriedForwardFromPreviousWeek > 0
                    ? `<div class="text-[11px] text-emerald-700">+ ${formatCurrencyPreview(r.carriedForwardFromPreviousWeek)} ${r.carriedForwardFromCustodyId ? `(#${r.carriedForwardFromCustodyId})` : ""}</div>`
                    : ""}
          </div>
        `
            },
            { key: "available", label: t("totalAvailableFunds"), render: (r) => `<span class="font-semibold">${formatCurrencyPreview(r.totalAvailableFunds)}</span>` },
            {
                key: "expenses",
                label: t("totalApprovedExpenses"),
                render: (r) => {
                    const val = r.status === WeeklyCustodyStatus.Active ? (r.liveApprovedExpenses ?? r.totalApprovedExpenses) : r.totalApprovedExpenses;
                    return formatCurrencyPreview(val);
                }
            },
            {
                key: "diff",
                label: t("liveRemainingCustody"),
                render: (r) => {
                    if (r.status === WeeklyCustodyStatus.Cancelled) {
                        return `<span class="text-xs text-ink-muted">${esc(t("cancelled"))}</span>`;
                    }
                    if (r.status === WeeklyCustodyStatus.Active) {
                        const rem = r.liveRemainingBalance ?? (r.totalAvailableFunds - (r.liveApprovedExpenses ?? 0));
                        if (rem > 0)
                            return `<span class="text-blue-600 font-semibold text-xs">${esc(t("liveRemainingCustody"))}: ${formatCurrencyPreview(rem)}</span>`;
                        if (rem < 0)
                            return `<span class="text-red-600 font-semibold text-xs">${esc(t("additionalOwed"))}: ${formatCurrencyPreview(Math.abs(rem))}</span>`;
                        return `<span class="text-emerald-600 font-semibold text-xs">0.00</span>`;
                    }
                    if (r.custodySupplementAmount > 0)
                        return `<span class="text-red-600 font-medium text-xs">+ ${esc(t("custodySupplement"))}: ${formatCurrencyPreview(r.custodySupplementAmount)}</span>`;
                    if (r.returnedAmount > 0)
                        return `<span class="text-blue-600 font-medium text-xs">${esc(t("custodyReturn"))}: ${formatCurrencyPreview(r.returnedAmount)}</span>`;
                    if (r.carriedForwardToNextWeekAmount > 0) {
                        return `<span class="text-emerald-600 font-medium text-xs">${esc(t("carryForwardToNext"))}: ${formatCurrencyPreview(r.carriedForwardToNextWeekAmount)}${r.consumedByCustodyId ? ` → #${r.consumedByCustodyId}` : ""}</span>`;
                    }
                    return `<span class="text-xs text-ink-muted">متوازنة (0)</span>`;
                }
            },
            {
                key: "status",
                label: t("status"),
                render: (r) => renderStatusBadge(r.status === WeeklyCustodyStatus.Active ? "inreview" : r.status === WeeklyCustodyStatus.Settled ? "approved" : "cancelled", r.status === WeeklyCustodyStatus.Active ? "نشطة" : r.status === WeeklyCustodyStatus.Settled ? "تمت التسوية" : "ملغاة")
            },
            {
                key: "actions",
                label: "",
                render: (r) => `
          <div class="flex items-center justify-end gap-1">
            ${(r.handoverCount ?? 0) > 0
                    ? `<button type="button" class="btn-secondary min-h-[28px] px-2 text-xs" data-handovers-btn="${r.id}">${esc(t("handoverHistory"))} (${r.handoverCount})</button>`
                    : ""}
            ${r.status === WeeklyCustodyStatus.Active
                    ? `<button type="button" class="btn-secondary min-h-[28px] px-2 text-xs" data-handover-btn="${r.id}" data-vehicle-id="${r.vehicleId}">${esc(t("handoverCustody"))}</button>
                   <button type="button" class="btn-primary min-h-[28px] px-2 text-xs" data-settle-btn="${r.id}">${esc(t("settleCustody"))}</button>`
                    : r.status === WeeklyCustodyStatus.Settled
                        ? `<button type="button" class="btn-danger min-h-[28px] px-2 text-xs" data-cancel-btn="${r.id}">${esc(t("cancelCustodySettlement"))}</button>`
                        : ""}
          </div>
        `
            }
        ],
        fetchPage: (p) => bridge.get(`api/v1/vehicle-custodies${toQueryString(p)}`),
        onAdd: () => void openDisburseModal(() => table.reload())
    });
    container.addEventListener("click", (e) => {
        const target = e.target;
        const handoverVehId = target.getAttribute("data-handover-btn");
        if (handoverVehId) {
            const vehId = target.getAttribute("data-vehicle-id");
            if (vehId) {
                void openAssignModal(Number(vehId), () => table.reload());
            }
            return;
        }
        const handoversCustId = target.getAttribute("data-handovers-btn");
        if (handoversCustId) {
            void openHandoversModal(Number(handoversCustId));
            return;
        }
        const settleId = target.getAttribute("data-settle-btn");
        if (settleId) {
            void openSettleModal(Number(settleId), () => table.reload());
            return;
        }
        const cancelId = target.getAttribute("data-cancel-btn");
        if (cancelId) {
            void openCancelSettlementModal(Number(cancelId), () => table.reload());
        }
    });
}
async function openHandoversModal(custodyId) {
    try {
        const list = await bridge.get(`api/v1/vehicle-custodies/${custodyId}/handovers`);
        openModal({
            title: `${t("handoverHistory")} #${custodyId}`,
            bodyHtml: `
        <div class="space-y-3">
          ${list.length === 0
                ? `<div class="text-xs text-ink-muted py-4 text-center">لا توجد عمليات تسليم مسجلة لهذه العهدة.</div>`
                : `<div class="overflow-x-auto"><table class="w-full text-xs">
                  <thead class="bg-surface-muted border-b border-border">
                    <tr>
                      <th class="px-2 py-1.5 text-start">${esc(t("handoverDate"))}</th>
                      <th class="px-2 py-1.5 text-start">${esc(t("custodyDisbursedAt"))}</th>
                      <th class="px-2 py-1.5 text-start">من</th>
                      <th class="px-2 py-1.5 text-start">إلى</th>
                      <th class="px-2 py-1.5 text-start">${esc(t("liveRemainingCustody"))}</th>
                      <th class="px-2 py-1.5 text-start">بواسطة</th>
                      <th class="px-2 py-1.5 text-start">${esc(t("notes"))}</th>
                    </tr>
                  </thead>
                  <tbody class="divide-y divide-border">
                    ${list.map(h => `
                      <tr>
                        <td class="px-2 py-1.5 font-mono">${esc(h.handoverDate)}</td>
                        <td class="px-2 py-1.5 font-mono">${esc(formatUtcTimestamp(h.handedOverAtUtc))}</td>
                        <td class="px-2 py-1.5">${esc(localizedName(h.previousResponsiblePersonNameAr || "-", h.previousResponsiblePersonNameEn || "-"))}</td>
                        <td class="px-2 py-1.5 font-semibold">${esc(localizedName(h.newResponsiblePersonNameAr || "-", h.newResponsiblePersonNameEn || "-"))}</td>
                        <td class="px-2 py-1.5">${formatCurrencyPreview(h.balanceAtHandover)}</td>
                        <td class="px-2 py-1.5 font-mono">${esc(h.handedOverBy)}</td>
                        <td class="px-2 py-1.5">${esc(h.notes || "-")}</td>
                      </tr>
                    `).join("")}
                  </tbody>
                </table></div>`}
          <div class="flex justify-end pt-2 border-t border-border">
            <button type="button" data-close class="btn-secondary">${esc(t("cancel"))}</button>
          </div>
        </div>
      `,
            onMount: (el, close) => {
                el.querySelector("[data-close]")?.addEventListener("click", close);
            }
        });
    }
    catch (err) {
        showToast(formatApiError(err), "error");
    }
}
async function openDisburseModal(onSaved) {
    const res = await bridge.get("api/v1/vehicles?pageSize=200&status=1");
    const vehicles = (res.items || []).filter(v => v.currentAssignmentId != null);
    if (vehicles.length === 0) {
        showToast("لا توجد سيارات نشطة مخصصة لمسؤولين لصرف العهدة لها.", "warning");
        return;
    }
    const todayDateStr = toLocalIsoDate();
    openModal({
        title: t("disburseCustody"),
        bodyHtml: `
      <form data-form class="space-y-3">
        <div>
          <label class="block text-xs font-medium mb-1">السيارة *</label>
          <select name="vehicleId" required class="input-field"></select>
        </div>

        <div class="grid grid-cols-1 sm:grid-cols-2 gap-3">
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("weekStartDate"))} *</label>
            <input type="date" name="weekStartDate" value="${todayDateStr}" required class="input-field" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("disbursedAmount"))} *</label>
            <input type="number" step="0.01" min="0" name="disbursedAmount" value="1000" required class="input-field" />
          </div>
        </div>

        <div data-vinfo class="bg-surface-muted p-2 rounded-control text-xs space-y-1"></div>

        <div>
          <label class="block text-xs font-medium mb-1">${esc(t("notes"))}</label>
          <input type="text" name="notes" class="input-field" />
        </div>

        <div class="flex justify-end gap-2 pt-2 border-t border-border">
          <button type="button" data-close class="btn-secondary">${esc(t("cancel"))}</button>
          <button type="submit" class="btn-primary">صرف العهدة من الخزينة</button>
        </div>
      </form>
    `,
        onMount: (el, close) => {
            el.querySelector("[data-close]")?.addEventListener("click", close);
            const form = el.querySelector("[data-form]");
            const vehicleSelect = form.querySelector('[name="vehicleId"]');
            const amountInput = form.querySelector('[name="disbursedAmount"]');
            const infoBox = form.querySelector("[data-vinfo]");
            vehicles.forEach(v => {
                const opt = document.createElement("option");
                opt.value = String(v.id);
                opt.textContent = `${v.plateNumber} (${v.currentResponsiblePersonNameAr || "-"})`;
                vehicleSelect.appendChild(opt);
            });
            const syncInfo = () => {
                const v = vehicles.find(x => x.id === Number(vehicleSelect.value));
                if (v) {
                    amountInput.value = String(v.weeklyCustodyTarget);
                    infoBox.innerHTML = `
            <div><strong>المسؤول:</strong> ${esc(v.currentResponsiblePersonNameAr || "-")}</div>
            <div><strong>العهدة الافتراضية:</strong> ${formatCurrencyPreview(v.weeklyCustodyTarget)}</div>
          `;
                }
            };
            vehicleSelect.addEventListener("change", syncInfo);
            syncInfo();
            form.addEventListener("submit", async (e) => {
                e.preventDefault();
                const fd = new FormData(form);
                const req = {
                    vehicleId: Number(fd.get("vehicleId")),
                    weekStartDate: String(fd.get("weekStartDate")),
                    disbursedAmount: Number(fd.get("disbursedAmount")),
                    notes: String(fd.get("notes") || "").trim() || null
                };
                try {
                    await bridge.post("api/v1/vehicle-custodies/disburse", req);
                    showToast("تم صرف العهدة بنجاح وتسجيل حركة الصرف بالخزينة");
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
async function openSettleModal(custodyId, onSaved) {
    const custody = await bridge.get(`api/v1/vehicle-custodies/${custodyId}`);
    const preview = await bridge.get(`api/v1/vehicle-custodies/${custodyId}/preview`);
    let actionHtml = "";
    if (preview.balanceDifference < 0) {
        const supplement = Math.abs(preview.balanceDifference);
        actionHtml = `
      <div class="bg-amber-500/10 border border-amber-500/30 p-2.5 rounded-control text-xs space-y-1">
        <div class="font-bold text-amber-700">حالة العجز: المصروفات أكبر من العهدة المتاحة</div>
        <div>سيتم صرف الفرق المستحق للمسؤول من الخزينة: <strong>${formatCurrencyPreview(supplement)}</strong> (تكملة عهدة CustodySupplement)</div>
        <input type="hidden" name="action" value="1" />
      </div>
    `;
    }
    else if (preview.balanceDifference > 0) {
        actionHtml = `
      <div class="bg-blue-500/10 border border-blue-500/30 p-2.5 rounded-control text-xs space-y-1.5">
        <div class="font-bold text-blue-700">حالة الفائض: الرصيد المتبقي = ${formatCurrencyPreview(preview.balanceDifference)}</div>
        <div>يرجى اختيار إجراء معالجة الفائض:</div>
        <label class="flex items-center gap-2 cursor-pointer">
          <input type="radio" name="action" value="2" checked class="radio" />
          <span><strong>${esc(t("carryForwardToNext"))}</strong> (الافتراضي - يُضاف لرصيد العهدة القادمة)</span>
        </label>
        <label class="flex items-center gap-2 cursor-pointer">
          <input type="radio" name="action" value="3" class="radio" />
          <span><strong>توريد نقدي للخزينة</strong> (إيداع الفرق في الخزينة كـ CustodyReturn)</span>
        </label>
      </div>
    `;
    }
    else {
        actionHtml = `
      <div class="bg-emerald-500/10 border border-emerald-500/30 p-2.5 rounded-control text-xs">
        <div class="font-bold text-emerald-700">تسوية متوازنة بالكامل: المصروفات تساوي العهدة المتاحة تماماً (الفرق = 0).</div>
        <input type="hidden" name="action" value="0" />
      </div>
    `;
    }
    openModal({
        title: `${t("settleCustody")} - ${preview.plateNumber}`,
        bodyHtml: `
      <form data-form class="space-y-3">
        <div class="bg-surface-muted p-2.5 rounded-control text-xs space-y-1">
          <div class="flex justify-between"><span>السيارة:</span><strong class="text-primary">${esc(preview.plateNumber)}</strong></div>
          <div class="flex justify-between"><span>المسؤول:</span><span>${esc(localizedName(preview.responsiblePersonNameAr || "-", preview.responsiblePersonNameEn || "-"))}</span></div>
          <div class="flex justify-between"><span>${esc(t("custodyDisbursedAt"))}:</span><span class="font-mono">${esc(formatUtcTimestamp(preview.disbursedAtUtc || custody.disbursedAtUtc))}</span></div>
          <div class="flex justify-between"><span>${esc(t("weekEndDate"))}:</span><span class="font-mono">${preview.weekEndDate}</span></div>
        </div>

        <div class="card p-2.5 space-y-1.5 border border-border text-xs">
          <div class="flex justify-between"><span>${esc(t("carriedForwardFromPrev"))}${preview.carriedForwardFromCustodyId ? ` (#${preview.carriedForwardFromCustodyId})` : ""}:</span><span>${formatCurrencyPreview(preview.carriedForwardFromPreviousWeek)}</span></div>
          <div class="flex justify-between"><span>${esc(t("disbursedAmount"))}:</span><span>${formatCurrencyPreview(preview.disbursedAmount)}</span></div>
          <div class="flex justify-between font-semibold border-t border-border pt-1"><span>${esc(t("totalAvailableFunds"))}:</span><span class="text-primary">${formatCurrencyPreview(preview.totalAvailableFunds)}</span></div>
          <div class="flex justify-between font-semibold text-red-600"><span>${esc(t("totalApprovedExpenses"))} (${preview.approvedExpensesCount}):</span><span>- ${formatCurrencyPreview(preview.totalApprovedExpenses)}</span></div>
          <div class="flex justify-between text-sm font-bold border-t border-border pt-1">
            <span>${esc(preview.balanceDifference < 0 ? t("additionalOwed") : t("liveRemainingCustody"))}:</span>
            <span class="${preview.balanceDifference < 0 ? "text-red-600" : "text-emerald-600"}">${formatCurrencyPreview(preview.balanceDifference < 0 ? Math.abs(preview.balanceDifference) : preview.balanceDifference)}</span>
          </div>
        </div>

        ${actionHtml}

        <div>
          <label class="block text-xs font-medium mb-1">${esc(t("notes"))}</label>
          <input type="text" name="notes" class="input-field" />
        </div>

        <div class="flex justify-end gap-2 pt-2 border-t border-border">
          <button type="button" data-close class="btn-secondary">${esc(t("cancel"))}</button>
          <button type="submit" class="btn-primary">اعتماد تسوية العهدة</button>
        </div>
      </form>
    `,
        onMount: (el, close) => {
            el.querySelector("[data-close]")?.addEventListener("click", close);
            const form = el.querySelector("[data-form]");
            form.addEventListener("submit", async (e) => {
                e.preventDefault();
                const fd = new FormData(form);
                const req = {
                    weeklyCustodyId: custodyId,
                    action: Number(fd.get("action")),
                    notes: String(fd.get("notes") || "").trim() || null,
                    rowVersion: custody.rowVersion
                };
                try {
                    await bridge.post("api/v1/vehicle-custodies/settle", req);
                    showToast("تمت تسوية العهدة واعتمادها بنجاح");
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
async function openCancelSettlementModal(custodyId, onSaved) {
    const custody = await bridge.get(`api/v1/vehicle-custodies/${custodyId}`);
    openModal({
        title: `${t("cancelCustodySettlement")} - ${custody.vehiclePlateNumber}`,
        bodyHtml: `
      <form data-form class="space-y-3">
        <div class="bg-red-500/10 border border-red-500/30 p-2.5 rounded-control text-xs space-y-1">
          <div class="font-bold text-red-700">تحذير إلغاء تسوية العهدة:</div>
          <div>سيتم فك ارتباط المصروفات بالعهدة مع إبقائها معتمدة، وعكس أي حركات مالية ترتبت على التسوية.</div>
        </div>

        <div>
          <label class="block text-xs font-medium mb-1">سبب الإلغاء *</label>
          <textarea name="reason" required rows="2" class="input-field" placeholder="اكتب سبب الإلغاء..."></textarea>
        </div>

        <div class="flex justify-end gap-2 pt-2 border-t border-border">
          <button type="button" data-close class="btn-secondary">${esc(t("cancel"))}</button>
          <button type="submit" class="btn-danger">تأكيد إلغاء التسوية</button>
        </div>
      </form>
    `,
        onMount: (el, close) => {
            el.querySelector("[data-close]")?.addEventListener("click", close);
            const form = el.querySelector("[data-form]");
            form.addEventListener("submit", async (e) => {
                e.preventDefault();
                const fd = new FormData(form);
                const req = {
                    weeklyCustodyId: custody.id,
                    reason: String(fd.get("reason") || "").trim(),
                    rowVersion: custody.rowVersion
                };
                try {
                    await bridge.post("api/v1/vehicle-custodies/cancel-settlement", req);
                    showToast("تم إلغاء تسوية العهدة بنجاح");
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
// -------------------------------------------------------------
// TAB 3: VEHICLE EXPENSES
// -------------------------------------------------------------
function mountExpenses(container) {
    function catName(cat) {
        switch (cat) {
            case VehicleExpenseCategoryType.Fuel: return t("fuel");
            case VehicleExpenseCategoryType.OilsAndFilters: return t("oilsAndFilters");
            case VehicleExpenseCategoryType.MaintenanceAndRepairs: return t("maintenanceAndRepairs");
            case VehicleExpenseCategoryType.Tires: return t("tires");
            case VehicleExpenseCategoryType.WashingAndCleaning: return t("washingAndCleaning");
            case VehicleExpenseCategoryType.LicensingAndInsurance: return t("licensingAndInsurance");
            case VehicleExpenseCategoryType.TrafficFines: return t("trafficFines");
            default: return "أخرى";
        }
    }
    const table = createDataTable({
        container,
        columns: [
            { key: "num", label: t("expenseNumber"), render: (r) => `<span class="font-mono font-bold text-xs text-primary">${esc(r.expenseNumber)}</span>` },
            { key: "date", label: t("docDate"), render: (r) => `<span class="text-xs">${r.expenseDate}</span>` },
            { key: "plate", label: t("plateNumber"), render: (r) => `<span class="font-semibold text-xs">${esc(r.vehiclePlateNumber || "-")}</span>` },
            { key: "cat", label: t("expenseCategory"), render: (r) => `<span class="badge-neutral text-xs">${esc(catName(r.categoryType))}</span>` },
            { key: "amount", label: t("amount"), render: (r) => `<span class="font-bold text-xs">${formatCurrencyPreview(r.amount)}</span>` },
            { key: "odometer", label: t("odometerReading"), render: (r) => `<span class="font-mono text-xs">${r.odometerReading.toLocaleString()} km</span>` },
            {
                key: "custody",
                label: "العهدة",
                render: (r) => r.weeklyCustodyId
                    ? `<span class="badge-info text-xs">مسوى (#${r.weeklyCustodyId})</span>`
                    : `<span class="text-xs text-ink-muted">غير مسوى</span>`
            },
            {
                key: "status",
                label: t("status"),
                render: (r) => renderStatusBadge(r.status === 1 ? "draft" : r.status === 2 ? "approved" : "cancelled", r.status === 1 ? "مسودة" : r.status === 2 ? "معتمد" : "ملغي")
            },
            {
                key: "actions",
                label: "",
                render: (r) => `
          <div class="flex items-center justify-end gap-1">
            ${r.status === 1
                    ? `<button type="button" class="btn-primary min-h-[28px] px-2 text-xs" data-approve-exp="${r.id}" data-rv="${r.rowVersion}">اعتماد</button>`
                    : r.status === 2 && !r.weeklyCustodyId
                        ? `<button type="button" class="btn-danger min-h-[28px] px-2 text-xs" data-cancel-exp="${r.id}" data-rv="${r.rowVersion}">إلغاء</button>`
                        : ""}
          </div>
        `
            }
        ],
        fetchPage: (p) => bridge.get(`api/v1/vehicle-expenses${toQueryString(p)}`),
        onAdd: () => void openAddExpenseModal(() => table.reload())
    });
    container.addEventListener("click", (e) => {
        const target = e.target;
        const approveId = target.getAttribute("data-approve-exp");
        if (approveId) {
            const rv = target.getAttribute("data-rv") || "";
            void (async () => {
                try {
                    await bridge.post(`api/v1/vehicle-expenses/${approveId}/approve`, { rowVersion: rv });
                    showToast("تم اعتماد المصروف بنجاح");
                    table.reload();
                }
                catch (err) {
                    showToast(formatApiError(err), "error");
                }
            })();
            return;
        }
        const cancelId = target.getAttribute("data-cancel-exp");
        if (cancelId) {
            const rv = target.getAttribute("data-rv") || "";
            openModal({
                title: "إلغاء مصروف سيارة",
                bodyHtml: `
          <form data-form class="space-y-3">
            <div>
              <label class="block text-xs font-medium mb-1">سبب الإلغاء *</label>
              <textarea name="reason" required rows="2" class="input-field"></textarea>
            </div>
            <div class="flex justify-end gap-2 pt-2 border-t border-border">
              <button type="button" data-close class="btn-secondary">${esc(t("cancel"))}</button>
              <button type="submit" class="btn-danger">تأكيد الإلغاء</button>
            </div>
          </form>
        `,
                onMount: (el, close) => {
                    el.querySelector("[data-close]")?.addEventListener("click", close);
                    const form = el.querySelector("[data-form]");
                    form.addEventListener("submit", async (ev) => {
                        ev.preventDefault();
                        const fd = new FormData(form);
                        try {
                            await bridge.post(`api/v1/vehicle-expenses/${cancelId}/cancel`, {
                                reason: String(fd.get("reason") || "").trim(),
                                rowVersion: rv
                            });
                            showToast("تم إلغاء المصروف بنجاح");
                            close();
                            table.reload();
                        }
                        catch (err) {
                            showToast(formatApiError(err), "error");
                        }
                    });
                }
            });
        }
    });
}
async function openAddExpenseModal(onSaved) {
    const res = await bridge.get("api/v1/vehicles?pageSize=200&status=1");
    const vehicles = (res.items || []).filter(v => v.currentAssignmentId != null);
    if (vehicles.length === 0) {
        showToast("لا توجد سيارات نشطة مخصصة لمسؤولين لتسجيل مصروفات عليها.", "warning");
        return;
    }
    const todayStr = toLocalIsoDate();
    openModal({
        title: "تسجيل مصروف سيارة جديد",
        bodyHtml: `
      <form data-form class="space-y-3">
        <div class="grid grid-cols-1 sm:grid-cols-2 gap-3">
          <div>
            <label class="block text-xs font-medium mb-1">السيارة *</label>
            <select name="vehicleId" required class="input-field"></select>
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">تاريخ المصروف *</label>
            <input type="date" name="expenseDate" value="${todayStr}" required class="input-field" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("expenseCategory"))} *</label>
            <select name="categoryType" required class="input-field">
              <option value="1">${esc(t("fuel"))}</option>
              <option value="2">${esc(t("oilsAndFilters"))}</option>
              <option value="3">${esc(t("maintenanceAndRepairs"))}</option>
              <option value="4">${esc(t("tires"))}</option>
              <option value="5">${esc(t("washingAndCleaning"))}</option>
              <option value="6">${esc(t("licensingAndInsurance"))}</option>
              <option value="7">${esc(t("trafficFines"))}</option>
              <option value="8">أخرى / Other</option>
            </select>
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("amount"))} *</label>
            <input type="number" step="0.01" name="amount" required class="input-field" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("odometerReading"))} (KM) *</label>
            <input type="number" step="0.01" name="odometerReading" required class="input-field" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("supplierName"))}</label>
            <input type="text" name="supplierName" class="input-field" placeholder="e.g. محطة وطنية..." />
          </div>
        </div>

        <div data-assignment-box class="hidden bg-amber-50 border border-amber-300 p-2.5 rounded-control space-y-1.5">
          <label class="block text-xs font-medium text-amber-900">${esc(t("expenseAssignmentHolder"))} *</label>
          <select name="vehicleAssignmentId" class="input-field"></select>
        </div>

        <div data-fuel-box class="grid grid-cols-1 sm:grid-cols-2 gap-3 bg-surface-muted p-2 rounded-control">
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("fuelLiters"))}</label>
            <input type="number" step="0.01" name="fuelLiters" class="input-field" placeholder="عدد اللترات" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("pricePerLiter"))}</label>
            <input type="number" step="0.01" name="pricePerLiter" class="input-field" placeholder="سعر اللتر" />
          </div>
        </div>

        <div class="grid grid-cols-1 sm:grid-cols-2 gap-3">
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("receiptNumber"))}</label>
            <input type="text" name="receiptNumber" class="input-field" />
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">البيان / الوصف *</label>
            <input type="text" name="description" required class="input-field" placeholder="بيان المصروف..." />
          </div>
        </div>

        <div>
          <label class="block text-xs font-medium mb-1">${esc(t("notes"))}</label>
          <input type="text" name="notes" class="input-field" />
        </div>

        <div class="flex justify-end gap-2 pt-2 border-t border-border">
          <button type="button" data-close class="btn-secondary">${esc(t("cancel"))}</button>
          <button type="submit" class="btn-primary">حفظ المصروف</button>
        </div>
      </form>
    `,
        onMount: (el, close) => {
            el.querySelector("[data-close]")?.addEventListener("click", close);
            const form = el.querySelector("[data-form]");
            const vehicleSelect = form.querySelector('[name="vehicleId"]');
            const dateInput = form.querySelector('[name="expenseDate"]');
            const assignmentBox = form.querySelector("[data-assignment-box]");
            const assignmentSelect = form.querySelector('[name="vehicleAssignmentId"]');
            const catSelect = form.querySelector('[name="categoryType"]');
            const fuelBox = form.querySelector("[data-fuel-box]");
            const odoInput = form.querySelector('[name="odometerReading"]');
            const litersInput = form.querySelector('[name="fuelLiters"]');
            const priceInput = form.querySelector('[name="pricePerLiter"]');
            const amountInput = form.querySelector('[name="amount"]');
            const assignmentCache = new Map();
            let resolvedSingleAssignmentId = null;
            vehicles.forEach(v => {
                const opt = document.createElement("option");
                opt.value = String(v.id);
                opt.textContent = `${v.plateNumber} (${localizedName(v.currentResponsiblePersonNameAr || "-", v.currentResponsiblePersonNameEn || "-")})`;
                vehicleSelect.appendChild(opt);
            });
            const syncAssignments = async () => {
                const vehId = Number(vehicleSelect.value);
                const expDate = dateInput.value;
                assignmentSelect.innerHTML = "";
                resolvedSingleAssignmentId = null;
                if (!vehId || !expDate) {
                    assignmentBox.classList.add("hidden");
                    assignmentSelect.required = false;
                    return;
                }
                let assignments = assignmentCache.get(vehId);
                if (!assignments) {
                    try {
                        assignments = await bridge.get(`api/v1/vehicles/${vehId}/assignments`);
                        assignmentCache.set(vehId, assignments || []);
                    }
                    catch {
                        assignments = [];
                    }
                }
                const covering = (assignments || []).filter((a) => a.assignmentStartDate <= expDate && (!a.assignmentEndDate || a.assignmentEndDate >= expDate));
                if (covering.length > 1) {
                    assignmentBox.classList.remove("hidden");
                    assignmentSelect.required = true;
                    const placeholder = document.createElement("option");
                    placeholder.value = "";
                    placeholder.textContent = t("selectAssignmentHolder");
                    assignmentSelect.appendChild(placeholder);
                    covering.forEach((a) => {
                        const opt = document.createElement("option");
                        opt.value = String(a.id);
                        opt.textContent = `${localizedName(a.responsiblePersonNameAr || "-", a.responsiblePersonNameEn || "-")} (${a.assignmentStartDate} → ${a.assignmentEndDate || "..."})`;
                        assignmentSelect.appendChild(opt);
                    });
                }
                else {
                    assignmentBox.classList.add("hidden");
                    assignmentSelect.required = false;
                    resolvedSingleAssignmentId = covering.length === 1 ? covering[0].id : null;
                }
            };
            const syncOdo = () => {
                const v = vehicles.find(x => x.id === Number(vehicleSelect.value));
                if (v)
                    odoInput.value = String(v.currentOdometerReading);
            };
            const syncCat = () => {
                fuelBox.style.display = catSelect.value === "1" ? "grid" : "none";
            };
            const calcAmount = () => {
                const l = Number(litersInput.value);
                const p = Number(priceInput.value);
                if (l > 0 && p > 0)
                    amountInput.value = (l * p).toFixed(2);
            };
            vehicleSelect.addEventListener("change", () => {
                syncOdo();
                void syncAssignments();
            });
            dateInput.addEventListener("change", () => void syncAssignments());
            catSelect.addEventListener("change", syncCat);
            litersInput.addEventListener("input", calcAmount);
            priceInput.addEventListener("input", calcAmount);
            syncOdo();
            syncCat();
            void syncAssignments();
            form.addEventListener("submit", async (e) => {
                e.preventDefault();
                const fd = new FormData(form);
                const selectedAssignmentRaw = fd.get("vehicleAssignmentId");
                const req = {
                    vehicleId: Number(fd.get("vehicleId")),
                    expenseDate: String(fd.get("expenseDate")),
                    categoryType: Number(fd.get("categoryType")),
                    amount: Number(fd.get("amount")),
                    odometerReading: Number(fd.get("odometerReading")),
                    fuelLiters: fd.get("fuelLiters") ? Number(fd.get("fuelLiters")) : null,
                    pricePerLiter: fd.get("pricePerLiter") ? Number(fd.get("pricePerLiter")) : null,
                    supplierName: String(fd.get("supplierName") || "").trim() || null,
                    receiptNumber: String(fd.get("receiptNumber") || "").trim() || null,
                    description: String(fd.get("description") || "").trim(),
                    notes: String(fd.get("notes") || "").trim() || null,
                    vehicleAssignmentId: selectedAssignmentRaw ? Number(selectedAssignmentRaw) : resolvedSingleAssignmentId
                };
                try {
                    await bridge.post("api/v1/vehicle-expenses", req);
                    showToast("تم تسجيل المصروف بنجاح");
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
// -------------------------------------------------------------
// TAB 4: ODOMETER LOGS
// -------------------------------------------------------------
async function mountOdometer(container) {
    const res = await bridge.get("api/v1/vehicles?pageSize=200");
    const vehicles = res.items || [];
    container.innerHTML = `
    <div class="card p-4 space-y-4">
      <div class="flex flex-wrap items-center justify-between gap-3">
        <div class="flex flex-wrap gap-2 flex-1 max-w-md">
          <select data-veh-select class="input-field flex-1">
            <option value="">اختر السيارة لعرض القراءات...</option>
            ${vehicles.map(v => `<option value="${v.id}">${esc(v.plateNumber)} - ${esc(v.make)} ${esc(v.model)}</option>`).join("")}
          </select>
        </div>
        <button type="button" data-record-odo class="btn-primary min-h-[34px] text-xs">
          + ${esc(t("recordOdometer"))}
        </button>
      </div>

      <div data-logs-table></div>
    </div>
  `;
    const select = container.querySelector("[data-veh-select]");
    const tableHost = container.querySelector("[data-logs-table]");
    const recordBtn = container.querySelector("[data-record-odo]");
    async function loadLogs() {
        const vehId = Number(select.value);
        if (!vehId) {
            tableHost.innerHTML = `<div class="p-8 text-center text-xs text-ink-muted">يرجى اختيار سيارة لعرض سجل القراءات.</div>`;
            return;
        }
        try {
            const logs = await bridge.get(`api/v1/vehicles/${vehId}/odometer`);
            tableHost.innerHTML = `
        <div class="card overflow-hidden">
          <table class="w-full text-xs">
            <thead class="bg-surface-muted text-ink-secondary border-b border-border">
              <tr>
                <th class="px-3 py-2 text-start">التاريخ</th>
                <th class="px-3 py-2 text-start">${esc(t("odometerReading"))}</th>
                <th class="px-3 py-2 text-start">المصدر</th>
                <th class="px-3 py-2 text-start">${esc(t("notes"))}</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-border">
              ${logs.map(l => `
                <tr class="hover:bg-surface-muted/50">
                  <td class="px-3 py-2">${l.readingDate}</td>
                  <td class="px-3 py-2 font-mono font-bold">${l.reading.toLocaleString()} km</td>
                  <td class="px-3 py-2">
                    ${l.readingSource === 1 ? `<span class="badge-neutral">يدوي</span>` :
                l.readingSource === 2 ? `<span class="badge-info">مصروف</span>` :
                    l.readingSource === 3 ? `<span class="badge-success">تسليم</span>` :
                        l.readingSource === 4 ? `<span class="badge-warning">استلام</span>` :
                            `<span class="badge-danger">تصحيح</span>`}
                  </td>
                  <td class="px-3 py-2 text-ink-muted">${esc(l.notes || "-")}</td>
                </tr>
              `).join("")}
            </tbody>
          </table>
        </div>
      `;
        }
        catch (err) {
            showToast(formatApiError(err), "error");
        }
    }
    select.addEventListener("change", () => void loadLogs());
    recordBtn.addEventListener("click", () => {
        const todayStr = toLocalIsoDate();
        openModal({
            title: t("recordOdometer"),
            bodyHtml: `
        <form data-form class="space-y-3">
          <div>
            <label class="block text-xs font-medium mb-1">السيارة *</label>
            <select name="vehicleId" required class="input-field">
              ${vehicles.map(v => `<option value="${v.id}" ${v.id === Number(select.value) ? "selected" : ""}>${esc(v.plateNumber)}</option>`).join("")}
            </select>
          </div>
          <div class="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <div>
              <label class="block text-xs font-medium mb-1">تاريخ القراءة *</label>
              <input type="date" name="readingDate" value="${todayStr}" required class="input-field" />
            </div>
            <div>
              <label class="block text-xs font-medium mb-1">قراءة العداد (KM) *</label>
              <input type="number" step="0.01" name="reading" required class="input-field" />
            </div>
          </div>
          <div>
            <label class="block text-xs font-medium mb-1">${esc(t("notes"))}</label>
            <input type="text" name="notes" class="input-field" />
          </div>
          <div class="flex justify-end gap-2 pt-2 border-t border-border">
            <button type="button" data-close class="btn-secondary">${esc(t("cancel"))}</button>
            <button type="submit" class="btn-primary">حفظ القراءة</button>
          </div>
        </form>
      `,
            onMount: (el, close) => {
                el.querySelector("[data-close]")?.addEventListener("click", close);
                const form = el.querySelector("[data-form]");
                form.addEventListener("submit", async (e) => {
                    e.preventDefault();
                    const fd = new FormData(form);
                    const req = {
                        vehicleId: Number(fd.get("vehicleId")),
                        readingDate: String(fd.get("readingDate")),
                        reading: Number(fd.get("reading")),
                        notes: String(fd.get("notes") || "").trim() || null
                    };
                    try {
                        await bridge.post("api/v1/vehicles/odometer", req);
                        showToast("تم تسجيل قراءة العداد بنجاح");
                        close();
                        if (Number(select.value) === req.vehicleId)
                            void loadLogs();
                    }
                    catch (err) {
                        showToast(formatApiError(err), "error");
                    }
                });
            }
        });
    });
    if (vehicles.length > 0) {
        select.value = String(vehicles[0].id);
        void loadLogs();
    }
}
// -------------------------------------------------------------
// TAB 5: FLEET REPORT & KPIS
// -------------------------------------------------------------
async function mountReports(container) {
    const kpis = await bridge.get("api/v1/vehicle-reports/summary");
    const rows = await bridge.get("api/v1/vehicle-reports/expenses");
    container.innerHTML = `
    <div class="space-y-4">
      <div class="grid grid-cols-2 sm:grid-cols-4 gap-3">
        <div class="card p-3">
          <div class="text-xs text-ink-muted">إجمالي أسطول السيارات</div>
          <div class="text-2xl font-bold mt-1 text-ink">${kpis.totalVehiclesCount}</div>
        </div>
        <div class="card p-3">
          <div class="text-xs text-ink-muted">السيارات النشطة بالخدمة</div>
          <div class="text-2xl font-bold mt-1 text-emerald-600">${kpis.activeVehiclesCount}</div>
        </div>
        <div class="card p-3">
          <div class="text-xs text-ink-muted">${esc(localizedName("صافي رصيد العهد النشطة المتبقي", "Net Remaining Active Custody Balance"))}</div>
          <div class="text-2xl font-bold mt-1 text-primary">${formatCurrencyPreview(kpis.totalWeeklyCustodyActive)}</div>
        </div>
        <div class="card p-3">
          <div class="text-xs text-ink-muted">مصروفات الأسطول هذا الشهر</div>
          <div class="text-2xl font-bold mt-1 text-red-600">${formatCurrencyPreview(kpis.totalMonthlyExpenses)}</div>
        </div>
      </div>

      <div class="card p-4 space-y-4">
        <div class="flex flex-wrap items-center justify-between gap-3">
          <h3 class="text-base font-bold">${esc(t("fleetReport"))}</h3>
          <div class="flex items-center gap-2">
            <button type="button" data-export-excel class="btn-secondary min-h-[32px] px-2.5 text-xs">📊 Excel</button>
            <button type="button" data-export-pdf class="btn-secondary min-h-[32px] px-2.5 text-xs">📄 PDF</button>
          </div>
        </div>

        <div class="overflow-x-auto">
          <table class="w-full text-xs">
            <thead class="bg-surface-muted text-ink-secondary border-b border-border">
              <tr>
                <th class="px-3 py-2 text-start">${esc(t("plateNumber"))}</th>
                <th class="px-3 py-2 text-start">المركبة</th>
                <th class="px-3 py-2 text-start">${esc(t("fuel"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("maintenanceAndRepairs"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("oilsAndFilters"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("tires"))}</th>
                <th class="px-3 py-2 text-start">أخرى</th>
                <th class="px-3 py-2 text-start font-bold">الإجمالي</th>
                <th class="px-3 py-2 text-start">${esc(t("distanceTraveled"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("costPerKm"))}</th>
                <th class="px-3 py-2 text-start">${esc(t("avgKmPerLiter"))}</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-border">
              ${rows.map(r => `
                <tr class="hover:bg-surface-muted/50">
                  <td class="px-3 py-2 font-bold text-primary">${esc(r.plateNumber)}</td>
                  <td class="px-3 py-2">${esc(r.makeModel)}</td>
                  <td class="px-3 py-2">${formatCurrencyPreview(r.fuelTotal)}</td>
                  <td class="px-3 py-2">${formatCurrencyPreview(r.maintenanceTotal)}</td>
                  <td class="px-3 py-2">${formatCurrencyPreview(r.oilsTotal)}</td>
                  <td class="px-3 py-2">${formatCurrencyPreview(r.tiresTotal)}</td>
                  <td class="px-3 py-2">${formatCurrencyPreview(r.otherTotal)}</td>
                  <td class="px-3 py-2 font-bold text-red-600">${formatCurrencyPreview(r.grandTotalExpenses)}</td>
                  <td class="px-3 py-2 font-mono">${r.distanceTraveledKm.toLocaleString()} km</td>
                  <td class="px-3 py-2">${formatCurrencyPreview(r.costPerKm)}</td>
                  <td class="px-3 py-2">${r.averageKmPerLiter.toFixed(1)} km/L</td>
                </tr>
              `).join("")}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  `;
    container.querySelector("[data-export-excel]")?.addEventListener("click", async () => {
        try {
            await bridge.exportFile("api/v1/vehicle-reports/expenses/excel?isArabic=true");
            showToast("تم تصدير ملف Excel بنجاح");
        }
        catch (err) {
            showToast(formatApiError(err), "error");
        }
    });
    container.querySelector("[data-export-pdf]")?.addEventListener("click", async () => {
        try {
            await bridge.exportFile("api/v1/vehicle-reports/expenses/pdf?isArabic=true");
            showToast("تم تصدير ملف PDF بنجاح");
        }
        catch (err) {
            showToast(formatApiError(err), "error");
        }
    });
}

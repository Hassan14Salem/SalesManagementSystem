import { formatApiError } from "../bridge/apiClient";
import { getLang, isRtl, t } from "../i18n/translations";
import { getRuntimeSettings } from "../state/runtimeSettings";
import type { PagedResult } from "../types";

export function esc(val: unknown): string {
  return String(val ?? "")
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;")
    .replaceAll("'", "&#39;");
}

export function statusBadge(active: boolean): string {
  return active
    ? `<span class="badge-success">${esc(t("active"))}</span>`
    : `<span class="badge-neutral">${esc(t("inactive"))}</span>`;
}

export function renderStatusBadge(status: string | number, customLabel?: string): string {
  const s = String(status).toLowerCase();
  const label = esc(customLabel ?? status);

  if (s === "approved" || s === "success" || s === "completed" || s === "paid" || s === "active" || s === "true" || s === "1") {
    return `<span class="badge-success"><span class="w-1.5 h-1.5 rounded-full bg-emerald-600 inline-block"></span>${label}</span>`;
  }
  if (s === "draft" || s === "pending" || s === "partial" || s === "inreview") {
    return `<span class="badge-warning"><span class="w-1.5 h-1.5 rounded-full bg-amber-600 inline-block"></span>${label}</span>`;
  }
  if (s === "cancelled" || s === "failed" || s === "rejected" || s === "overdue" || s === "damaged") {
    return `<span class="badge-danger"><span class="w-1.5 h-1.5 rounded-full bg-red-600 inline-block"></span>${label}</span>`;
  }
  if (s === "open" || s === "inprogress" || s === "info") {
    return `<span class="badge-info"><span class="w-1.5 h-1.5 rounded-full bg-blue-600 inline-block"></span>${label}</span>`;
  }
  return `<span class="badge-neutral"><span class="w-1.5 h-1.5 rounded-full bg-slate-400 inline-block"></span>${label}</span>`;
}

export function showToast(
  message: string,
  kind: "success" | "error" | "warning" | "info" = "success"
): void {
  let root = document.getElementById("toast-root");
  if (!root) {
    root = document.createElement("div");
    root.id = "toast-root";
    root.className = "fixed bottom-5 end-5 z-50 flex flex-col gap-2.5 max-w-lg w-full px-4 pointer-events-none";
    document.body.appendChild(root);
  }

  const icons: Record<string, string> = {
    success: `<svg class="w-5 h-5 text-emerald-600 shrink-0" fill="none" stroke="currentColor" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M5 13l4 4L19 7"/></svg>`,
    error: `<svg class="w-5 h-5 text-red-600 shrink-0" fill="none" stroke="currentColor" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M6 18L18 6M6 6l12 12"/></svg>`,
    warning: `<svg class="w-5 h-5 text-amber-600 shrink-0" fill="none" stroke="currentColor" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M12 9v2m0 4h.01m-6.938 4h13.856c1.54 0 2.502-1.667 1.732-3L13.732 4c-.77-1.333-2.694-1.333-3.464 0L3.34 16c-.77 1.333.192 3 1.732 3z"/></svg>`,
    info: `<svg class="w-5 h-5 text-blue-600 shrink-0" fill="none" stroke="currentColor" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M13 16h-1v-4h-1m1-4h.01M21 12a9 9 0 11-18 0 9 9 0 0118 0z"/></svg>`
  };

  const bgClasses: Record<string, string> = {
    success: "bg-surface border-emerald-300 text-emerald-900 shadow-md",
    error: "bg-surface border-red-300 text-red-900 shadow-md",
    warning: "bg-surface border-amber-300 text-amber-900 shadow-md",
    info: "bg-surface border-blue-300 text-blue-900 shadow-md"
  };

  const el = document.createElement("div");
  el.className = `pointer-events-auto rounded-card border px-4 py-3 text-sm font-medium flex items-start justify-between gap-3 transition-all duration-200 transform translate-y-2 opacity-0 ${bgClasses[kind]}`;
  el.innerHTML = `
    <div class="flex items-start gap-2.5 min-w-0 flex-1">
      <div class="mt-0.5 shrink-0">${icons[kind]}</div>
      <span class="whitespace-normal break-words leading-relaxed">${esc(message)}</span>
    </div>
    <button type="button" class="text-ink-muted hover:text-ink shrink-0 p-1 -mt-0.5" aria-label="Dismiss">✕</button>
  `;

  const closeToast = () => {
    el.classList.add("opacity-0", "translate-y-2");
    setTimeout(() => el.remove(), 200);
  };

  el.querySelector("button")?.addEventListener("click", closeToast);
  root.appendChild(el);

  // Trigger animation
  requestAnimationFrame(() => {
    el.classList.remove("opacity-0", "translate-y-2");
  });

  setTimeout(closeToast, kind === "error" || kind === "warning" ? 8000 : 4500);
}

/**
 * Validates Egyptian mobile (010/011/012/015 + 8 digits) and landline numbers
 * with optional +20 prefix. Empty values are allowed when field is optional.
 */
export function isValidEgyptianPhone(phone: string | null | undefined): boolean {
  const raw = (phone ?? "").trim();
  if (!raw) return true;
  const cleaned = raw.replace(/[\s\-()]+/g, "");
  return /^(?:\+?20)?(?:0?1[0125]\d{8}|0?(?:2\d{8}|3\d{7}|[145689]\d{7,8}))$/.test(cleaned);
}

export function egyptianPhoneErrorMessage(): string {
  return document.documentElement.lang === "en"
    ? "Invalid Egyptian phone number. Use a valid mobile (010/011/012/015 + 8 digits) or landline, with optional +20 prefix."
    : "رقم الهاتف غير صحيح. أدخل رقم موبايل مصري (010/011/012/015 + 8 أرقام) أو خط أرضي مع إمكانية إضافة +20.";
}

export function egyptianPhonePlaceholder(): string {
  return document.documentElement.lang === "en"
    ? "e.g. 01012345678"
    : "مثال: 01012345678";
}

export function openModal(options: {
  title: string;
  bodyHtml: string;
  maxWidthClass?: string;
  footerHtml?: string;
  onMount?: (modalEl: HTMLElement, close: () => void) => void;
}): () => void {
  const overlay = document.createElement("div");
  overlay.className = "fixed inset-0 z-40 flex items-center justify-center bg-slate-900/40 backdrop-blur-xs p-4 animate-in fade-in duration-150";
  overlay.innerHTML = `
    <div class="card w-full ${options.maxWidthClass ?? "max-w-xl"} max-h-[92vh] flex flex-col overflow-hidden shadow-xl" role="dialog" aria-modal="true">
      <div class="flex items-center justify-between border-b border-border px-6 py-4 bg-surface">
        <h3 class="text-base font-semibold text-ink">${esc(options.title)}</h3>
        <button type="button" data-modal-close class="rounded-control p-1 text-ink-muted hover:bg-surface-muted hover:text-ink transition-colors" aria-label="Close">
          <svg class="w-5 h-5" fill="none" stroke="currentColor" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M6 18L18 6M6 6l12 12"/></svg>
        </button>
      </div>
      <div class="overflow-y-auto p-6 flex-1 bg-surface" data-modal-body>${options.bodyHtml}</div>
      ${options.footerHtml ? `<div class="border-t border-border px-6 py-3.5 bg-surface-muted/30 flex items-center justify-end gap-2.5" data-modal-footer>${options.footerHtml}</div>` : ""}
    </div>
  `;

  const handleKeydown = (e: KeyboardEvent) => {
    if (e.key === "Escape") close();
  };

  const close = () => {
    window.removeEventListener("keydown", handleKeydown);
    overlay.remove();
  };

  window.addEventListener("keydown", handleKeydown);
  overlay.querySelector("[data-modal-close]")?.addEventListener("click", close);
  overlay.addEventListener("click", (e) => {
    if (e.target === overlay) close();
  });

  document.body.appendChild(overlay);
  bindAllIntegerQuantityInputs(overlay);
  options.onMount?.(overlay, close);
  return close;
}

export function confirmDelete(onConfirm: () => Promise<void>, message?: string): void {
  openModal({
    title: t("confirmDeleteTitle"),
    maxWidthClass: "max-w-md",
    bodyHtml: `
      <div class="flex items-start gap-3.5">
        <div class="w-10 h-10 rounded-full bg-danger-soft border border-red-200 text-danger flex items-center justify-center shrink-0">
          <svg class="w-5 h-5" fill="none" stroke="currentColor" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M19 7l-.867 12.142A2 2 0 0116.138 21H7.862a2 2 0 01-1.995-1.858L5 7m5 4v6m4-6v6m1-10V4a1 1 0 00-1-1h-4a1 1 0 00-1 1v3M4 7h16"/></svg>
        </div>
        <div>
          <h4 class="text-sm font-semibold text-ink">${esc(t("confirmDeleteTitle"))}</h4>
          <p class="text-xs text-ink-secondary mt-1 leading-relaxed">${esc(message ?? t("confirmDeleteMsg"))}</p>
        </div>
      </div>
      <div class="mt-6 flex justify-end gap-2.5">
        <button type="button" data-cancel class="btn-secondary">${esc(t("cancel"))}</button>
        <button type="button" data-confirm class="btn-danger">${esc(t("delete"))}</button>
      </div>
    `,
    onMount: (el, close) => {
      el.querySelector("[data-cancel]")?.addEventListener("click", close);
      const btn = el.querySelector<HTMLButtonElement>("[data-confirm]");
      btn?.addEventListener("click", async () => {
        btn.disabled = true;
        btn.textContent = t("loading");
        try {
          await onConfirm();
          close();
        } catch (err) {
          showToast(formatApiError(err), "error");
          btn.disabled = false;
          btn.textContent = t("delete");
        }
      });
    }
  });
}

export function renderPageHeader(options: {
  title: string;
  subtitle?: string;
  breadcrumbs?: { label: string; action?: () => void }[];
  actionsHtml?: string;
}): string {
  const breadcrumbsHtml = options.breadcrumbs && options.breadcrumbs.length > 0
    ? `
      <nav class="breadcrumb" aria-label="Breadcrumb">
        ${options.breadcrumbs
          .map((b, i) => {
            const isLast = i === options.breadcrumbs!.length - 1;
            return `
              <span class="${isLast ? "font-semibold text-ink" : "breadcrumb-link"}" ${b.action ? `data-bc="${i}"` : ""}>${esc(b.label)}</span>
              ${!isLast ? `<span class="breadcrumb-separator">${isRtl() ? "‹" : "›"}</span>` : ""}
            `;
          })
          .join("")}
      </nav>
    `
    : "";

  return `
    <div class="page-header">
      <div>
        ${breadcrumbsHtml}
        <h2 class="page-title">${esc(options.title)}</h2>
        ${options.subtitle ? `<p class="page-subtitle">${esc(options.subtitle)}</p>` : ""}
      </div>
      ${options.actionsHtml ? `<div class="flex flex-wrap items-center gap-2">${options.actionsHtml}</div>` : ""}
    </div>
  `;
}

export function renderKpiCard(options: {
  title: string;
  value: string;
  subtitle?: string;
  trend?: { value: string; isPositive: boolean };
  icon?: string;
  accentColorClass?: string;
}): string {
  const accent = options.accentColorClass ?? "border-s-4 border-s-primary";
  const trendHtml = options.trend
    ? `
      <span class="inline-flex items-center gap-1 text-xs font-semibold ${options.trend.isPositive ? "text-emerald-700 bg-emerald-50" : "text-red-700 bg-red-50"} px-2 py-0.5 rounded-full">
        <span>${options.trend.isPositive ? "↑" : "↓"}</span>
        <span>${esc(options.trend.value)}</span>
      </span>
    `
    : "";

  return `
    <div class="card p-5 ${accent} flex flex-col justify-between hover:shadow-sm transition-shadow">
      <div class="flex items-center justify-between gap-2">
        <span class="text-xs font-semibold uppercase tracking-wider text-ink-secondary truncate">${esc(options.title)}</span>
        ${options.icon ? `<span class="text-lg text-ink-muted">${options.icon}</span>` : ""}
      </div>
      <div class="mt-3 flex items-baseline justify-between gap-2">
        <span class="text-2xl font-bold tracking-tight text-ink truncate">${esc(options.value)}</span>
        ${trendHtml}
      </div>
      ${options.subtitle ? `<p class="text-[11px] text-ink-muted mt-2 truncate">${esc(options.subtitle)}</p>` : ""}
    </div>
  `;
}

export function renderEmptyState(options: {
  title: string;
  description?: string;
  actionText?: string;
  actionKey?: string;
  icon?: string;
}): string {
  return `
    <div class="p-12 text-center flex flex-col items-center justify-center">
      <div class="w-12 h-12 rounded-full bg-surface-muted border border-border text-ink-muted flex items-center justify-center text-xl mb-3">
        ${options.icon ?? "📂"}
      </div>
      <h4 class="text-sm font-semibold text-ink">${esc(options.title)}</h4>
      ${options.description ? `<p class="text-xs text-ink-secondary max-w-sm mt-1 mb-4 leading-relaxed">${esc(options.description)}</p>` : ""}
      ${options.actionText ? `<button type="button" data-empty-action="${options.actionKey ?? "add"}" class="btn-primary mt-2">+ ${esc(options.actionText)}</button>` : ""}
    </div>
  `;
}

export function renderSkeletonTable(columnCount: number = 5, rowCount: number = 6): string {
  return `
    <div class="p-4 space-y-3 animate-pulse">
      <div class="h-8 bg-surface-muted rounded-control w-full"></div>
      ${Array.from({ length: rowCount })
        .map(() => `
          <div class="flex items-center gap-3">
            ${Array.from({ length: columnCount })
              .map(() => `<div class="h-6 bg-surface-muted/60 rounded flex-1"></div>`)
              .join("")}
          </div>
        `)
        .join("")}
    </div>
  `;
}

export function printHtml(htmlContent: string, title: string = "Document"): void {
  const printWindow = window.open("", "_blank");
  if (!printWindow) {
    showToast("Print popup blocked by browser.", "error");
    return;
  }
  const dir = isRtl() ? "rtl" : "ltr";
  printWindow.document.open();
  printWindow.document.write(`
    <!DOCTYPE html>
    <html dir="${dir}" lang="${getLang()}">
    <head>
      <meta charset="utf-8" />
      <title>${esc(title)}</title>
      <style>
        @page {
          size: A4 portrait;
          margin: 15mm;
        }
        * {
          box-sizing: border-box;
          -webkit-print-color-adjust: exact !important;
          print-color-adjust: exact !important;
        }
        body {
          font-family: 'Segoe UI', Tahoma, Arial, sans-serif;
          font-size: 11pt;
          line-height: 1.4;
          color: #0f172a;
          background: #ffffff;
          margin: 0;
          padding: 0;
          direction: ${dir};
        }
        table {
          width: 100%;
          border-collapse: collapse;
          margin: 14px 0;
          font-size: 9.5pt;
        }
        th, td {
          border: 1px solid #cbd5e1;
          padding: 7px 10px;
          text-align: start;
        }
        th {
          background-color: #f1f5f9 !important;
          font-weight: 700;
          color: #334155;
        }
        .text-start { text-align: start; }
        .text-end { text-align: end; }
        .text-center { text-align: center; }
        .font-bold { font-weight: bold; }
        .text-muted { color: #64748b; font-size: 8.5pt; }
        .doc-header {
          display: flex;
          justify-content: space-between;
          align-items: flex-start;
          border-bottom: 2px solid #0f766e;
          padding-bottom: 14px;
          margin-bottom: 16px;
        }
        .doc-title {
          font-size: 18pt;
          font-weight: bold;
          color: #0f766e;
          margin: 0;
        }
        .doc-meta-grid {
          display: grid;
          grid-template-columns: 1fr 1fr;
          gap: 16px;
          margin-bottom: 16px;
          font-size: 9.5pt;
        }
        .meta-box {
          border: 1px solid #e2e8f0;
          border-radius: 6px;
          padding: 10px 12px;
          background-color: #f8fafc !important;
        }
        .summary-card {
          margin-top: 14px;
          display: flex;
          justify-content: flex-end;
        }
        .summary-table {
          width: 320px;
          border: 1px solid #cbd5e1;
          border-radius: 6px;
          background-color: #f8fafc !important;
          padding: 10px;
          font-size: 9.5pt;
        }
        .summary-row {
          display: flex;
          justify-content: space-between;
          padding: 4px 0;
          border-bottom: 1px dashed #e2e8f0;
        }
        .grand-total-row {
          display: flex;
          justify-content: space-between;
          padding: 8px 0 4px 0;
          border-top: 2px solid #0f766e;
          font-size: 11pt;
          font-weight: bold;
          color: #0f766e;
        }
        .signature-block {
          margin-top: 40px;
          display: grid;
          grid-template-columns: repeat(3, 1fr);
          gap: 20px;
          text-align: center;
          font-size: 9pt;
        }
        .signature-line {
          margin-top: 35px;
          border-top: 1px solid #94a3b8;
          padding-top: 5px;
          color: #64748b;
        }
        @media print {
          body { padding: 0; }
          .no-print { display: none !important; }
        }
      </style>
    </head>
    <body>
      ${htmlContent}
      <script>
        window.addEventListener('load', () => {
          setTimeout(() => {
            window.print();
          }, 200);
        });
      </script>
    </body>
    </html>
  `);
  printWindow.document.close();
}

export interface TableColumn<T> {
  key: string;
  label: string;
  sortKey?: string;
  align?: "start" | "center" | "end";
  render: (row: T) => string;
}

export interface DataTableConfig<T> {
  container: HTMLElement;
  columns: TableColumn<T>[];
  fetchPage: (params: {
    pageNumber: number;
    pageSize: number;
    search: string;
    sortBy?: string;
    sortDescending: boolean;
    isActive?: string;
  }) => Promise<PagedResult<T>>;
  onAdd?: () => void;
  onEdit?: (row: T) => void;
  onDelete?: (row: T) => void;
  onExportExcel?: (search: string, isActive?: string) => Promise<void>;
  onExportPdf?: (search: string, isActive?: string) => Promise<void>;
  extraFiltersHtml?: string;
  bindExtraFilters?: (toolbarEl: HTMLElement, reload: () => void) => void;
}

export function createDataTable<T>(cfg: DataTableConfig<T>): { reload: () => void } {
  const runtime = getRuntimeSettings();
  const initialPageSize = [10, 20, 50, 100].includes(runtime.defaultPageSize) ? runtime.defaultPageSize : 20;
  const cellPadClass = runtime.compactTables ? "px-3 py-1.5" : "px-4 py-2.5";
  const state = {
    pageNumber: 1,
    pageSize: initialPageSize,
    search: "",
    sortBy: undefined as string | undefined,
    sortDescending: false,
    isActive: ""
  };

  cfg.container.innerHTML = `
    <div class="card overflow-hidden">
      <!-- Toolbar -->
      <div class="flex flex-wrap items-center justify-between gap-3 border-b border-border p-3.5 bg-surface">
        <div class="flex flex-wrap items-center gap-2.5 flex-1 min-w-[260px]">
          <div class="relative max-w-xs w-full">
            <input type="search" data-search class="input-field ps-9 text-xs" placeholder="${esc(t("searchPlaceholder"))}" />
            <svg class="w-4 h-4 text-ink-muted absolute start-3 top-1/2 -translate-y-1/2 pointer-events-none" fill="none" stroke="currentColor" viewBox="0 0 24 24">
              <path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M21 21l-6-6m2-5a7 7 0 11-14 0 7 7 0 0114 0z"/>
            </svg>
          </div>
          <select data-active-filter class="input-field w-auto min-w-[130px] text-xs">
            <option value="">${esc(t("allStatuses"))}</option>
            <option value="true">${esc(t("active"))}</option>
            <option value="false">${esc(t("inactive"))}</option>
          </select>
          <div data-extra-filters class="flex flex-wrap items-center gap-2">${cfg.extraFiltersHtml ?? ""}</div>
        </div>
        <div class="flex flex-wrap items-center gap-2">
          ${cfg.onExportExcel ? `<button type="button" data-export-excel class="btn-secondary btn-sm" title="${esc(t("exportExcel"))}">📊 ${esc(t("exportExcel"))}</button>` : ""}
          ${cfg.onExportPdf ? `<button type="button" data-export-pdf class="btn-secondary btn-sm" title="${esc(t("exportPdf"))}">📄 ${esc(t("exportPdf"))}</button>` : ""}
          ${cfg.onAdd ? `<button type="button" data-add class="btn-primary btn-sm">+ ${esc(t("addNew"))}</button>` : ""}
        </div>
      </div>

      <!-- Table Area -->
      <div data-table-area class="overflow-x-auto min-h-[160px]"></div>

      <!-- Pagination Footer -->
      <div class="flex flex-wrap items-center justify-between gap-3 border-t border-border px-4 py-2.5 bg-surface-muted/30 text-xs text-ink-secondary">
        <div data-page-info class="font-medium"></div>
        <div class="flex items-center gap-2">
          <span class="text-ink-muted text-[11px]">${esc(t("pageSize"))}:</span>
          <select data-page-size class="input-field w-auto py-0.5 px-2 text-xs min-h-[30px]">
            ${[10, 20, 50, 100]
              .map((size) => `<option value="${size}" ${initialPageSize === size ? "selected" : ""}>${size}</option>`)
              .join("")}
          </select>
          <button type="button" data-prev class="btn-secondary min-h-[30px] px-2.5 py-1 text-xs">${esc(t("previous"))}</button>
          <button type="button" data-next class="btn-secondary min-h-[30px] px-2.5 py-1 text-xs">${esc(t("next"))}</button>
        </div>
      </div>
    </div>
  `;

  const searchInput = cfg.container.querySelector<HTMLInputElement>("[data-search]")!;
  const activeSelect = cfg.container.querySelector<HTMLSelectElement>("[data-active-filter]")!;
  const pageSizeSelect = cfg.container.querySelector<HTMLSelectElement>("[data-page-size]")!;
  const tableArea = cfg.container.querySelector<HTMLElement>("[data-table-area]")!;
  const pageInfo = cfg.container.querySelector<HTMLElement>("[data-page-info]")!;
  const prevBtn = cfg.container.querySelector<HTMLButtonElement>("[data-prev]")!;
  const nextBtn = cfg.container.querySelector<HTMLButtonElement>("[data-next]")!;

  let lastItems: T[] = [];
  let debounceTimer: number | undefined;

  async function load(): Promise<void> {
    tableArea.innerHTML = renderSkeletonTable(cfg.columns.length + (cfg.onEdit || cfg.onDelete ? 1 : 0), 5);
    try {
      const result = await cfg.fetchPage(state);
      lastItems = result.items;

      if (result.items.length === 0) {
        tableArea.innerHTML = renderEmptyState({
          title: t("empty"),
          description: state.search ? t("noResultsFound") : undefined,
          actionText: cfg.onAdd ? t("addNew") : undefined,
          actionKey: "empty-add"
        });
        tableArea.querySelector("[data-empty-action='empty-add']")?.addEventListener("click", () => cfg.onAdd?.());
      } else {
        const hasActions = Boolean(cfg.onEdit || cfg.onDelete);
        tableArea.innerHTML = `
          <table class="w-full text-start border-collapse">
            <thead>
              <tr class="border-b border-border bg-surface-muted/60 text-xs font-semibold uppercase tracking-wider text-ink-secondary">
                ${cfg.columns
                  .map((col) => {
                    const sortable = col.sortKey ? `cursor-pointer hover:text-primary transition-colors` : "";
                    const indicator =
                      state.sortBy === col.sortKey ? (state.sortDescending ? " ▼" : " ▲") : "";
                    const alignClass = col.align === "end" ? "text-end" : col.align === "center" ? "text-center" : "text-start";
                    return `<th class="${cellPadClass} ${alignClass} whitespace-nowrap ${sortable}" ${col.sortKey ? `data-sort="${esc(col.sortKey)}"` : ""}>${esc(col.label)}${indicator}</th>`;
                  })
                  .join("")}
                ${hasActions ? `<th class="${cellPadClass} text-end whitespace-nowrap">${esc(t("actions"))}</th>` : ""}
              </tr>
            </thead>
            <tbody class="divide-y divide-border text-sm">
              ${result.items
                .map(
                  (row, idx) => `
                  <tr class="hover:bg-surface-muted/40 transition-colors">
                    ${cfg.columns
                      .map((col) => {
                        const alignClass = col.align === "end" ? "text-end" : col.align === "center" ? "text-center" : "text-start";
                        return `<td class="${cellPadClass} ${alignClass} align-middle">${col.render(row)}</td>`;
                      })
                      .join("")}
                    ${
                      hasActions
                        ? `<td class="${cellPadClass} text-end whitespace-nowrap">
                             <div class="inline-flex items-center gap-1.5">
                               ${cfg.onEdit ? `<button type="button" data-edit="${idx}" class="rounded-control border border-border px-2 py-1 text-xs font-medium text-ink hover:bg-surface-muted hover:border-slate-300 transition-colors">${esc(t("edit"))}</button>` : ""}
                               ${cfg.onDelete ? `<button type="button" data-del="${idx}" class="rounded-control border border-red-200 bg-danger-soft px-2 py-1 text-xs font-medium text-danger hover:bg-red-100 transition-colors">${esc(t("delete"))}</button>` : ""}
                             </div>
                           </td>`
                        : ""
                    }
                  </tr>`
                )
                .join("")}
            </tbody>
          </table>
        `;

        tableArea.querySelectorAll<HTMLElement>("[data-sort]").forEach((th) => {
          th.addEventListener("click", () => {
            const key = th.dataset.sort!;
            if (state.sortBy === key) state.sortDescending = !state.sortDescending;
            else {
              state.sortBy = key;
              state.sortDescending = false;
            }
            state.pageNumber = 1;
            void load();
          });
        });

        tableArea.querySelectorAll<HTMLElement>("[data-edit]").forEach((btn) => {
          btn.addEventListener("click", () => cfg.onEdit?.(lastItems[Number(btn.dataset.edit)]));
        });
        tableArea.querySelectorAll<HTMLElement>("[data-del]").forEach((btn) => {
          btn.addEventListener("click", () => cfg.onDelete?.(lastItems[Number(btn.dataset.del)]));
        });
      }

      const fromRow = result.totalCount === 0 ? 0 : (result.pageNumber - 1) * result.pageSize + 1;
      const toRow = Math.min(result.pageNumber * result.pageSize, result.totalCount);
      pageInfo.textContent = t("pageSummary", {
        from: fromRow,
        to: toRow,
        total: result.totalCount
      }) || `${fromRow}-${toRow} / ${result.totalCount}`;

      prevBtn.disabled = !result.hasPreviousPage;
      nextBtn.disabled = !result.hasNextPage;
    } catch (err) {
      tableArea.innerHTML = `
        <div class="p-8 text-center flex flex-col items-center justify-center">
          <div class="w-10 h-10 rounded-full bg-danger-soft text-danger flex items-center justify-center text-lg mb-2">⚠️</div>
          <p class="text-xs font-medium text-danger mb-3 max-w-sm">${esc(formatApiError(err))}</p>
          <button type="button" data-retry class="btn-secondary btn-sm">${esc(t("retry"))}</button>
        </div>`;
      tableArea.querySelector("[data-retry]")?.addEventListener("click", () => void load());
    }
  }

  searchInput.addEventListener("input", () => {
    window.clearTimeout(debounceTimer);
    debounceTimer = window.setTimeout(() => {
      state.search = searchInput.value;
      state.pageNumber = 1;
      void load();
    }, 300);
  });

  activeSelect.addEventListener("change", () => {
    state.isActive = activeSelect.value;
    state.pageNumber = 1;
    void load();
  });

  pageSizeSelect.addEventListener("change", () => {
    state.pageSize = Number(pageSizeSelect.value);
    state.pageNumber = 1;
    void load();
  });

  prevBtn.addEventListener("click", () => {
    if (state.pageNumber > 1) {
      state.pageNumber--;
      void load();
    }
  });
  nextBtn.addEventListener("click", () => {
    state.pageNumber++;
    void load();
  });

  cfg.container.querySelector("[data-add]")?.addEventListener("click", () => cfg.onAdd?.());
  cfg.container.querySelector("[data-export-excel]")?.addEventListener("click", async () => {
    try {
      await cfg.onExportExcel?.(state.search, state.isActive);
      showToast(t("exportedSuccess"));
    } catch (err) {
      showToast(formatApiError(err), "error");
    }
  });
  cfg.container.querySelector("[data-export-pdf]")?.addEventListener("click", async () => {
    try {
      await cfg.onExportPdf?.(state.search, state.isActive);
      showToast(t("exportedSuccess"));
    } catch (err) {
      showToast(formatApiError(err), "error");
    }
  });

  const extraContainer = cfg.container.querySelector<HTMLElement>("[data-extra-filters]");
  if (extraContainer && cfg.bindExtraFilters) {
    cfg.bindExtraFilters(extraContainer, () => {
      state.pageNumber = 1;
      void load();
    });
  }

  void load();
  return { reload: () => void load() };
}

/**
 * Binds an input element to strictly allow whole integer quantities only.
 * Blocks decimal points, commas, minuses, exponentials, strips pasted non-digits,
 * and sets HTML5 integer constraints (step="1", min="1" or preserves existing min="0").
 */
export function bindIntegerQuantityInput(input: HTMLInputElement): void {
  input.step = "1";
  if (!input.hasAttribute("min")) {
    input.min = "1";
  }
  input.inputMode = "numeric";
  input.pattern = "[0-9]*";

  input.addEventListener("keydown", (e: KeyboardEvent) => {
    if (e.key === "." || e.key === "," || e.key === "-" || e.key === "+" || e.key === "e" || e.key === "E") {
      e.preventDefault();
    }
  });

  input.addEventListener("paste", (e: ClipboardEvent) => {
    e.preventDefault();
    const pasted = (e.clipboardData?.getData("text") ?? "").trim();
    const digitsOnly = pasted.replace(/[^0-9]/g, "");
    if (digitsOnly) {
      input.value = digitsOnly;
      input.dispatchEvent(new Event("input", { bubbles: true }));
      input.dispatchEvent(new Event("change", { bubbles: true }));
    }
  });

  input.addEventListener("input", () => {
    const sanitized = input.value.replace(/[^0-9]/g, "");
    if (sanitized !== input.value) {
      input.value = sanitized;
    }
  });
}

function isQuantityInputElement(el: EventTarget | null): el is HTMLInputElement {
  if (!(el instanceof HTMLInputElement)) return false;
  return (
    el.hasAttribute("data-qty") ||
    el.hasAttribute("data-l-qty") ||
    el.hasAttribute("data-rl-qty") ||
    el.hasAttribute("data-quantity") ||
    el.name === "quantity" ||
    el.name === "Quantity" ||
    el.name === "defaultMinimumStockThreshold" ||
    el.id === "defaultMinimumStockThreshold"
  );
}

if (typeof document !== "undefined") {
  document.addEventListener("keydown", (e: KeyboardEvent) => {
    if (isQuantityInputElement(e.target)) {
      if (e.key === "." || e.key === "," || e.key === "-" || e.key === "+" || e.key === "e" || e.key === "E") {
        e.preventDefault();
      }
    }
  }, true);

  document.addEventListener("paste", (e: ClipboardEvent) => {
    if (isQuantityInputElement(e.target)) {
      e.preventDefault();
      const pasted = (e.clipboardData?.getData("text") ?? "").trim();
      const digitsOnly = pasted.replace(/[^0-9]/g, "");
      e.target.value = digitsOnly;
      e.target.dispatchEvent(new Event("input", { bubbles: true }));
      e.target.dispatchEvent(new Event("change", { bubbles: true }));
    }
  }, true);

  document.addEventListener("input", (e: Event) => {
    if (isQuantityInputElement(e.target)) {
      const sanitized = e.target.value.replace(/[^0-9]/g, "");
      if (sanitized !== e.target.value) {
        e.target.value = sanitized;
      }
    }
  }, true);
}

export function bindAllIntegerQuantityInputs(container: ParentNode): void {
  container.querySelectorAll<HTMLInputElement>(
    'input[data-qty], input[data-l-qty], input[data-rl-qty], input[name="quantity"], input[name="Quantity"], input[data-quantity], input[name="defaultMinimumStockThreshold"]'
  ).forEach(bindIntegerQuantityInput);
}

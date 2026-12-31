import "./styles/tokens.css";
import { allNavItems, getVisibleGroups, type SectionKey } from "./auth/navigationAccess";
import { bridge } from "./bridge/apiClient";
import { esc } from "./components/ui";
import { getLang, localizedName, setLang, t } from "./i18n/translations";
import { renderCatalogPage } from "./pages/catalogPage";
import { renderDashboardPage } from "./pages/dashboardPage";
import { renderEmployeesPage } from "./pages/employeesPage";
import { renderExpensesPage } from "./pages/expensesPage";
import { renderFinancialPage } from "./pages/financialPage";
import { renderGeographyPage } from "./pages/geographyPage";
import { renderInventoryPage } from "./pages/inventoryPage";
import { renderLoginPage } from "./pages/loginPage";
import { renderNotificationsPage } from "./pages/notificationsPage";
import { renderOpeningBalancesPage } from "./pages/openingBalancesPage";
import { renderPartnersPage } from "./pages/partnersPage";
import { renderPurchasingPage } from "./pages/purchasingPage";
import { renderReportsPage } from "./pages/reportsPage";
import { renderSalesPage } from "./pages/salesPage";
import { renderSecurityPage } from "./pages/securityPage";
import { renderSettingsPage } from "./pages/settingsPage";
import { renderSystemOperationsPage } from "./pages/systemOperationsPage";
import { renderVehiclesPage } from "./pages/vehiclesPage";
import { renderWarehousesPage } from "./pages/warehousesPage";
import { getRuntimeSettings, setRuntimeSettings } from "./state/runtimeSettings";
import type { CurrentUser, RuntimeSettingsDto } from "./types";

const appRoot = document.getElementById("app")!;
let currentUser: CurrentUser | null = null;
let activeSection: SectionKey = "dashboard";
let isSidebarCollapsed: boolean = localStorage.getItem("sales_sidebar_collapsed") === "true";

async function loadRuntimeSettings(applyLanguageIfUnset: boolean): Promise<void> {
  try {
    const runtime = await bridge.get<RuntimeSettingsDto>("api/v1/settings/runtime");
    setRuntimeSettings(runtime);
    if (applyLanguageIfUnset && !localStorage.getItem("sales_lang")) {
      const lang = runtime.defaultLanguage === "en" ? "en" : "ar";
      setLang(lang);
      await bridge.setDirection(lang === "ar").catch(() => undefined);
    }
  } catch {
    setRuntimeSettings(null);
  }
}

function renderApp(): void {
  if (!currentUser) {
    renderLoginPage(appRoot, async (user) => {
      currentUser = user;
      await loadRuntimeSettings(true);
      const groups = getVisibleGroups(user);
      activeSection = groups[0]?.items[0]?.key ?? "notifications";
      renderApp();
    });
    return;
  }

  const runtime = getRuntimeSettings();
  const brandTitle = localizedName(runtime.companyNameAr, runtime.companyNameEn) || "Sales Management System";
  const logoHtml =
    runtime.logoBase64 && runtime.logoContentType
      ? `<img src="data:${esc(runtime.logoContentType)};base64,${runtime.logoBase64}" alt="" class="w-8 h-8 rounded-control object-contain border border-border bg-surface shrink-0" />`
      : `<div class="w-8 h-8 rounded-control bg-primary text-white font-bold flex items-center justify-center shrink-0 text-sm">SM</div>`;

  const visibleGroups = getVisibleGroups(currentUser);
  const visibleItems = visibleGroups.flatMap(g => g.items);

  if (visibleItems.length > 0 && !visibleItems.some(n => n.key === activeSection)) {
    activeSection = visibleItems[0].key;
  }

  const currentNav = visibleItems.find(n => n.key === activeSection) ?? allNavItems[0];
  const currentGroup = visibleGroups.find(g => g.items.some(i => i.key === activeSection));

  const sidebarWidthClass = isSidebarCollapsed ? "w-16" : "w-64";

  appRoot.innerHTML = `
    <div class="min-h-screen flex bg-canvas">
      <!-- Sidebar -->
      <aside class="${sidebarWidthClass} shrink-0 border-e border-border bg-surface flex flex-col transition-all duration-200 z-20">
        <!-- Brand Header -->
        <div class="h-14 border-b border-border flex items-center px-4 gap-3 bg-surface overflow-hidden">
          ${logoHtml}
          ${!isSidebarCollapsed ? `
            <div class="min-w-0 flex-1">
              <h1 class="text-sm font-bold text-primary truncate leading-tight">${esc(brandTitle)}</h1>
              <p class="text-[10px] text-ink-muted truncate">${esc(runtime.financialYearStartDate)} → ${esc(runtime.financialYearEndDate)}</p>
            </div>
          ` : ""}
        </div>

        <!-- Navigation Items -->
        <nav class="flex-1 p-2 space-y-4 overflow-y-auto overflow-x-hidden">
          ${visibleGroups
            .map(
              (group) => `
              <div>
                ${!isSidebarCollapsed ? `
                  <div class="px-3 py-1 text-[10px] font-bold uppercase tracking-wider text-ink-muted select-none">
                    ${esc(t(group.groupKey))}
                  </div>
                ` : `<div class="my-1 border-t border-border-subtle"></div>`}
                <div class="space-y-0.5">
                  ${group.items
                    .map(
                      (item) => `
                      <button type="button" data-nav="${item.key}" title="${esc(t(item.labelKey))}"
                        class="w-full flex items-center ${isSidebarCollapsed ? "justify-center px-0 py-2.5" : "gap-3 px-3 py-2"} rounded-control text-sm font-medium transition-colors ${
                          activeSection === item.key
                            ? "bg-primary-soft text-primary font-semibold border border-primary/20"
                            : "text-ink-secondary hover:bg-surface-muted hover:text-ink"
                        }">
                        <span class="text-base shrink-0">${item.icon}</span>
                        ${!isSidebarCollapsed ? `<span class="truncate">${esc(t(item.labelKey))}</span>` : ""}
                      </button>
                    `
                    )
                    .join("")}
                </div>
              </div>
            `
            )
            .join("")}
        </nav>

        <!-- User Profile Card -->
        <div class="p-3 border-t border-border bg-surface-muted/30">
          ${!isSidebarCollapsed ? `
            <div class="flex items-center gap-2.5 mb-2.5">
              <div class="w-8 h-8 rounded-full bg-primary/10 text-primary font-bold flex items-center justify-center text-xs shrink-0">
                ${esc(currentUser.username.substring(0, 2).toUpperCase())}
              </div>
              <div class="min-w-0 flex-1">
                <div class="text-xs font-semibold text-ink truncate">${esc(localizedName(currentUser.fullNameAr, currentUser.fullNameEn))}</div>
                <div class="text-[10px] text-ink-muted truncate">${esc(localizedName(currentUser.roleNameAr, currentUser.roleNameEn))}</div>
              </div>
            </div>
            <button type="button" data-logout class="btn-secondary w-full btn-sm text-xs font-medium">${esc(t("signOut"))}</button>
          ` : `
            <button type="button" data-logout class="btn-ghost w-full p-2 flex items-center justify-center text-ink-muted hover:text-danger" title="${esc(t("signOut"))}">
              <svg class="w-5 h-5" fill="none" stroke="currentColor" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M17 16l4-4m0 0l-4-4m4 4H7m6 4v1a3 3 0 01-3 3H6a3 3 0 01-3-3V7a3 3 0 013-3h4a3 3 0 013 3v1"/></svg>
            </button>
          `}
        </div>
      </aside>

      <!-- Main Layout -->
      <div class="flex-1 flex flex-col min-w-0">
        <!-- Top App Bar -->
        <header class="h-14 border-b border-border bg-surface px-6 flex items-center justify-between gap-4 z-10 shadow-xs">
          <!-- Left: Toggle & Breadcrumbs -->
          <div class="flex items-center gap-3 min-w-0">
            <button type="button" data-toggle-sidebar class="btn-icon text-ink-secondary hover:text-ink" title="${esc(t("toggleSidebar"))}">
              <svg class="w-5 h-5" fill="none" stroke="currentColor" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M4 6h16M4 12h16M4 18h16"/></svg>
            </button>
            <div class="flex items-center gap-1.5 text-xs text-ink-muted truncate">
              ${currentGroup ? `<span class="truncate">${esc(t(currentGroup.groupKey))}</span><span class="text-ink-muted/50">/</span>` : ""}
              <span class="font-semibold text-ink truncate">${esc(t(currentNav.labelKey))}</span>
            </div>
          </div>

          <!-- Right: Action Controls -->
          <div class="flex items-center gap-2.5">
            <!-- Notifications Bell -->
            <button type="button" data-nav-bell class="relative btn-secondary btn-sm px-2.5 flex items-center gap-1.5 ${activeSection === "notifications" ? "bg-primary-soft text-primary font-bold" : ""}" title="${esc(t("notificationsCenter"))}">
              <span class="text-sm">🔔</span>
              <span data-bell-badge class="hidden bg-red-600 text-white text-[10px] font-bold px-1.5 py-0.2 rounded-full leading-none"></span>
            </button>

            <!-- Language Switcher -->
            <button type="button" data-toggle-lang class="btn-secondary btn-sm px-3 text-xs font-semibold">
              ${getLang() === "ar" ? "English" : "العربية"}
            </button>
          </div>
        </header>

        <!-- Main Content Area -->
        <main data-page-content class="flex-1 p-6 overflow-y-auto focus:outline-none" tabindex="-1"></main>
      </div>
    </div>
  `;

  // Attach Header Controls
  appRoot.querySelector("[data-toggle-sidebar]")?.addEventListener("click", () => {
    isSidebarCollapsed = !isSidebarCollapsed;
    localStorage.setItem("sales_sidebar_collapsed", String(isSidebarCollapsed));
    renderApp();
  });

  appRoot.querySelector("[data-nav-bell]")?.addEventListener("click", () => {
    saveActiveSection("notifications");
    renderApp();
  });

  appRoot.querySelector("[data-toggle-lang]")?.addEventListener("click", async () => {
    const next = getLang() === "ar" ? "en" : "ar";
    setLang(next);
    await bridge.setDirection(next === "ar");
    renderApp();
  });

  appRoot.querySelector("[data-logout]")?.addEventListener("click", async () => {
    await bridge.clearSession();
    sessionStorage.removeItem(ACTIVE_SECTION_KEY);
    currentUser = null;
    renderApp();
  });

  appRoot.querySelectorAll<HTMLElement>("[data-nav]").forEach((btn) => {
    btn.addEventListener("click", () => {
      saveActiveSection(btn.dataset.nav as SectionKey);
      renderApp();
    });
  });

  // Query unread notification badge
  void (async () => {
    try {
      const sum = await bridge.get<{ totalUnreadCount: number }>("api/v1/notifications/summary");
      const badge = appRoot.querySelector<HTMLElement>("[data-bell-badge]");
      if (badge) {
        if (sum.totalUnreadCount > 0) {
          badge.textContent = String(sum.totalUnreadCount);
          badge.classList.remove("hidden");
        } else {
          badge.classList.add("hidden");
        }
      }
    } catch {
      // ignore
    }
  })();

  // Render Page Content
  const pageHost = appRoot.querySelector<HTMLElement>("[data-page-content]")!;
  switch (activeSection) {
    case "dashboard":
      renderDashboardPage(pageHost, (sec) => {
        activeSection = sec as SectionKey;
        renderApp();
      });
      break;
    case "notifications":
      renderNotificationsPage(pageHost);
      break;
    case "catalog":
      renderCatalogPage(pageHost);
      break;
    case "partners":
      renderPartnersPage(pageHost);
      break;
    case "warehouses":
      renderWarehousesPage(pageHost);
      break;
    case "geography":
      renderGeographyPage(pageHost);
      break;
    case "inventory":
      renderInventoryPage(pageHost);
      break;
    case "purchasing":
      renderPurchasingPage(pageHost);
      break;
    case "sales":
      renderSalesPage(pageHost);
      break;
    case "financial":
      renderFinancialPage(pageHost);
      break;
    case "expenses":
      renderExpensesPage(pageHost);
      break;
    case "vehicles":
      renderVehiclesPage(pageHost);
      break;
    case "employees":
      renderEmployeesPage(pageHost);
      break;
    case "reports":
      renderReportsPage(pageHost);
      break;
    case "openingBalances":
      renderOpeningBalancesPage(pageHost);
      break;
    case "security":
      renderSecurityPage(pageHost);
      break;
    case "systemOperations":
      void renderSystemOperationsPage(pageHost);
      break;
    case "settings":
      renderSettingsPage(pageHost, async () => {
        await loadRuntimeSettings(true);
      });
      break;
    default:
      renderNotificationsPage(pageHost);
      break;
  }
}

const ACTIVE_SECTION_KEY = "sales_active_section";

function saveActiveSection(sec: SectionKey): void {
  activeSection = sec;
  sessionStorage.setItem(ACTIVE_SECTION_KEY, sec);
  if (window.location.hash !== `#${sec}`) {
    history.replaceState(null, "", `#${sec}`);
  }
}

function readSavedSection(): SectionKey | null {
  const fromHash = window.location.hash.replace(/^#/, "").trim();
  if (fromHash && allNavItems.some((n) => n.key === fromHash)) {
    return fromHash as SectionKey;
  }
  const fromStorage = sessionStorage.getItem(ACTIVE_SECTION_KEY)?.trim();
  if (fromStorage && allNavItems.some((n) => n.key === fromStorage)) {
    return fromStorage as SectionKey;
  }
  return null;
}

// Initial application boot
void (async () => {
  await bridge.setDirection(getLang() === "ar").catch(() => undefined);
  const session = await bridge.restoreSession();
  if (session?.authenticated && session.user) {
    currentUser = session.user as CurrentUser;
    await loadRuntimeSettings(false);
    const saved = readSavedSection();
    if (saved) {
      activeSection = saved;
    }
  }
  renderApp();
})();

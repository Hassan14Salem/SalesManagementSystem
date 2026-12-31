import { bridge, formatApiError } from "../bridge/apiClient";
import { getLang, setLang, t } from "../i18n/translations";
import type { CurrentUser, LoginResponse } from "../types";
import { esc } from "../components/ui";

export function renderLoginPage(root: HTMLElement, onAuthenticated: (user: CurrentUser) => void): void {
  root.innerHTML = `
    <div class="min-h-screen flex items-center justify-center bg-canvas p-6">
      <div class="card w-full max-w-md p-8">
        <div class="flex items-center justify-between mb-6">
          <div>
            <h1 class="text-xl font-bold text-ink">${esc(t("appTitle"))}</h1>
            <p class="text-sm text-ink-secondary mt-1">${esc(t("subtitle"))}</p>
          </div>
          <button type="button" data-toggle-lang class="btn-secondary px-3 py-1.5 min-h-[34px] text-xs">
            ${getLang() === "ar" ? "English" : "العربية"}
          </button>
        </div>

        <form data-login-form class="space-y-4">
          <div>
            <label class="label-text">${esc(t("username"))}</label>
            <input name="username" required autocomplete="username" class="input-field" value="admin" />
          </div>
          <div>
            <label class="label-text">${esc(t("password"))}</label>
            <input name="password" type="password" required autocomplete="current-password" class="input-field" />
          </div>
          <div data-error class="hidden rounded-control border border-red-200 bg-danger-soft px-3 py-2 text-sm text-danger"></div>
          <button type="submit" data-submit class="btn-primary w-full">${esc(t("signIn"))}</button>
        </form>
      </div>
    </div>
  `;

  root.querySelector("[data-toggle-lang]")?.addEventListener("click", async () => {
    const next = getLang() === "ar" ? "en" : "ar";
    setLang(next);
    await bridge.setDirection(next === "ar");
    renderLoginPage(root, onAuthenticated);
  });

  const form = root.querySelector<HTMLFormElement>("[data-login-form]")!;
  const errBox = root.querySelector<HTMLElement>("[data-error]")!;
  const submitBtn = root.querySelector<HTMLButtonElement>("[data-submit]")!;

  form.addEventListener("submit", async (e) => {
    e.preventDefault();
    errBox.classList.add("hidden");
    submitBtn.disabled = true;

    const fd = new FormData(form);
    try {
      const resp = await bridge.post<LoginResponse>("api/v1/auth/login", {
        username: String(fd.get("username") || "").trim(),
        password: String(fd.get("password") || ""),
        deviceName: "WPF-Desktop"
      });
      onAuthenticated(resp.user);
    } catch (err) {
      errBox.textContent = formatApiError(err);
      errBox.classList.remove("hidden");
      submitBtn.disabled = false;
    }
  });
}

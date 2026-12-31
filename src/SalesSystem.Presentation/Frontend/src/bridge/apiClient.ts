import { getLang } from "../i18n/translations";
import type { ApiError, PagedResult } from "../types";

interface BridgeResponse<T> {
  id: string;
  success: boolean;
  data?: T;
  error?: ApiError;
}

type Pending = {
  resolve: (value: BridgeResponse<unknown>) => void;
  reject: (reason?: unknown) => void;
};

const pending = new Map<string, Pending>();
let initialized = false;

function ensureListener(): void {
  if (initialized) return;
  initialized = true;

  window.chrome?.webview?.addEventListener("message", (event) => {
    const msg = event.data as BridgeResponse<unknown>;
    if (!msg?.id) return;
    const handler = pending.get(msg.id);
    if (!handler) return;
    pending.delete(msg.id);
    handler.resolve(msg);
  });
}

function sendBridge<T>(type: string, method?: string, path?: string, body?: unknown): Promise<T> {
  ensureListener();
  const id = crypto.randomUUID();

  return new Promise<T>((resolve, reject) => {
    const lang = getLang();
    if (!window.chrome?.webview) {
      reject({
        code: "Bridge.Unavailable",
        message: lang === "ar" ? "واجهة الاتصال بالتطبيق غير متاحة حالياً." : "WebView2 host bridge is unavailable.",
        type: 7
      } satisfies ApiError);
      return;
    }

    pending.set(id, {
      resolve: (resp) => {
        if (resp.success) resolve(resp.data as T);
        else reject(resp.error ?? {
          code: "Api.Error",
          message: lang === "ar" ? "فشل تنفيذ الطلب." : "Request failed.",
          type: 7
        });
      },
      reject
    });

    window.chrome.webview.postMessage({ id, type, method, path, body, lang });
  });
}

export const bridge = {
  get: <T>(path: string) => sendBridge<T>("api", "GET", path),
  post: <T>(path: string, body: unknown) => sendBridge<T>("api", "POST", path, body),
  put: <T>(path: string, body: unknown) => sendBridge<T>("api", "PUT", path, body),
  delete: (path: string) => sendBridge<void>("api", "DELETE", path),
  exportFile: (path: string) => sendBridge<{ saved: boolean; fileName: string }>("export", "GET", path),
  restoreSession: () => sendBridge<{ authenticated: boolean; user?: unknown }>("session.restore"),
  clearSession: () => sendBridge<{ cleared: boolean }>("session.clear"),
  setDirection: (isRtl: boolean) => sendBridge<void>("ui.direction", undefined, undefined, { isRtl })
};

export async function fetchAllPaged<T>(basePath: string, pageSize = 100): Promise<T[]> {
  const sep = basePath.includes("?") ? "&" : "?";
  const first = await bridge.get<PagedResult<T>>(`${basePath}${sep}pageNumber=1&pageSize=${pageSize}`);
  const items = [...(first.items ?? [])];
  const totalPages = first.totalPages ?? 1;
  for (let page = 2; page <= totalPages; page++) {
    const next = await bridge.get<PagedResult<T>>(`${basePath}${sep}pageNumber=${page}&pageSize=${pageSize}`);
    if (next.items?.length) items.push(...next.items);
  }
  return items;
}

export function toQueryString(params: Record<string, string | number | boolean | undefined | null>): string {
  const qs = new URLSearchParams();
  for (const [k, v] of Object.entries(params)) {
    if (v !== undefined && v !== null && v !== "") {
      qs.set(k, String(v));
    }
  }
  const s = qs.toString();
  return s ? `?${s}` : "";
}

export function formatApiError(err: unknown): string {
  const isAr = getLang() === "ar";
  const apiErr = err as ApiError | undefined;
  if (!apiErr) return isAr ? "حدث خطأ غير متوقع." : "Unexpected error.";
  if (apiErr.validationErrors) {
    const details = Object.values(apiErr.validationErrors).flat().join(" | ");
    if (details) return details;
  }
  return apiErr.message || (isAr ? "فشل تنفيذ العملية." : "Operation failed.");
}

declare global {
  interface Window {
    chrome?: {
      webview?: {
        postMessage: (message: unknown) => void;
        addEventListener: (type: "message", listener: (ev: { data: unknown }) => void) => void;
      };
    };
  }
}

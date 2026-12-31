const pending = new Map();
let initialized = false;
function ensureListener() {
    if (initialized)
        return;
    initialized = true;
    window.chrome?.webview?.addEventListener("message", (event) => {
        const msg = event.data;
        if (!msg?.id)
            return;
        const handler = pending.get(msg.id);
        if (!handler)
            return;
        pending.delete(msg.id);
        handler.resolve(msg);
    });
}
function sendBridge(type, method, path, body) {
    ensureListener();
    const id = crypto.randomUUID();
    return new Promise((resolve, reject) => {
        if (!window.chrome?.webview) {
            reject({ code: "Bridge.Unavailable", message: "WebView2 host bridge is unavailable.", type: 7 });
            return;
        }
        pending.set(id, {
            resolve: (resp) => {
                if (resp.success)
                    resolve(resp.data);
                else
                    reject(resp.error ?? { code: "Api.Error", message: "Request failed.", type: 7 });
            },
            reject
        });
        window.chrome.webview.postMessage({ id, type, method, path, body });
    });
}
export const bridge = {
    get: (path) => sendBridge("api", "GET", path),
    post: (path, body) => sendBridge("api", "POST", path, body),
    put: (path, body) => sendBridge("api", "PUT", path, body),
    delete: (path) => sendBridge("api", "DELETE", path),
    exportFile: (path) => sendBridge("export", "GET", path),
    restoreSession: () => sendBridge("session.restore"),
    clearSession: () => sendBridge("session.clear"),
    setDirection: (isRtl) => sendBridge("ui.direction", undefined, undefined, { isRtl })
};
export async function fetchAllPaged(basePath, pageSize = 100) {
    const sep = basePath.includes("?") ? "&" : "?";
    const first = await bridge.get(`${basePath}${sep}pageNumber=1&pageSize=${pageSize}`);
    const items = [...(first.items ?? [])];
    const totalPages = first.totalPages ?? 1;
    for (let page = 2; page <= totalPages; page++) {
        const next = await bridge.get(`${basePath}${sep}pageNumber=${page}&pageSize=${pageSize}`);
        if (next.items?.length)
            items.push(...next.items);
    }
    return items;
}
export function toQueryString(params) {
    const qs = new URLSearchParams();
    for (const [k, v] of Object.entries(params)) {
        if (v !== undefined && v !== null && v !== "") {
            qs.set(k, String(v));
        }
    }
    const s = qs.toString();
    return s ? `?${s}` : "";
}
export function formatApiError(err) {
    const apiErr = err;
    if (!apiErr)
        return "Unexpected error.";
    if (apiErr.validationErrors) {
        const details = Object.values(apiErr.validationErrors).flat().join(" | ");
        if (details)
            return details;
    }
    return apiErr.message || "Operation failed.";
}

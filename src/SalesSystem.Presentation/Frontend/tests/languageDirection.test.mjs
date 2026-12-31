import assert from "node:assert/strict";
import test from "node:test";

function setupEnv(savedLang) {
  const storage = new Map();
  if (savedLang !== undefined) {
    storage.set("sales_lang", savedLang);
  }
  const docEl = { lang: "en", dir: "ltr" }; // Mirrors index.html initial attributes
  globalThis.localStorage = {
    getItem(k) { return storage.has(k) ? storage.get(k) : null; },
    setItem(k, v) { storage.set(k, String(v)); },
    removeItem(k) { storage.delete(k); }
  };
  globalThis.document = {
    documentElement: docEl
  };
  return { storage, docEl };
}

test("DEFECT-18: Arabic default startup (no saved language) sets lang='ar' and dir='rtl'", async () => {
  const { docEl } = setupEnv(undefined);
  const mod = await import("../.test-dist/i18n/translations.js?case=default-ar");
  assert.equal(mod.getLang(), "ar");
  assert.equal(docEl.lang, "ar");
  assert.equal(docEl.dir, "rtl");
});

test("DEFECT-18: Arabic saved startup sets lang='ar' and dir='rtl'", async () => {
  const { docEl } = setupEnv("ar");
  const mod = await import("../.test-dist/i18n/translations.js?case=saved-ar");
  assert.equal(mod.getLang(), "ar");
  assert.equal(docEl.lang, "ar");
  assert.equal(docEl.dir, "rtl");
});

test("DEFECT-18: English saved startup sets lang='en' and dir='ltr'", async () => {
  const { docEl } = setupEnv("en");
  const mod = await import("../.test-dist/i18n/translations.js?case=saved-en");
  assert.equal(mod.getLang(), "en");
  assert.equal(docEl.lang, "en");
  assert.equal(docEl.dir, "ltr");
});

test("DEFECT-18: Switching between English and Arabic keeps localStorage, lang, and dir synchronized", async () => {
  const { storage, docEl } = setupEnv("en");
  const mod = await import("../.test-dist/i18n/translations.js?case=switch");
  assert.equal(docEl.lang, "en");
  assert.equal(docEl.dir, "ltr");

  mod.setLang("ar");
  assert.equal(mod.getLang(), "ar");
  assert.equal(storage.get("sales_lang"), "ar");
  assert.equal(docEl.lang, "ar");
  assert.equal(docEl.dir, "rtl");

  mod.setLang("en");
  assert.equal(mod.getLang(), "en");
  assert.equal(storage.get("sales_lang"), "en");
  assert.equal(docEl.lang, "en");
  assert.equal(docEl.dir, "ltr");
});

test("DEFECT-18: Refresh/reinitialization restores RTL for Arabic and LTR for English", async () => {
  const { storage, docEl } = setupEnv("ar");
  const mod = await import("../.test-dist/i18n/translations.js?case=refresh");

  // Simulate browser refresh resetting index.html back to lang='en' dir='ltr'
  docEl.lang = "en";
  docEl.dir = "ltr";
  mod.initLang();
  assert.equal(mod.getLang(), "ar");
  assert.equal(docEl.lang, "ar");
  assert.equal(docEl.dir, "rtl");

  // Switch to English and simulate refresh
  storage.set("sales_lang", "en");
  docEl.lang = "ar";
  docEl.dir = "rtl";
  mod.initLang();
  assert.equal(mod.getLang(), "en");
  assert.equal(docEl.lang, "en");
  assert.equal(docEl.dir, "ltr");
});

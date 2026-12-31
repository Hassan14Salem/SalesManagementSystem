/**
 * Formats inventory quantities using up to 4 fractional digits without trailing zeros
 * (matches backend `#,##0.####`), so integer stock displays cleanly while fractional
 * balances are never silently rounded away.
 */
export function formatInventoryQuantity(qty: number | null | undefined): string {
  const val = Number(qty ?? 0);
  const normalized = Object.is(val, -0) || val === 0 ? 0 : val;
  return normalized.toLocaleString("en-US", {
    minimumFractionDigits: 0,
    maximumFractionDigits: 4
  });
}

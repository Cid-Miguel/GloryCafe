/**
 * Single place that renders money. The app is AUD-only and the form
 * already labels the field "Price (AUD)", so a hardcoded "$" plus
 * toFixed(2) was both a lie by omission and a rounding decision made in
 * five different files.
 *
 * Scope note: this is introduced where 1B already rewrites money display
 * (confirmation, cart, checkout). Sweeping the remaining call sites is
 * left to the Phase 2 frontend pass rather than widened here.
 */
const formatter = new Intl.NumberFormat("en-AU", {
  style: "currency",
  currency: "AUD",
});

export function formatMoney(amount: number): string {
  return formatter.format(amount);
}

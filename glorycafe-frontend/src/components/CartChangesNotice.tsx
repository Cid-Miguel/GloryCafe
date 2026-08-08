import { formatMoney } from "../lib/money";
import type { CartReconciliation } from "../store/cartStore";

/**
 * Tells the customer their cart changed since they filled it. Shown on
 * the cart and checkout pages so a repriced or sold-out item is a
 * message here, not a surprise at the register. (GC-007 · C14)
 */
export default function CartChangesNotice({
  changes,
  onDismiss,
}: {
  changes: CartReconciliation;
  onDismiss: () => void;
}) {
  return (
    <div
      role="status"
      className="mb-4 rounded-2xl border border-terracotta/30 bg-terracotta/5 p-4 text-sm"
    >
      <div className="flex items-start justify-between gap-3">
        <div>
          <p className="font-medium text-espresso">Your cart was updated</p>

          {changes.removed.length > 0 && (
            <p className="mt-1 text-coffee-soft">
              No longer available:{" "}
              <span className="text-coffee">{changes.removed.join(", ")}</span>.
            </p>
          )}

          {changes.repriced.length > 0 && (
            <ul className="mt-1 space-y-0.5 text-coffee-soft">
              {changes.repriced.map((item) => (
                <li key={item.name}>
                  {item.name}: {formatMoney(item.from)} →{" "}
                  <span className="text-coffee">{formatMoney(item.to)}</span>
                </li>
              ))}
            </ul>
          )}
        </div>

        <button
          type="button"
          onClick={onDismiss}
          aria-label="Dismiss cart update notice"
          className="shrink-0 rounded-full px-2 py-1 text-coffee-soft hover:bg-terracotta/10"
        >
          ✕
        </button>
      </div>
    </div>
  );
}

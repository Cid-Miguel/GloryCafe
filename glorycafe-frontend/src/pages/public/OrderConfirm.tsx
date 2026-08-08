import { Link, useParams } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import { getOrderByToken } from "../../api/orders";
import { formatMoney } from "../../lib/money";
import { BTN_PRIMARY_MD } from "../../styles/buttons";

/**
 * The confirmation page. It fetches the order by the token in the URL
 * rather than reading router state, so a refresh, a bookmark or a link
 * shared to someone else still shows the order number — the one thing
 * the customer actually needs at the counter. (GC-007 · C10)
 */
export default function OrderConfirm() {
  const { token } = useParams<{ token: string }>();

  const { data, isPending, isError } = useQuery({
    queryKey: ["order", token],
    queryFn: () => getOrderByToken(token!),
    enabled: Boolean(token),
    // The order number is the deliverable — a transient blip must not
    // leave the customer staring at an error on the page they just paid
    // attention to.
    retry: 3,
  });

  if (isPending) {
    return (
      <section className="mx-auto max-w-md px-4 py-16 text-center">
        <p className="text-sm text-coffee-soft">Loading your order…</p>
      </section>
    );
  }

  if (isError || !data) {
    return (
      <section className="mx-auto max-w-md px-4 py-16 text-center">
        <h1 className="font-display text-2xl text-espresso">
          We couldn't find that order
        </h1>
        <p className="mt-2 text-sm text-coffee-soft">
          The link may be incomplete. If you just placed an order, check the
          confirmation email, or ask at the counter with your name.
        </p>
        <Link to="/shop" className={`mt-6 ${BTN_PRIMARY_MD}`}>
          Back to menu
        </Link>
      </section>
    );
  }

  const pickup = new Date(data.estimatedPickupTime);

  return (
    <section className="mx-auto max-w-md px-4 py-12 text-center sm:py-16">
      <div className="mx-auto flex h-16 w-16 items-center justify-center rounded-full bg-moss/15 text-3xl text-moss">
        ✓
      </div>
      <h1 className="font-display mt-4 text-3xl text-espresso sm:text-4xl">
        Order placed
      </h1>
      <p className="mt-2 text-sm text-coffee-soft">
        We've received your order and the cafe has been notified.
      </p>

      <div className="mt-6 rounded-2xl border border-terracotta/30 bg-gradient-to-br from-terracotta/15 to-cream-200 p-6 text-center shadow-sm">
        <p className="text-xs font-semibold uppercase tracking-[0.25em] text-terracotta-dark">
          Today's order number
        </p>
        <p className="font-display mt-2 text-7xl font-bold text-espresso">
          #{data.dailyOrderNumber}
        </p>
        <p className="mt-3 text-xs text-coffee-soft">
          Show this at the counter when you collect your order.
        </p>
      </div>

      <div className="mt-4 rounded-2xl border border-cream-300 bg-parchment p-5 text-left shadow-sm">
        <ul className="space-y-1.5">
          {data.items.map((item) => (
            <li
              key={`${item.productNameSnapshot}-${item.unitPrice}`}
              className="flex items-baseline justify-between gap-3 text-sm"
            >
              <span className="text-coffee">
                {item.quantity} × {item.productNameSnapshot}
              </span>
              <span className="font-display text-espresso">
                {formatMoney(item.unitPrice * item.quantity)}
              </span>
            </li>
          ))}
        </ul>

        <div className="mt-3 flex items-center justify-between border-t border-cream-300 pt-3 text-sm">
          <span className="text-coffee-soft">Total</span>
          <span className="font-display font-semibold text-espresso">
            {formatMoney(data.totalAmount)}
          </span>
        </div>

        <div className="mt-2 flex items-center justify-between text-xs">
          <span className="text-coffee-soft/70">Pickup</span>
          <span className="text-coffee-soft/70">
            {pickup.toLocaleTimeString([], {
              hour: "numeric",
              minute: "2-digit",
            })}
          </span>
        </div>
      </div>

      <div className="mt-4 rounded-2xl border border-terracotta/20 bg-terracotta/5 p-4 text-left text-sm text-coffee">
        <p className="font-medium text-espresso">Payment pending</p>
        <p className="mt-1 text-coffee-soft">
          Online payment will be enabled soon. For now please pay at the
          counter when you pick up.
        </p>
      </div>

      <p className="mt-4 text-xs text-coffee-soft/70">
        Bookmark this page — it stays available if you close the tab.
      </p>

      <Link to="/shop" className={`mt-6 ${BTN_PRIMARY_MD}`}>
        Back to menu
      </Link>
    </section>
  );
}

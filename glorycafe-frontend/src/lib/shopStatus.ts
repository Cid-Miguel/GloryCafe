import type { ShopStatus } from "../types/order";

export type NoticeTone = "closed" | "paused";

export interface ShopNotice {
  tone: NoticeTone;
  headline: string;
  detail: string | null;
}

/**
 * The default the customer sees when the barista paused without typing a
 * reason — which is most of the time, because pausing happens exactly
 * when nobody has a spare hand.
 */
export const DEFAULT_PAUSE_HEADLINE = "Not taking online orders right now";

/**
 * What to tell the customer, or null when there is nothing to say.
 *
 * Returning null for the normal case matters: a banner that is always
 * present is a banner nobody reads, and this one has to be noticed on the
 * one morning it appears.
 *
 * **Precedence is hours first, then the pause.** Both can be true at 3am
 * on a Sunday if someone left the tap down, and "Closed · opens 05:30" is
 * the more useful of the two — it answers "when can I order?", which
 * "paused" does not.
 */
export function describeShopStatus(status: ShopStatus): ShopNotice | null {
  if (status.isAcceptingOrders) return null;

  if (!status.isOpenNow) {
    return {
      tone: "closed",
      headline: "Closed right now",
      detail: status.closedReason ?? openingHint(status),
    };
  }

  return {
    tone: "paused",
    headline: DEFAULT_PAUSE_HEADLINE,
    detail: status.pauseReason,
  };
}

/**
 * A fallback for the case the server left `closedReason` empty. Without
 * it the banner would say "Closed right now" and stop, which tells a
 * customer standing outside nothing they did not already know.
 */
function openingHint(status: ShopStatus): string | null {
  return status.opensAt ? `Opens at ${status.opensAt}.` : null;
}

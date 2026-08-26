import { useShopStatus } from "../hooks/useShopStatus";
import { describeShopStatus } from "../lib/shopStatus";
import type { NoticeTone } from "../lib/shopStatus";

const TONE_STYLES: Record<NoticeTone, string> = {
  closed: "border-cream-300 bg-parchment text-coffee",
  paused: "border-terracotta/40 bg-terracotta/10 text-espresso",
};

/**
 * Tells the customer the cafe is not taking orders BEFORE they build a
 * cart, rather than letting them find out at the last step.
 *
 * Mounted once in Layout, so it covers every public page instead of
 * being remembered on each new one.
 */
export default function ShopStatusBanner() {
  const { status } = useShopStatus();

  if (!status) return null;

  const notice = describeShopStatus(status);
  if (!notice) return null;

  return (
    <div
      // Announced, not just painted: this appears while someone is
      // already reading the menu.
      role="status"
      aria-live="polite"
      className={`border-b px-4 py-2.5 text-center text-sm ${TONE_STYLES[notice.tone]}`}
    >
      <span className="font-medium">{notice.headline}</span>
      {notice.detail && (
        <span className="ml-2 text-coffee-soft">{notice.detail}</span>
      )}
    </div>
  );
}

import { describe, expect, it } from "vitest";
import { DEFAULT_PAUSE_HEADLINE, describeShopStatus } from "./shopStatus";
import type { ShopStatus } from "../types/order";

function status(overrides: Partial<ShopStatus> = {}): ShopStatus {
  return {
    isOpenNow: true,
    businessTimeNow: "2026-08-26T08:00:00",
    opensAt: "05:30",
    closesAt: "13:30",
    lastOrderAt: "13:15",
    closedReason: null,
    ordersPaused: false,
    pauseReason: null,
    isAcceptingOrders: true,
    ...overrides,
  };
}

describe("describeShopStatus", () => {
  /**
   * The most important case, and the easy one to get wrong: a banner
   * that is always on screen is a banner nobody reads on the morning it
   * matters.
   */
  it("says nothing at all when the cafe is taking orders", () => {
    expect(describeShopStatus(status())).toBeNull();
  });

  it("reports a manual pause while the cafe is otherwise open", () => {
    const notice = describeShopStatus(
      status({
        ordersPaused: true,
        pauseReason: "Back in 20 minutes.",
        isAcceptingOrders: false,
      }),
    );

    expect(notice?.tone).toBe("paused");
    expect(notice?.detail).toBe("Back in 20 minutes.");
  });

  it("still explains a pause the barista had no time to describe", () => {
    const notice = describeShopStatus(
      status({ ordersPaused: true, pauseReason: null, isAcceptingOrders: false }),
    );

    expect(notice?.tone).toBe("paused");
    expect(notice?.headline).toBe(DEFAULT_PAUSE_HEADLINE);
    expect(notice?.headline.length).toBeGreaterThan(0);
  });

  it("reports the hours when the cafe is shut", () => {
    const notice = describeShopStatus(
      status({
        isOpenNow: false,
        closedReason: "Opens at 05:30.",
        isAcceptingOrders: false,
      }),
    );

    expect(notice?.tone).toBe("closed");
    expect(notice?.detail).toBe("Opens at 05:30.");
  });

  /**
   * Both can be true at once — a pause left on overnight. "Closed ·
   * opens 05:30" answers "when can I order?"; "paused" does not, so the
   * hours have to win.
   */
  it("prefers the hours when the cafe is both shut and paused", () => {
    const notice = describeShopStatus(
      status({
        isOpenNow: false,
        closedReason: "Closed for today.",
        ordersPaused: true,
        pauseReason: "Machine down.",
        isAcceptingOrders: false,
      }),
    );

    expect(notice?.tone).toBe("closed");
    expect(notice?.detail).toBe("Closed for today.");
  });

  /**
   * A closed banner with no second line tells someone standing outside
   * nothing they did not already know.
   */
  it("falls back to the opening time when the server gave no reason", () => {
    const notice = describeShopStatus(
      status({
        isOpenNow: false,
        closedReason: null,
        opensAt: "07:30",
        isAcceptingOrders: false,
      }),
    );

    expect(notice?.detail).toBe("Opens at 07:30.");
  });

  /**
   * isAcceptingOrders is computed by the server and is the only field
   * that decides whether a banner appears. If this ever stopped being
   * true, the page could invite an order the server then refuses.
   */
  it("is driven by isAcceptingOrders, not by re-deriving it", () => {
    // Deliberately contradictory: the server says accepting, the parts
    // say otherwise. The server wins, because it is the one that judges
    // the order.
    const notice = describeShopStatus(
      status({ ordersPaused: true, isOpenNow: false, isAcceptingOrders: true }),
    );

    expect(notice).toBeNull();
  });
});

import { describe, expect, it } from "vitest";
import { describeOrderStatus, STATUS_TRAIL } from "./orderStatus";
import type { OrderStatus } from "../types/order";

const ALL_STATUSES: OrderStatus[] = [
  "Pending",
  "Paid",
  "Preparing",
  "Ready",
  "Completed",
];

/**
 * The customer reads one word off this page and decides whether to walk
 * to the cafe. These assert the part of that with a right answer.
 */
describe("describeOrderStatus", () => {
  it("has an answer for every status the API can send", () => {
    for (const status of ALL_STATUSES) {
      const described = describeOrderStatus(status);

      expect(described.label).toBeTruthy();
      expect(described.detail).toBeTruthy();
    }
  });

  /**
   * The one that matters. If Ready ever renders as anything but its own
   * distinct state, a customer sits in the cafe while their coffee goes
   * cold three metres away.
   */
  it("gives Ready its own label, tone and position", () => {
    const ready = describeOrderStatus("Ready");

    expect(ready.tone).toBe("ready");
    expect(ready.label).toBe("Ready for pickup");

    const others = ALL_STATUSES.filter((s) => s !== "Ready").map(
      describeOrderStatus,
    );

    expect(others.map((o) => o.label)).not.toContain(ready.label);
    expect(others.map((o) => o.tone)).not.toContain("ready");
  });

  it("advances the trail as the order moves", () => {
    const pending = describeOrderStatus("Pending").step;
    const preparing = describeOrderStatus("Preparing").step;
    const ready = describeOrderStatus("Ready").step;
    const completed = describeOrderStatus("Completed").step;

    expect(pending).toBeLessThan(preparing);
    expect(preparing).toBeLessThan(ready);
    expect(ready).toBeLessThanOrEqual(completed);
  });

  /**
   * Paid is unreachable until Stripe (C11). It is here so that the day it
   * becomes reachable, the page shows a word rather than crashing on an
   * undefined — which is what a switch with a missing arm returns.
   */
  it("does not fall through on the status no code path reaches yet", () => {
    const paid = describeOrderStatus("Paid");

    expect(paid).toBeDefined();
    expect(paid.label).toBeTruthy();
  });

  /**
   * The trail is drawn by index against `step`, so a step outside it
   * would silently light up nothing.
   */
  it("keeps every step within the trail that draws it", () => {
    for (const status of ALL_STATUSES) {
      const { step } = describeOrderStatus(status);

      expect(step).toBeGreaterThanOrEqual(0);
      expect(step).toBeLessThanOrEqual(STATUS_TRAIL.length);
    }
  });
});

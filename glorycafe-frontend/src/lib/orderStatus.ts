import type { OrderStatus } from "../types/order";

export type StatusTone = "waiting" | "active" | "ready" | "done";

export interface OrderStatusPresentation {
  label: string;
  detail: string;
  tone: StatusTone;
  /** Position in the trail shown to the customer, 0-based. */
  step: number;
}

/**
 * The three words the customer is actually waiting for, and the one that
 * makes them stand up.
 *
 * Kept out of the component because it is the part with a right answer:
 * showing "Being made" when an order is Ready leaves someone sitting in a
 * cafe waiting for a coffee that is going cold on the counter, and a
 * rendering test would not notice.
 */
export function describeOrderStatus(status: OrderStatus): OrderStatusPresentation {
  switch (status) {
    case "Pending":
      return {
        label: "Order received",
        detail: "The cafe has your order and will start it shortly.",
        tone: "waiting",
        step: 0,
      };

    // Unreachable until online payment exists (C11), but the customer
    // must never meet a blank screen because an enum grew a member.
    case "Paid":
      return {
        label: "Payment received",
        detail: "The cafe has your order and will start it shortly.",
        tone: "waiting",
        step: 0,
      };

    case "Preparing":
      return {
        label: "Being made",
        detail: "Your order is on the bench now.",
        tone: "active",
        step: 1,
      };

    case "Ready":
      return {
        label: "Ready for pickup",
        detail: "Come to the counter and give your order number.",
        tone: "ready",
        step: 2,
      };

    case "Completed":
      return {
        label: "Picked up",
        detail: "Enjoy it. See you next time.",
        tone: "done",
        step: 3,
      };
  }
}

/** The trail drawn on the confirmation page, in order. */
export const STATUS_TRAIL = ["Received", "Being made", "Ready"] as const;

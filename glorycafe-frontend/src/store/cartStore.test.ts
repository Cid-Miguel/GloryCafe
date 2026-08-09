import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { selectItemCount, selectSubtotal, useCartStore } from "./cartStore";
import type { Product } from "../types/catalog";

/**
 * The cart is presentation, but it is presentation about money, and C14
 * was a P0: a cart left overnight quoted a total the server would never
 * charge, and the customer found out at the counter.
 *
 * These cover the two mechanisms that fixed it — the age limit and
 * reconciliation — plus the subtle part of reconciliation that is easy to
 * delete by accident: it records that a check happened even when nothing
 * changed, because Checkout gates on having verified, not on having found
 * a difference.
 */

const STORAGE_KEY = "glorycafe.cart";
const TWELVE_HOURS = 12 * 60 * 60 * 1000;

function product(overrides: Partial<Product> = {}): Product {
  return {
    id: 1,
    name: "Flat white",
    description: "",
    price: 4.5,
    imageUrl: null,
    isAvailable: true,
    categoryId: 1,
    categoryName: "Coffee",
    ...overrides,
  };
}

function reset() {
  useCartStore.setState({
    items: [],
    updatedAt: null,
    lastReconciliation: null,
    reconciledAgainst: null,
  });
}

beforeEach(reset);
afterEach(() => {
  localStorage.clear();
  vi.useRealTimers();
});

describe("adding and changing items", () => {
  it("adds a product with quantity one", () => {
    useCartStore.getState().addItem(product());

    const [item] = useCartStore.getState().items;
    expect(item?.productId).toBe(1);
    expect(item?.quantity).toBe(1);
  });

  it("increments rather than duplicating a line", () => {
    useCartStore.getState().addItem(product());
    useCartStore.getState().addItem(product());

    expect(useCartStore.getState().items).toHaveLength(1);
    expect(useCartStore.getState().items[0]?.quantity).toBe(2);
  });

  it("removes a line when its quantity reaches zero", () => {
    useCartStore.getState().addItem(product());
    useCartStore.getState().updateQuantity(1, 0);

    expect(useCartStore.getState().items).toHaveLength(0);
  });

  it("clears everything, including the record of verification", () => {
    useCartStore.getState().addItem(product());
    useCartStore.getState().reconcile([product()], 1000);

    useCartStore.getState().clear();

    const state = useCartStore.getState();
    expect(state.items).toHaveLength(0);
    expect(state.reconciledAgainst).toBeNull();
  });
});

describe("totals", () => {
  it("counts units, not lines", () => {
    useCartStore.getState().addItem(product());
    useCartStore.getState().addItem(product());
    useCartStore.getState().addItem(product({ id: 2, name: "Latte" }));

    expect(selectItemCount(useCartStore.getState())).toBe(3);
  });

  it("multiplies price by quantity", () => {
    useCartStore.getState().addItem(product({ price: 4.5 }));
    useCartStore.getState().updateQuantity(1, 2);
    useCartStore.getState().addItem(product({ id: 2, price: 3.25 }));

    expect(selectSubtotal(useCartStore.getState())).toBeCloseTo(12.25, 2);
  });
});

describe("reconciliation against the live menu", () => {
  it("drops a product that no longer exists", () => {
    useCartStore.getState().addItem(product({ id: 1, name: "Flat white" }));

    const changes = useCartStore.getState().reconcile([], 1000);

    expect(changes.removed).toEqual(["Flat white"]);
    expect(useCartStore.getState().items).toHaveLength(0);
  });

  it("drops a product that is no longer available", () => {
    useCartStore.getState().addItem(product());

    const changes = useCartStore.getState().reconcile(
      [product({ isAvailable: false })],
      1000,
    );

    expect(changes.removed).toEqual(["Flat white"]);
    expect(useCartStore.getState().items).toHaveLength(0);
  });

  /**
   * The customer has to be told before they commit. The server charges
   * the live price either way — this exists so the difference is not a
   * surprise at the counter.
   */
  it("adopts the live price and reports the change", () => {
    useCartStore.getState().addItem(product({ price: 4.5 }));

    const changes = useCartStore.getState().reconcile(
      [product({ price: 5 })],
      1000,
    );

    expect(changes.repriced).toEqual([{ name: "Flat white", from: 4.5, to: 5 }]);
    expect(useCartStore.getState().items[0]?.price).toBe(5);
  });

  it("adopts a renamed product so the receipt matches", () => {
    useCartStore.getState().addItem(product({ name: "Flat white" }));

    useCartStore.getState().reconcile([product({ name: "Flat White (regular)" })], 1000);

    expect(useCartStore.getState().items[0]?.name).toBe("Flat White (regular)");
  });

  /**
   * The one worth protecting. "Nothing changed" is exactly as much of a
   * verification as "three items were repriced", and Checkout gates on
   * having verified. Deleting this branch would leave a cart that can
   * never be submitted, and the test that catches it is this one.
   */
  it("records the check even when nothing changed", () => {
    useCartStore.getState().addItem(product());

    const changes = useCartStore.getState().reconcile([product()], 4242);

    expect(changes.removed).toHaveLength(0);
    expect(changes.repriced).toHaveLength(0);
    expect(useCartStore.getState().reconciledAgainst).toBe(4242);
  });

  it("records which fetch it verified against", () => {
    useCartStore.getState().addItem(product({ price: 4.5 }));

    useCartStore.getState().reconcile([product({ price: 5 })], 777);

    expect(useCartStore.getState().reconciledAgainst).toBe(777);
  });

  it("keeps the notice across navigation until dismissed", () => {
    useCartStore.getState().addItem(product({ price: 4.5 }));
    useCartStore.getState().reconcile([product({ price: 5 })], 1000);

    expect(useCartStore.getState().lastReconciliation).not.toBeNull();

    useCartStore.getState().dismissReconciliation();
    expect(useCartStore.getState().lastReconciliation).toBeNull();
  });
});

describe("age limit on a restored cart", () => {
  /**
   * Rehydration runs when the store module initialises, so these drive it
   * explicitly rather than trying to re-import the module.
   */
  function rehydrateWith(storedUpdatedAt: number | null, items: unknown[]) {
    localStorage.setItem(
      STORAGE_KEY,
      JSON.stringify({ state: { items, updatedAt: storedUpdatedAt }, version: 1 }),
    );
    useCartStore.persist.rehydrate();
  }

  const line = { productId: 1, name: "Flat white", price: 4.5, quantity: 1 };

  it("keeps a cart from earlier today", () => {
    rehydrateWith(Date.now() - 60_000, [line]);

    expect(useCartStore.getState().items).toHaveLength(1);
  });

  it("keeps a cart at eleven hours", () => {
    rehydrateWith(Date.now() - (TWELVE_HOURS - 60_000), [line]);

    expect(useCartStore.getState().items).toHaveLength(1);
  });

  it("discards a cart older than twelve hours", () => {
    rehydrateWith(Date.now() - (TWELVE_HOURS + 60_000), [line]);

    expect(useCartStore.getState().items).toHaveLength(0);
    expect(useCartStore.getState().updatedAt).toBeNull();
  });

  /**
   * A cart stored before this version has items and no timestamp. Its
   * prices are of unknown age, so it is treated as expired rather than
   * trusted.
   */
  it("discards a cart with items but no timestamp", () => {
    rehydrateWith(null, [line]);

    expect(useCartStore.getState().items).toHaveLength(0);
  });

  /**
   * A reload has verified nothing. Restoring a cart that still claimed to
   * be verified would let checkout submit against prices from a previous
   * visit — which is the whole defect C14 describes.
   */
  it("never restores a cart as already verified", () => {
    useCartStore.setState({ reconciledAgainst: 999 });

    rehydrateWith(Date.now(), [line]);

    expect(useCartStore.getState().reconciledAgainst).toBeNull();
  });

  it("does not persist the notice", () => {
    useCartStore.getState().addItem(product({ price: 4.5 }));
    useCartStore.getState().reconcile([product({ price: 5 })], 1000);

    const stored = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? "{}");

    expect(stored.state).not.toHaveProperty("lastReconciliation");
    expect(stored.state).not.toHaveProperty("reconciledAgainst");
  });
});

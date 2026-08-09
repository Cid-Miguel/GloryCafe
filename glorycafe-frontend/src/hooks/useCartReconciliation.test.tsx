import type { ReactNode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderHook, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { useCartReconciliation } from "./useCartReconciliation";
import { useCartStore } from "../store/cartStore";
import type { Product } from "../types/catalog";

const getProducts = vi.hoisted(() => vi.fn());
vi.mock("../api/catalog", () => ({ getProducts }));

/**
 * `isVerified` is the gate Checkout submits behind, and it exists because
 * of a specific mistake: with `staleTime: 0` TanStack hands back cached
 * products immediately and refetches in the background, so "we have data"
 * proves nothing — the data can be exactly as stale as the cart being
 * checked against it.
 *
 * Verification therefore means the cart was reconciled against a fetch
 * that *completed during this visit*. These assert that distinction,
 * because the version of the gate that only checked for data looked
 * correct and shipped a cart that could quote a price the server would
 * not charge. (GC-007 · C14)
 */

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

function newClient() {
  return new QueryClient({
    defaultOptions: { queries: { retry: false, gcTime: 0 } },
  });
}

function wrapperFor(client: QueryClient) {
  return function Wrapper({ children }: { children: ReactNode }) {
    return <QueryClientProvider client={client}>{children}</QueryClientProvider>;
  };
}

// A fresh client per test. One shared across the file lets a query
// cached by an earlier test decide the outcome of a later one — which is
// how four of these first passed for the wrong reason.
let wrapper: ReturnType<typeof wrapperFor>;

beforeEach(() => {
  wrapper = wrapperFor(newClient());
  getProducts.mockReset();
  useCartStore.setState({
    items: [],
    updatedAt: null,
    lastReconciliation: null,
    reconciledAgainst: null,
  });
});

afterEach(() => localStorage.clear());

describe("useCartReconciliation", () => {
  it("is not verified while the catalogue is still loading", () => {
    getProducts.mockReturnValue(new Promise(() => {}));

    const { result } = renderHook(() => useCartReconciliation(), { wrapper });

    expect(result.current.isVerified).toBe(false);
    expect(result.current.isVerifying).toBe(true);
  });

  it("is verified once the cart has been checked against a completed fetch", async () => {
    useCartStore.getState().addItem(product());
    getProducts.mockResolvedValue([product()]);

    const { result } = renderHook(() => useCartReconciliation(), { wrapper });

    await waitFor(() => expect(result.current.isVerified).toBe(true));
  });

  /**
   * A failed fetch must not read as verified. Checkout would otherwise
   * submit against whatever prices the cart happened to hold.
   */
  it("is not verified when the catalogue fails to load", async () => {
    getProducts.mockRejectedValue(new Error("network"));

    const { result } = renderHook(() => useCartReconciliation(), { wrapper });

    await waitFor(() => expect(result.current.verificationFailed).toBe(true));
    expect(result.current.isVerified).toBe(false);
  });

  /**
   * The heart of it. The store carries a reconciliation from an earlier
   * fetch; the gate must still refuse until this visit's fetch is the one
   * it was checked against.
   */
  it("is not verified while a cached catalogue is still being refetched", async () => {
    useCartStore.getState().addItem(product());

    // The scenario the gate exists for: TanStack hands back the cached
    // list immediately and refetches behind it. Data is present, so a
    // gate that only asks "do we have products?" reports verified — while
    // the prices on screen may be exactly as old as the cart.
    const client = newClient();
    client.setQueryData(["products"], [product({ price: 4.5 })]);

    getProducts.mockReturnValue(new Promise(() => {}));

    const { result } = renderHook(() => useCartReconciliation(), {
      wrapper: wrapperFor(client),
    });

    expect(result.current.isVerifying).toBe(true);
    expect(result.current.isVerified).toBe(false);
  });

  it("is not verified when nothing has reconciled yet", () => {
    useCartStore.getState().addItem(product());
    useCartStore.setState({ reconciledAgainst: null });

    getProducts.mockReturnValue(new Promise(() => {}));

    const { result } = renderHook(() => useCartReconciliation(), { wrapper });

    expect(result.current.isVerified).toBe(false);
  });

  it("surfaces what changed so the customer can be told", async () => {
    useCartStore.getState().addItem(product({ price: 4.5 }));
    getProducts.mockResolvedValue([product({ price: 5 })]);

    const { result } = renderHook(() => useCartReconciliation(), { wrapper });

    await waitFor(() => expect(result.current.changes).not.toBeNull());

    expect(result.current.changes?.repriced).toEqual([
      { name: "Flat white", from: 4.5, to: 5 },
    ]);
  });

  it("reports no changes when the menu still matches the cart", async () => {
    useCartStore.getState().addItem(product());
    getProducts.mockResolvedValue([product()]);

    const { result } = renderHook(() => useCartReconciliation(), { wrapper });

    await waitFor(() => expect(result.current.isVerified).toBe(true));
    expect(result.current.changes).toBeNull();
  });
});

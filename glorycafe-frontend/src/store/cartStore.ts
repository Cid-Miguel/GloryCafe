import { create } from "zustand";
import { persist } from "zustand/middleware";
import type { Product } from "../types/catalog";

export interface CartItem {
  productId: number;
  name: string;
  price: number;
  quantity: number;
}

/** What changed when the cart was reconciled against the live menu. */
export interface CartReconciliation {
  removed: string[];
  repriced: { name: string; from: number; to: number }[];
}

interface CartState {
  items: CartItem[];
  /** Epoch ms of the last change; drives the staleness check below. */
  updatedAt: number | null;
  /**
   * Set when reconciliation actually changed something. Lives here
   * rather than in component state because it describes the cart, not a
   * page — so the notice follows the customer from cart to checkout
   * instead of vanishing on navigation.
   */
  lastReconciliation: CartReconciliation | null;
  /**
   * The `dataUpdatedAt` of the product list the cart was last reconciled
   * against. Checkout compares it with the query's current value to
   * refuse submission until the prices on screen have been checked
   * against a fetch from this visit — cached data is not enough, because
   * it can be exactly as stale as the cart. (GC-007 · C14)
   */
  reconciledAgainst: number | null;
  addItem: (product: Product) => void;
  updateQuantity: (productId: number, quantity: number) => void;
  removeItem: (productId: number) => void;
  clear: () => void;
  reconcile: (products: Product[], productsFetchedAt: number) => CartReconciliation;
  dismissReconciliation: () => void;
}

/**
 * A cart older than this is discarded on load. The prices in it are a
 * snapshot taken when the item was added, and the server always charges
 * the current ones — so a cart left overnight would quote a total the
 * customer never gets. Twelve hours covers "I browsed at 9pm and ordered
 * at 7am"; anything older is not a session worth restoring.
 * (GC-007 · C14)
 */
const MAX_CART_AGE_MS = 12 * 60 * 60 * 1000;

export const useCartStore = create<CartState>()(
  persist(
    (set, get) => ({
      items: [],
      updatedAt: null,
      lastReconciliation: null,
      reconciledAgainst: null,

      addItem: (product) =>
        set((state) => {
          const existing = state.items.find((i) => i.productId === product.id);
          if (existing) {
            return {
              updatedAt: Date.now(),
              items: state.items.map((i) =>
                i.productId === product.id
                  ? { ...i, quantity: Math.min(i.quantity + 1, 99) }
                  : i,
              ),
            };
          }
          return {
            updatedAt: Date.now(),
            items: [
              ...state.items,
              {
                productId: product.id,
                name: product.name,
                price: product.price,
                quantity: 1,
              },
            ],
          };
        }),

      updateQuantity: (productId, quantity) =>
        set((state) => ({
          updatedAt: Date.now(),
          items: state.items
            .map((i) =>
              i.productId === productId
                ? { ...i, quantity: Math.max(0, Math.min(quantity, 99)) }
                : i,
            )
            .filter((i) => i.quantity > 0),
        })),

      removeItem: (productId) =>
        set((state) => ({
          updatedAt: Date.now(),
          items: state.items.filter((i) => i.productId !== productId),
        })),

      clear: () =>
        set({
          items: [],
          updatedAt: null,
          lastReconciliation: null,
          reconciledAgainst: null,
        }),

      dismissReconciliation: () => set({ lastReconciliation: null }),

      /**
       * Brings the cart back in line with the live menu: drops anything
       * no longer purchasable and adopts current prices. The server is
       * the authority on price either way — this exists so the customer
       * is told BEFORE they commit, instead of discovering it at the
       * counter. Returns what changed so the UI can say so.
       */
      reconcile: (products, productsFetchedAt) => {
        const byId = new Map(products.map((p) => [p.id, p]));
        const removed: string[] = [];
        const repriced: CartReconciliation["repriced"] = [];

        const next = get().items.flatMap<CartItem>((item) => {
          const live = byId.get(item.productId);

          if (!live || !live.isAvailable) {
            removed.push(item.name);
            return [];
          }

          if (live.price !== item.price) {
            repriced.push({ name: live.name, from: item.price, to: live.price });
          }

          // Adopt the live name too — a renamed product should not show
          // the customer a name the receipt will not match.
          return [{ ...item, name: live.name, price: live.price }];
        });

        const result = { removed, repriced };

        // The reconciled items are always adopted, and the notice is what
        // depends on whether anything worth telling the customer changed.
        //
        // These used to be one branch: items were only written when
        // something was removed or repriced. A product that had only been
        // *renamed* therefore had its new name computed and thrown away,
        // and the cart kept showing a name the receipt would not match —
        // the exact thing the line above claims to prevent.
        //
        // "Nothing changed" is still as much of a verification as "three
        // items were repriced", and Checkout gates on having verified
        // rather than on having found a difference.
        set({ items: next, reconciledAgainst: productsFetchedAt });

        if (removed.length > 0 || repriced.length > 0) {
          set({ lastReconciliation: result });
        }

        return result;
      },
    }),
    {
      name: "glorycafe.cart",
      version: 1,
      // The notice is about what just happened, not about the cart's
      // contents — persisting it would replay a stale message on a later
      // visit. Reconciliation runs again on mount anyway.
      partialize: (state) => ({
        items: state.items,
        updatedAt: state.updatedAt,
      }),
      onRehydrateStorage: () => (state) => {
        if (!state) return;

        const age = state.updatedAt === null ? Infinity : Date.now() - state.updatedAt;

        // A cart with items but no timestamp predates this version; treat
        // it as expired rather than trusting prices of unknown age.
        if (state.items.length > 0 && age > MAX_CART_AGE_MS) {
          state.items = [];
          state.updatedAt = null;
        }

        // Never persisted, but be explicit: a reload has verified nothing
        // yet, so checkout must wait for a fresh catalogue.
        state.reconciledAgainst = null;
      },
    },
  ),
);

export const selectItemCount = (state: CartState) =>
  state.items.reduce((sum, i) => sum + i.quantity, 0);

/**
 * Presentation only. These prices are a local snapshot; the server
 * recomputes the real total from its own product table when the order is
 * placed. Reconciliation keeps the two in agreement before submit.
 */
export const selectSubtotal = (state: CartState) =>
  state.items.reduce((sum, i) => sum + i.price * i.quantity, 0);

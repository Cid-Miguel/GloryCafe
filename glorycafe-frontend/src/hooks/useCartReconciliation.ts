import { useEffect } from "react";
import { useQuery } from "@tanstack/react-query";
import { getProducts } from "../api/catalog";
import { useCartStore } from "../store/cartStore";

/**
 * Reconciles the persisted cart against the live menu, and reports
 * whether that check is actually complete. (GC-007 · C14)
 *
 * `isVerified` is the important part. With `staleTime: 0` TanStack hands
 * back cached products immediately and refetches in the background — so
 * simply having data proves nothing: it can be exactly as stale as the
 * cart being checked. Verification means the cart was reconciled against
 * the result of a fetch that completed during this visit, which is what
 * Checkout gates submission on.
 *
 * The outcome lives in the cart store, not component state: it describes
 * the cart, so the notice survives navigating from cart to checkout.
 */
export function useCartReconciliation() {
  const reconcile = useCartStore((s) => s.reconcile);
  const changes = useCartStore((s) => s.lastReconciliation);
  const dismiss = useCartStore((s) => s.dismissReconciliation);
  const reconciledAgainst = useCartStore((s) => s.reconciledAgainst);

  const { data: products, dataUpdatedAt, isFetching, isError, refetch } = useQuery({
    queryKey: ["products"],
    queryFn: () => getProducts(),
    // Prices are the whole point here, so never serve a cached copy
    // without also going to the server.
    staleTime: 0,
  });

  useEffect(() => {
    if (products) reconcile(products, dataUpdatedAt);
  }, [products, dataUpdatedAt, reconcile]);

  return {
    changes,
    dismiss,
    /** True only once the cart has been checked against a completed fetch. */
    isVerified:
      !isFetching && !isError && reconciledAgainst !== null && reconciledAgainst === dataUpdatedAt,
    isVerifying: isFetching,
    verificationFailed: isError,
    retryVerification: refetch,
  };
}

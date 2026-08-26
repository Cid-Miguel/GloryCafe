import { useQuery } from "@tanstack/react-query";
import { getShopStatus } from "../api/orders";
import type { ShopStatus } from "../types/order";

/** Long enough to be cheap, short enough that a pause lands while someone browses. */
const POLL_MS = 60_000;

/**
 * Whether the cafe is taking orders, kept roughly current.
 *
 * Polled rather than pushed on purpose. The server validates every order
 * against the same state, so a customer who happens to be mid-page when
 * the barista pauses is refused with a clear message either way — which
 * makes a socket, and a second anonymous realtime channel to secure,
 * cost more than it buys.
 *
 * On failure the query simply has no data, and callers treat that as
 * "assume open": the server is the authority, and a status endpoint that
 * blinks must not stop the cafe selling coffee.
 */
export function useShopStatus() {
  const query = useQuery<ShopStatus>({
    queryKey: ["shop", "status"],
    queryFn: getShopStatus,
    refetchInterval: POLL_MS,
    // A customer coming back to the tab is exactly when this is most
    // likely to be out of date.
    refetchOnWindowFocus: true,
    staleTime: POLL_MS / 2,
  });

  return {
    status: query.data ?? null,
    isAcceptingOrders: query.data?.isAcceptingOrders ?? true,
  };
}

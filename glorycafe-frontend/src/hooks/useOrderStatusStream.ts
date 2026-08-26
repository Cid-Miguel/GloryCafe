import { useEffect, useState } from "react";
// `import type` is erased at compile time, so naming the package here
// costs the bundle nothing. The runtime import below is deliberately
// dynamic — see LOADING, at the bottom.
import type { HubConnection } from "@microsoft/signalr";
import type { OrderStatus } from "../types/order";

const HUB_URL = `${import.meta.env.VITE_API_BASE_URL}/hubs/order-status`;
const STATUS_CHANGED_EVENT = "orderStatusChanged";

export type StreamState = "connecting" | "live" | "offline";

interface StatusSnapshot {
  status: OrderStatus;
}

interface StatusChanged {
  status: OrderStatus;
  changedAt: string;
}

export interface OrderStatusStream {
  /** Null until the server has told us something about THIS order. */
  status: OrderStatus | null;
  state: StreamState;
}

/**
 * Everything learned from the socket, stamped with the order it belongs
 * to.
 *
 * The stamp is what makes navigating /order/A -> /order/B safe. React
 * Router reuses this component when only the parameter changes, so
 * nothing unmounts and nothing clears the old value on its own. Filtering
 * by token at render time — rather than resetting inside an effect —
 * means even the first frame after the change shows nothing stale, since
 * effects run after paint.
 */
interface TokenScopedState {
  token: string;
  status: OrderStatus | null;
  state: StreamState;
}

/**
 * Keeps the confirmation page in step with the barista.
 *
 * The customer is standing somewhere else — the entire value of ordering
 * ahead is knowing when to walk over, and before this they had no way of
 * finding out. (GC-007 · C9)
 *
 * Three things here are less obvious than they look:
 *
 * 1. **Subscribe returns the current status, and we use it.** Between the
 *    page's HTTP fetch and this connection opening, the order may already
 *    have moved. Without adopting the returned snapshot the customer sits
 *    on a stale word forever, because the event that would have corrected
 *    it has already been and gone.
 *
 * 2. **Reconnecting re-subscribes.** SignalR group membership belongs to a
 *    connection, not to a user — a dropped connection silently leaves the
 *    group, and automatic reconnect gives you a *new* connection that is
 *    in no group at all. Without re-subscribing, a customer whose phone
 *    changed networks stops receiving updates and nothing says so.
 *
 * 3. **Failure is silent and non-fatal.** The page already has the order
 *    from HTTP; live updates are an improvement on it, not a prerequisite.
 *    A blocked WebSocket must not produce an error where the order number
 *    should be.
 */
export function useOrderStatusStream(
  token: string | undefined,
  enabled: boolean,
): OrderStatusStream {
  const [scoped, setScoped] = useState<TokenScopedState | null>(null);

  useEffect(() => {
    if (!enabled || !token) return;

    let disposed = false;

    const setState = (next: StreamState) =>
      setScoped((prev) => ({
        token,
        status: prev?.token === token ? prev.status : null,
        state: next,
      }));

    const setStatus = (next: OrderStatus) =>
      setScoped((prev) => ({
        token,
        status: next,
        state: prev?.token === token ? prev.state : "connecting",
      }));

    let connection: HubConnection | null = null;

    async function subscribe(active: HubConnection): Promise<void> {
      const snapshot = await active.invoke<StatusSnapshot | null>(
        "Subscribe",
        token,
      );
      if (!disposed && snapshot) setStatus(snapshot.status);
    }

    async function connect(): Promise<void> {
      try {
        const { HubConnectionBuilder, LogLevel } = await LOADING();
        if (disposed) return;

        const active = new HubConnectionBuilder()
          .withUrl(HUB_URL)
          .withAutomaticReconnect()
          .configureLogging(LogLevel.Warning)
          .build();

        active.on(STATUS_CHANGED_EVENT, (payload: StatusChanged) => {
          if (!disposed) setStatus(payload.status);
        });

        active.onreconnecting(() => {
          if (!disposed) setState("connecting");
        });

        // A reconnect is a NEW connection in no groups. Re-subscribing
        // also re-reads the status, which covers anything missed while
        // the socket was down.
        active.onreconnected(() => {
          if (disposed) return;
          setState("live");
          void subscribe(active).catch(() => setState("offline"));
        });

        active.onclose(() => {
          if (!disposed) setState("offline");
        });

        connection = active;

        await active.start();
        if (disposed) return;

        await subscribe(active);
        if (!disposed) setState("live");
      } catch {
        // Deliberately quiet: the page works without this.
        if (!disposed) setState("offline");
      }
    }

    void connect();

    return () => {
      disposed = true;
      void connection?.stop();
    };
  }, [token, enabled]);

  // Only ever report what belongs to the token being asked about.
  const current = scoped && scoped.token === token ? scoped : null;

  return {
    status: current?.status ?? null,
    state: current?.state ?? "connecting",
  };
}

/**
 * The reason this is a function and not a top-level import.
 *
 * `@microsoft/signalr` is ~55 kB of chunk, and Phase 2F went to some
 * trouble to keep it out of what a customer downloads — it belonged to
 * the admin panel alone. Importing it normally here would put it back
 * into the first load of every public page, to serve one page that most
 * visitors never reach.
 *
 * As a dynamic import it stays its own chunk, fetched only after the
 * confirmation page has already rendered the order number.
 */
const LOADING = () => import("@microsoft/signalr");

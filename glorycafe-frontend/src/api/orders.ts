import { apiClient } from "./client";
import type {
  CreateOrderRequest,
  CreateOrderResponse,
  PublicOrder,
  ShopStatus,
} from "../types/order";

/**
 * `idempotencyKey` must stay the same across retries of the SAME
 * submission and change between distinct ones. The server replays the
 * original response instead of creating a second order, so a flaky
 * network can no longer cost the customer two coffees.
 */
export async function createOrder(
  request: CreateOrderRequest,
  idempotencyKey: string,
): Promise<CreateOrderResponse> {
  const { data } = await apiClient.post<CreateOrderResponse>(
    "/api/orders",
    request,
    { headers: { "Idempotency-Key": idempotencyKey } },
  );
  return data;
}

/** Anonymous lookup — holding the token is the authorisation. */
export async function getOrderByToken(token: string): Promise<PublicOrder> {
  const { data } = await apiClient.get<PublicOrder>(`/api/orders/${token}`);
  return data;
}

export async function getShopStatus(): Promise<ShopStatus> {
  const { data } = await apiClient.get<ShopStatus>("/api/shop/status");
  return data;
}

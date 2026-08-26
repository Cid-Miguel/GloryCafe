export type OrderStatus =
  | "Pending"
  | "Paid"
  | "Preparing"
  | "Ready"
  | "Completed";

export interface CreateOrderRequest {
  customerFirstName: string;
  customerLastName: string;
  customerPhone?: string;
  customerEmail?: string;
  estimatedPickupTime: string;
  items: { productId: number; quantity: number }[];
}

export interface CreateOrderResponse {
  orderId: number;
  orderDate: string;
  dailyOrderNumber: number;
  totalAmount: number;
  /** Handle for looking the order up again — see PublicOrder. */
  publicToken: string;
}

/**
 * What GET /api/orders/{token} returns. Carries NO personal data at all
 * — the token lives in a URL the customer may share, so everything
 * reachable with it must be safe to leak.
 */
export interface PublicOrder {
  publicToken: string;
  orderDate: string;
  dailyOrderNumber: number;
  estimatedPickupTime: string;
  status: OrderStatus;
  totalAmount: number;
  createdAt: string;
  items: PublicOrderItem[];
}

export interface PublicOrderItem {
  productNameSnapshot: string;
  unitPrice: number;
  quantity: number;
}

/**
 * GET /api/shop/status — whether the cafe is trading right now.
 *
 * Two independent reasons it may not be: the clock (`isOpenNow`) and the
 * barista (`ordersPaused`). `isAcceptingOrders` combines them server-side
 * so nothing here has to, and so this page can never disagree with the
 * validator that will judge the order.
 */
export interface ShopStatus {
  isOpenNow: boolean;
  /** Brisbane wall-clock, so the UI never has to guess a timezone. */
  businessTimeNow: string;
  opensAt: string | null;
  closesAt: string | null;
  lastOrderAt: string | null;
  closedReason: string | null;
  ordersPaused: boolean;
  /** Public text the barista typed. Null when they were too busy to. */
  pauseReason: string | null;
  isAcceptingOrders: boolean;
}

export interface ApiValidationProblem {
  title?: string;
  status?: number;
  detail?: string;
  errors?: Record<string, string[]>;
}

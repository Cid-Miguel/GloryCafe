export type OrderStatus =
  | "Pending"
  | "Paid"
  | "Preparing"
  | "Ready"
  | "Completed";

export interface LoginResponse {
  accessToken: string;
  expiresAtUtc: string;
  displayName: string;
  mustChangePassword: boolean;
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
  confirmPassword: string;
}

export interface AdminOrderSummary {
  id: number;
  orderDate: string;
  dailyOrderNumber: number;
  customerFirstName: string;
  customerLastName: string;
  estimatedPickupTime: string;
  status: OrderStatus;
  totalAmount: number;
  itemCount: number;
  createdAt: string;
}

export interface AdminOrderItem {
  id: number;
  productId: number;
  productNameSnapshot: string;
  unitPrice: number;
  quantity: number;
}

export interface AdminOrderDetail {
  id: number;
  orderDate: string;
  dailyOrderNumber: number;
  customerFirstName: string;
  customerLastName: string;
  customerPhone: string | null;
  customerEmail: string | null;
  estimatedPickupTime: string;
  status: OrderStatus;
  totalAmount: number;
  createdAt: string;
  items: AdminOrderItem[];
}

/**
 * GET /api/admin/orders/today. The one line the owner reads.
 *
 * `total` is what was ORDERED today, not what was collected — the cafe
 * takes payment at the counter — and `outstanding` is the gap.
 */
export interface TodaySummary {
  /** The business date these numbers cover, in Brisbane. */
  date: string;
  orderCount: number;
  total: number;
  outstanding: number;
}

export interface ProductInput {
  name: string;
  description: string;
  price: number;
  categoryId: number;
  isAvailable: boolean;
}

/**
 * A save has to say which version it was built from, so the server can
 * refuse one that would overwrite somebody else's work. (GC-007 · C2)
 */
export interface ProductUpdateInput extends ProductInput {
  version: number;
}

/**
 * What an image upload or removal answers with.
 *
 * The version comes back because the image lives on the product row, so
 * changing it moves that row on. A form that did not adopt the new one
 * would refuse its own next save. (GC-007 · C2)
 */
export interface ProductImageResult {
  imageUrl: string | null;
  version: number;
}

/**
 * The catalogue as the panel sees it: the public shape plus the row
 * version, which the storefront has no business receiving.
 */
export interface AdminProduct {
  id: number;
  name: string;
  description: string;
  price: number;
  imageUrl: string | null;
  isAvailable: boolean;
  categoryId: number;
  categoryName: string;
  /** PostgreSQL's xmin. Opaque here — read it, send it back, never build one. */
  version: number;
}

export interface CategoryInput {
  name: string;
  displayOrder: number;
}

/**
 * PUT /api/admin/shop/order-pause. Setting a state rather than calling a
 * verb, so pressing the button twice in a rush is the same state and not
 * an error.
 */
export interface OrderPauseInput {
  paused: boolean;
  /** Optional, capped at 200 by the server, and shown to customers. */
  reason?: string;
}

export interface OrderPause {
  ordersPaused: boolean;
  pauseReason: string | null;
  pausedAt: string | null;
}

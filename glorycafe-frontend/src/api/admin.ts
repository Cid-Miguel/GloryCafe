import { apiClient } from "./client";
import type {
  AdminOrderDetail,
  AdminOrderSummary,
  CategoryInput,
  ChangePasswordRequest,
  LoginResponse,
  OrderPause,
  OrderPauseInput,
  OrderStatus,
  AdminProduct,
  ProductImageResult,
  ProductInput,
  ProductUpdateInput,
  TodaySummary,
} from "../types/admin";

export async function adminLogin(
  email: string,
  password: string,
): Promise<LoginResponse> {
  const { data } = await apiClient.post<LoginResponse>(
    "/api/admin/auth/login",
    { email, password },
  );
  return data;
}

/**
 * Returns a fresh session: the token used to call this endpoint still
 * carries must_change_password=true and the backend now rejects it on
 * every other admin endpoint, so the old session must be replaced.
 */
export async function changeAdminPassword(
  request: ChangePasswordRequest,
): Promise<LoginResponse> {
  const { data } = await apiClient.post<LoginResponse>(
    "/api/admin/auth/change-password",
    request,
  );
  return data;
}

export async function getAdminOrders(
  status?: OrderStatus,
): Promise<AdminOrderSummary[]> {
  const { data } = await apiClient.get<AdminOrderSummary[]>(
    "/api/admin/orders",
    { params: status ? { status } : undefined },
  );
  return data;
}

export async function getTodaySummary(): Promise<TodaySummary> {
  const { data } = await apiClient.get<TodaySummary>("/api/admin/orders/today");
  return data;
}

export async function getAdminOrder(id: number): Promise<AdminOrderDetail> {
  const { data } = await apiClient.get<AdminOrderDetail>(
    `/api/admin/orders/${id}`,
  );
  return data;
}

export async function updateOrderStatus(
  id: number,
  status: OrderStatus,
): Promise<void> {
  await apiClient.patch(`/api/admin/orders/${id}/status`, { status });
}

// ── Products ───────────────────────────────────────────────────────────

export async function createProduct(input: ProductInput): Promise<number> {
  const { data } = await apiClient.post<{ id: number }>(
    "/api/admin/products",
    input,
  );
  return data.id;
}

/**
 * The catalogue for the panel. Deliberately NOT the public endpoint: this
 * one carries the row version, and keeping them apart is what lets the
 * public one start hiding unavailable products without blinding the panel.
 */
export async function getAdminProducts(): Promise<AdminProduct[]> {
  const { data } = await apiClient.get<AdminProduct[]>("/api/admin/products");
  return data;
}

/** Refused with 409 if someone saved since `input.version` was read. */
export async function updateProduct(
  id: number,
  input: ProductUpdateInput,
): Promise<void> {
  await apiClient.put(`/api/admin/products/${id}`, input);
}

/**
 * The switch on the list. One field, so it cannot revert a name or a price
 * the way the full update used to when the browser's copy was stale.
 */
export async function setProductAvailability(
  id: number,
  isAvailable: boolean,
): Promise<boolean> {
  const { data } = await apiClient.patch<{ isAvailable: boolean }>(
    `/api/admin/products/${id}/availability`,
    { isAvailable },
  );
  return data.isAvailable;
}

export async function deleteProduct(id: number): Promise<void> {
  await apiClient.delete(`/api/admin/products/${id}`);
}

/** Returns the new image URL and the row version the upload produced. */
export async function uploadProductImage(
  id: number,
  file: File,
): Promise<ProductImageResult> {
  const formData = new FormData();
  formData.append("file", file);
  const { data } = await apiClient.post<ProductImageResult>(
    `/api/admin/products/${id}/image`,
    formData,
    { headers: { "Content-Type": "multipart/form-data" } },
  );
  return data;
}

export async function deleteProductImage(id: number): Promise<ProductImageResult> {
  const { data } = await apiClient.delete<ProductImageResult>(
    `/api/admin/products/${id}/image`,
  );
  return data;
}

// ── Categories ─────────────────────────────────────────────────────────

export async function createCategory(input: CategoryInput): Promise<number> {
  const { data } = await apiClient.post<{ id: number }>(
    "/api/admin/categories",
    input,
  );
  return data.id;
}

export async function updateCategory(
  id: number,
  input: CategoryInput,
): Promise<void> {
  await apiClient.put(`/api/admin/categories/${id}`, input);
}

export async function deleteCategory(id: number): Promise<void> {
  await apiClient.delete(`/api/admin/categories/${id}`);
}

/**
 * Stops or resumes online ordering. The `reason` is public: it renders on
 * the storefront banner for every visitor.
 */
export async function setOrderPause(input: OrderPauseInput): Promise<OrderPause> {
  const { data } = await apiClient.put<OrderPause>(
    "/api/admin/shop/order-pause",
    input,
  );
  return data;
}

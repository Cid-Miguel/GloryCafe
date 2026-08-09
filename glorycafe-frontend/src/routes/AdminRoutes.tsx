import { Navigate, Route, Routes } from "react-router-dom";
import AdminLayout from "../components/admin/AdminLayout";
import RequireAuth from "../components/admin/RequireAuth";
import NotFound from "../pages/public/NotFound";
import AdminLogin from "../pages/admin/AdminLogin";
import AdminChangePassword from "../pages/admin/AdminChangePassword";
import AdminOrders from "../pages/admin/AdminOrders";
import AdminOrderDetail from "../pages/admin/AdminOrderDetail";
import AdminProducts from "../pages/admin/AdminProducts";
import AdminCategories from "../pages/admin/AdminCategories";

/**
 * The whole admin subtree in one module, imported lazily by AppRouter.
 *
 * One lazy module rather than a lazy import per page, because the split
 * that matters is customer/staff, not page/page. A barista opens the
 * board once and works from it for a shift; making them wait for a
 * separate chunk on every navigation inside the panel would trade their
 * time for bytes nobody saves. A customer, meanwhile, never loads any of
 * this — including @microsoft/signalr, which AdminLayout pulls in and
 * which every customer used to download to look at a menu.
 *
 * RequireAuth belongs on this side of the boundary too. It is admin-only
 * code, and importing it from the router put it in the graph every
 * customer downloads.
 */
export default function AdminRoutes() {
  return (
    <Routes>
      <Route path="login" element={<AdminLogin />} />
      <Route path="change-password" element={<AdminChangePassword />} />
      <Route
        path=""
        element={
          <RequireAuth>
            <AdminLayout />
          </RequireAuth>
        }
      >
        <Route index element={<Navigate to="orders" replace />} />
        <Route path="orders" element={<AdminOrders />} />
        <Route path="orders/:id" element={<AdminOrderDetail />} />
        <Route path="products" element={<AdminProducts />} />
        <Route path="categories" element={<AdminCategories />} />
      </Route>
      <Route path="*" element={<NotFound />} />
    </Routes>
  );
}

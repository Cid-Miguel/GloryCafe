import { lazy, Suspense } from "react";
import { BrowserRouter, Route, Routes } from "react-router-dom";
import Layout from "../components/Layout";
import RouteFallback from "../components/RouteFallback";
import Home from "../pages/public/Home";
import Shop from "../pages/public/Shop";
import About from "../pages/public/About";
import Cart from "../pages/public/Cart";
import Checkout from "../pages/public/Checkout";
import OrderConfirm from "../pages/public/OrderConfirm";
import NotFound from "../pages/public/NotFound";

// Admin is fetched on demand; the public pages are not.
//
// The split is deliberate rather than uniform. A customer is on a phone,
// on mobile data, standing in a queue, and walks home -> shop -> cart ->
// checkout in about a minute. Splitting those would put a network round
// trip between each step at the worst possible moment, to save nothing,
// because they visit all four anyway.
//
// The admin panel is the opposite: no customer ever opens it, and it
// drags @microsoft/signalr along with it.
const AdminRoutes = lazy(() => import("./AdminRoutes"));

export default function AppRouter() {
  return (
    <BrowserRouter>
      <Routes>
        <Route element={<Layout />}>
          <Route path="/" element={<Home />} />
          <Route path="/shop" element={<Shop />} />
          <Route path="/about" element={<About />} />
          <Route path="/cart" element={<Cart />} />
          <Route path="/checkout" element={<Checkout />} />
          {/* Addressed by the order's public token, not its id: the page
              fetches from the server, so it survives a refresh or a
              shared link. The id-based route never could. */}
          <Route path="/order/:token" element={<OrderConfirm />} />
          {/* The /health diagnostic page is gone: it was publicly
              routed, crawlable, and rendered raw Error.message to
              anyone who visited. The API's own /health endpoint is
              what the platform polls. (GC-007 · I13) */}
        </Route>

        <Route
          path="/admin/*"
          element={
            <Suspense fallback={<RouteFallback />}>
              <AdminRoutes />
            </Suspense>
          }
        />

        <Route path="*" element={<NotFound />} />
      </Routes>
    </BrowserRouter>
  );
}

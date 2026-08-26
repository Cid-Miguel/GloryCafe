import { Outlet } from "react-router-dom";
import Header from "./Header";
import Footer from "./Footer";
import CartBar from "./CartBar";
import ShopStatusBanner from "./ShopStatusBanner";

export default function Layout() {
  return (
    <div className="flex min-h-full flex-col">
      <Header />
      {/* Above the content and below the header: it has to be seen before
          the menu, not after scrolling past it. Renders nothing at all
          while the cafe is taking orders. */}
      <ShopStatusBanner />
      <main className="flex-1">
        <Outlet />
      </main>
      <CartBar />
      <Footer />
    </div>
  );
}

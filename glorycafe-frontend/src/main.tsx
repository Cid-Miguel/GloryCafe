import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import "./index.css";
import ErrorBoundary from "./components/ErrorBoundary";
import AppRouter from "./routes/AppRouter";

const queryClient = new QueryClient({
  defaultOptions: { queries: { retry: 1, staleTime: 30_000 } },
});

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    {/* Outermost, so it also catches a failure in the providers
        themselves — including a lazy chunk that fails to load, which is
        what a dropped connection mid-navigation looks like. */}
    <ErrorBoundary>
      <QueryClientProvider client={queryClient}>
        <AppRouter />
      </QueryClientProvider>
    </ErrorBoundary>
  </StrictMode>,
);

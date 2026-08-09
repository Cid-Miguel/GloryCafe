import { Component, type ErrorInfo, type ReactNode } from "react";

interface Props {
  children: ReactNode;
}

interface State {
  hasError: boolean;
}

/**
 * Catches render errors so a thrown exception does not leave a blank
 * page.
 *
 * Blank is the current behaviour and it is the worst one available: the
 * customer cannot tell whether the cafe is closed, their connection
 * dropped or the site is broken, so they close the tab. Anything that
 * says what happened and offers a way back is better.
 *
 * It renders no error text. `error.message` from a production React build
 * is a minified stack reference that means nothing to a customer, and the
 * public /health page was removed in phase 1 for showing exactly that to
 * anyone who visited.
 */
export default class ErrorBoundary extends Component<Props, State> {
  state: State = { hasError: false };

  static getDerivedStateFromError(): State {
    return { hasError: true };
  }

  componentDidCatch(error: Error, errorInfo: ErrorInfo) {
    // The console is the only sink the frontend has today. When frontend
    // error tracking is added this is where it reports; the backend
    // already sends to Sentry, and its scrubbing rules would need
    // repeating here rather than assumed.
    console.error("Unhandled render error", error, errorInfo.componentStack);
  }

  render() {
    if (!this.state.hasError) {
      return this.props.children;
    }

    // No background of its own: body already paints the cream and the
    // photograph, and every other page lets that show through.
    return (
      <div className="flex min-h-screen flex-col items-center justify-center gap-4 px-6 text-center">
        <span className="text-4xl" aria-hidden>
          ☕
        </span>

        <h1 className="font-display text-2xl font-semibold text-espresso">
          Something went wrong
        </h1>

        {/* This must not claim the order was not placed, however
            reassuring that would be to read.

            The boundary wraps the whole application, and checkout
            navigates to /order/{token} only *after* the server has
            created the order — clearing the cart and discarding the
            idempotency key on the way. A render failure on the
            confirmation page therefore happens when the order already
            exists. Telling that customer nothing was placed sends them
            to order again, with a fresh key, past the one server-side
            protection built to stop exactly that. (GC-007 · C1) */}
        <p className="max-w-sm text-sm text-coffee-soft">
          Sorry — this page stopped working, and we can't tell you from here
          whether your order went through. If you had just placed one, please
          check at the counter before ordering again.
        </p>

        <div className="flex flex-wrap items-center justify-center gap-3">
          {/* Reloading the same URL first, because the customer most
              likely to land here is the one whose confirmation page
              failed — and that page is addressed by the order's token,
              so a reload is what shows them their number. */}
          <button
            type="button"
            onClick={() => window.location.reload()}
            className="rounded-full bg-espresso px-6 py-2 text-sm font-medium text-cream hover:bg-espresso/90"
          >
            Try this page again
          </button>

          {/* And a way out, because a page that fails deterministically
              would otherwise reload into the same error forever. */}
          <button
            type="button"
            onClick={() => window.location.assign("/")}
            className="rounded-full border border-espresso/20 px-6 py-2 text-sm font-medium text-espresso hover:bg-cream-200"
          >
            Back to the menu
          </button>
        </div>
      </div>
    );
  }
}

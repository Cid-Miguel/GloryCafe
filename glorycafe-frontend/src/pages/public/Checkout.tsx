import { useRef, useState, type FormEvent } from "react";
import { Link, useNavigate } from "react-router-dom";
import { useMutation } from "@tanstack/react-query";
import { AxiosError } from "axios";
import { createOrder } from "../../api/orders";
import CartChangesNotice from "../../components/CartChangesNotice";
import { useCartReconciliation } from "../../hooks/useCartReconciliation";
import { useShopStatus } from "../../hooks/useShopStatus";
import { formatMoney } from "../../lib/money";
import { FORM_LEVEL_KEY, errorsFor, firstErrorFor } from "../../lib/validationErrors";
import { selectSubtotal, useCartStore } from "../../store/cartStore";
import { BTN_PRIMARY_LG, BTN_PRIMARY_MD } from "../../styles/buttons";
import type {
  ApiValidationProblem,
  CreateOrderRequest,
} from "../../types/order";

const PICKUP_DEFAULT_OFFSET_MIN = 15;
const PICKUP_MIN_OFFSET_MIN = 10;
const PICKUP_MAX_OFFSET_HOURS = 24;

function pad(n: number) {
  return n.toString().padStart(2, "0");
}

function toLocalInputValue(d: Date) {
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

function defaultPickupValue() {
  const d = new Date(Date.now() + PICKUP_DEFAULT_OFFSET_MIN * 60_000);
  return toLocalInputValue(d);
}

function minPickupValue() {
  const d = new Date(Date.now() + PICKUP_MIN_OFFSET_MIN * 60_000);
  return toLocalInputValue(d);
}

function maxPickupValue() {
  const d = new Date(Date.now() + PICKUP_MAX_OFFSET_HOURS * 3_600_000);
  return toLocalInputValue(d);
}

export default function Checkout() {
  const navigate = useNavigate();
  const items = useCartStore((s) => s.items);
  const subtotal = useCartStore(selectSubtotal);
  const clearCart = useCartStore((s) => s.clear);

  const [firstName, setFirstName] = useState("");
  const [lastName, setLastName] = useState("");
  const [phone, setPhone] = useState("");
  const [email, setEmail] = useState("");
  const [pickup, setPickup] = useState(defaultPickupValue());
  const [errors, setErrors] = useState<Record<string, string[]>>({});

  const {
    changes,
    dismiss,
    isVerified,
    isVerifying,
    verificationFailed,
    retryVerification,
  } = useCartReconciliation();

  // Courtesy, not enforcement: the server refuses a paused order whatever
  // this says. Stopping here saves the customer filling in a form for an
  // order that was never going to be taken. The banner in Layout has
  // already told them why.
  const { isAcceptingOrders } = useShopStatus();

  // One key per submission attempt, held across retries of that same
  // attempt. If the response is lost on the way back, retrying replays
  // the original order instead of creating a second one — which is what
  // makes the server-side idempotency of GC-007 · C1 actually protect
  // anybody. Cleared on success so the next order gets its own key.
  const idempotencyKey = useRef<string | null>(null);

  const mutation = useMutation({
    mutationFn: (request: CreateOrderRequest) => {
      idempotencyKey.current ??= crypto.randomUUID();
      return createOrder(request, idempotencyKey.current);
    },
    onSuccess: (data) => {
      idempotencyKey.current = null;
      clearCart();
      // The token, not the id: this URL has to survive a refresh.
      navigate(`/order/${data.publicToken}`);
    },
    onError: (err) => {
      if (err instanceof AxiosError && err.response?.status === 400) {
        const data = err.response.data as ApiValidationProblem;
        setErrors(data.errors ?? {});
        // A rejected request never created an order and the server
        // released the key, so the corrected retry needs a fresh one.
        idempotencyKey.current = null;
      } else if (err instanceof AxiosError && err.response?.status === 409) {
        setErrors({
          _: [
            "This order may already have been placed. Check your email or ask at the counter before trying again.",
          ],
        });
      } else {
        // Network or 5xx: keep the key so a retry is treated as the same
        // submission rather than a new order.
        setErrors({
          _: ["Something went wrong placing your order. Please try again."],
        });
      }
    },
  });

  if (items.length === 0) {
    return (
      <section className="mx-auto max-w-3xl px-4 py-16 text-center">
        <h1 className="font-display text-3xl text-espresso">
          Your cart is empty
        </h1>
        <p className="mt-2 text-sm text-coffee-soft">
          Add some items before checking out.
        </p>
        <Link to="/shop" className={`mt-6 ${BTN_PRIMARY_MD}`}>
          Browse menu
        </Link>
      </section>
    );
  }

  function handleSubmit(e: FormEvent) {
    e.preventDefault();

    // Belt and braces: the button is disabled, but a form can still be
    // submitted by pressing Enter in a field. C14's whole promise is
    // that the total on screen is the total the server charges, and
    // unverified prices cannot make that promise.
    if (!isVerified || !isAcceptingOrders) return;

    setErrors({});
    const request: CreateOrderRequest = {
      customerFirstName: firstName.trim(),
      customerLastName: lastName.trim(),
      customerPhone: phone.trim() || undefined,
      customerEmail: email.trim() || undefined,
      estimatedPickupTime: new Date(pickup).toISOString(),
      items: items.map((i) => ({
        productId: i.productId,
        quantity: i.quantity,
      })),
    };
    mutation.mutate(request);
  }

  return (
    <section className="mx-auto max-w-3xl px-4 py-8 sm:py-12">
      <header className="mb-6">
        <h1 className="font-display text-3xl text-espresso sm:text-4xl">
          Checkout
        </h1>
        <p className="mt-1 text-sm text-coffee-soft">
          We'll have it ready for pickup at your time.
        </p>
      </header>

      {changes && <CartChangesNotice changes={changes} onDismiss={dismiss} />}

      <form
        onSubmit={handleSubmit}
        className="space-y-4 rounded-2xl border border-cream-300 bg-parchment p-5 shadow-sm sm:p-6"
      >
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <Field
            label="First name"
            name="customerFirstName"
            value={firstName}
            onChange={setFirstName}
            required
            errors={errors}
          />
          <Field
            label="Last name"
            name="customerLastName"
            value={lastName}
            onChange={setLastName}
            required
            errors={errors}
          />
        </div>
        <Field
          label="Phone (Australian format)"
          name="customerPhone"
          value={phone}
          onChange={setPhone}
          placeholder="+61 400 000 000"
          errors={errors}
        />
        <Field
          label="Email"
          name="customerEmail"
          type="email"
          value={email}
          onChange={setEmail}
          placeholder="you@example.com"
          errors={errors}
        />
        <p className="text-xs text-coffee-soft">
          At least one contact (phone or email) is required.
        </p>
        {firstErrorFor(errors, "contact") && (
          <p className="text-sm text-terracotta-dark">
            {firstErrorFor(errors, "contact")}
          </p>
        )}

        <Field
          label="Pickup time"
          name="estimatedPickupTime"
          type="datetime-local"
          value={pickup}
          onChange={setPickup}
          min={minPickupValue()}
          max={maxPickupValue()}
          required
          errors={errors}
        />

        <div className="border-t border-cream-300 pt-4">
          <div className="flex items-center justify-between">
            <span className="text-sm text-coffee-soft">Total</span>
            <span className="font-display text-2xl font-semibold text-espresso">
              {formatMoney(subtotal)}
            </span>
          </div>
          <p className="mt-1 text-xs text-coffee-soft/70">
            Online payment will be added soon. For now your order is recorded
            and the cafe is notified.
          </p>
        </div>

        {firstErrorFor(errors, FORM_LEVEL_KEY) && (
          <p className="text-sm text-terracotta-dark">
            {firstErrorFor(errors, FORM_LEVEL_KEY)}
          </p>
        )}
        {firstErrorFor(errors, "items") && (
          <p className="text-sm text-terracotta-dark">
            {firstErrorFor(errors, "items")}
          </p>
        )}

        {verificationFailed && (
          <div
            role="alert"
            className="rounded-xl border border-terracotta/30 bg-terracotta/5 p-3 text-sm"
          >
            <p className="text-espresso">
              We couldn't check current prices, so we can't place the order
              yet.
            </p>
            <button
              type="button"
              onClick={() => retryVerification()}
              className="mt-1 font-medium text-terracotta-dark underline"
            >
              Try again
            </button>
          </div>
        )}

        <button
          type="submit"
          disabled={mutation.isPending || !isVerified || !isAcceptingOrders}
          className={`w-full ${BTN_PRIMARY_LG}`}
        >
          {mutation.isPending
            ? "Placing order…"
            : !isAcceptingOrders
              ? "Not taking orders right now"
              : isVerifying
                ? "Checking prices…"
                : verificationFailed
                  ? "Prices unavailable"
                  : "Place order"}
        </button>
      </form>
    </section>
  );
}

function Field({
  label,
  name,
  value,
  onChange,
  type = "text",
  required,
  placeholder,
  min,
  max,
  errors,
}: {
  label: string;
  name: string;
  value: string;
  onChange: (v: string) => void;
  type?: string;
  required?: boolean;
  placeholder?: string;
  min?: string;
  max?: string;
  errors: Record<string, string[]>;
}) {
  const fieldErrors = errorsFor(errors, name);
  return (
    <div>
      <label
        className="block text-xs font-medium uppercase tracking-wide text-coffee-soft"
        htmlFor={name}
      >
        {label}
        {required && <span className="text-terracotta"> *</span>}
      </label>
      <input
        id={name}
        name={name}
        type={type}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        required={required}
        placeholder={placeholder}
        min={min}
        max={max}
        className="mt-1 block w-full rounded-md border border-cream-300 bg-white px-3 py-2 text-sm text-espresso shadow-sm focus:border-terracotta focus:outline-none focus:ring-1 focus:ring-terracotta"
      />
      {fieldErrors && fieldErrors.length > 0 && (
        <p className="mt-1 text-xs text-terracotta-dark">{fieldErrors[0]}</p>
      )}
    </div>
  );
}

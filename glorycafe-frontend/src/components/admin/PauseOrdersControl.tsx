import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { setOrderPause } from "../../api/admin";
import { useShopStatus } from "../../hooks/useShopStatus";

/** Matches the server's cap, so the field cannot compose a 400. */
const MAX_REASON = 200;

/**
 * The barista's stop tap.
 *
 * One press stops orders — no dialog, no reason required. The person
 * reaching for this has a queue in front of them and a milk jug in one
 * hand, and anything that asks a question first is a thing they will not
 * use. The reason is offered afterwards, when there is a spare moment.
 *
 * While paused it renders as a band that cannot be missed. That is the
 * whole mitigation for the decision not to auto-resume: nothing turns
 * ordering back on by itself, so the panel has to keep saying so.
 */
export default function PauseOrdersControl() {
  const { status } = useShopStatus();
  const queryClient = useQueryClient();
  const [reason, setReason] = useState("");

  const mutation = useMutation({
    mutationFn: setOrderPause,
    onSuccess: () => {
      // The banner must reflect the tap immediately, not at the next poll.
      void queryClient.invalidateQueries({ queryKey: ["shop", "status"] });
    },
  });

  if (!status) return null;

  const paused = status.ordersPaused;

  if (!paused) {
    return (
      <div className="mb-4 flex items-center justify-between gap-3 rounded-lg border border-stone-300 bg-white px-4 py-3">
        <p className="text-sm text-stone-600">
          Taking online orders.
        </p>
        <button
          type="button"
          onClick={() => mutation.mutate({ paused: true })}
          disabled={mutation.isPending}
          className="rounded-full bg-red-700 px-4 py-1.5 text-sm font-semibold text-white hover:bg-red-800 disabled:opacity-50"
        >
          {mutation.isPending ? "Pausing…" : "Pause orders"}
        </button>
      </div>
    );
  }

  return (
    <div
      role="status"
      className="mb-4 rounded-lg border-2 border-red-600 bg-red-50 px-4 py-3"
    >
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <p className="font-semibold text-red-800">
            Orders are paused
            {status.pauseReason ? ` — “${status.pauseReason}”` : ""}
          </p>
          <p className="text-sm text-red-700">
            Customers cannot order online. This stays off until you turn it
            back on.
          </p>
        </div>
        <button
          type="button"
          onClick={() => mutation.mutate({ paused: false })}
          disabled={mutation.isPending}
          className="rounded-full bg-emerald-700 px-4 py-1.5 text-sm font-semibold text-white hover:bg-emerald-800 disabled:opacity-50"
        >
          {mutation.isPending ? "Resuming…" : "Resume orders"}
        </button>
      </div>

      <div className="mt-3 flex flex-wrap items-center gap-2">
        <input
          type="text"
          value={reason}
          onChange={(e) => setReason(e.target.value)}
          maxLength={MAX_REASON}
          placeholder="Tell customers why (optional)"
          className="min-w-0 flex-1 rounded border border-red-300 px-3 py-1.5 text-sm"
        />
        <button
          type="button"
          onClick={() => mutation.mutate({ paused: true, reason })}
          disabled={mutation.isPending}
          className="rounded-full border border-red-400 px-3 py-1.5 text-sm text-red-800 hover:bg-red-100 disabled:opacity-50"
        >
          Save message
        </button>
      </div>

      {/* Said plainly, because it is easy to assume an admin field is
          internal. This one is on the storefront for everyone. */}
      <p className="mt-1.5 text-xs text-red-700/80">
        This message is shown publicly on the website.
      </p>

      {mutation.isError && (
        <p className="mt-2 text-sm text-red-800">
          That didn't save. Orders are still paused — try again.
        </p>
      )}
    </div>
  );
}

/**
 * Shown while a lazily-loaded route is being fetched.
 *
 * Deliberately quiet. This appears for a few hundred milliseconds, once
 * per session, and a spinner that flashes on a fast connection reads as a
 * glitch rather than as progress.
 */
export default function RouteFallback() {
  return (
    <div
      className="flex min-h-[50vh] items-center justify-center"
      role="status"
      aria-live="polite"
    >
      <span className="text-sm text-stone-500">Loading…</span>
    </div>
  );
}

/**
 * Where the server puts a failure that belongs to no single field.
 * Mirrors `ValidationException.FormLevelKey` on the API side.
 */
export const FORM_LEVEL_KEY = "_";

/**
 * Looks up a field's validation messages regardless of casing.
 *
 * This exists because the two sides never agreed. The API names errors
 * after its C# properties — `CustomerFirstName`, `EstimatedPickupTime` —
 * and the form names its inputs after the JSON it sends —
 * `customerFirstName`, `estimatedPickupTime`. A plain `errors[name]`
 * lookup therefore matched nothing, and **no per-field message has ever
 * appeared on the checkout**: the customer got a form that refused to
 * submit and said nothing about why.
 *
 * Normalising here rather than renaming the inputs keeps `name` doing its
 * real job — it is the input's `id`, its `htmlFor`, and what a browser
 * autofills against.
 */
export function errorsFor(
  errors: Record<string, string[]>,
  key: string,
): string[] | undefined {
  const exact = errors[key];
  if (exact?.length) return exact;

  const wanted = key.toLowerCase();

  for (const [candidate, messages] of Object.entries(errors)) {
    if (candidate.toLowerCase() === wanted && messages.length > 0) {
      return messages;
    }
  }

  return undefined;
}

/** The first message for a field, or null when it has none. */
export function firstErrorFor(
  errors: Record<string, string[]>,
  key: string,
): string | null {
  return errorsFor(errors, key)?.[0] ?? null;
}

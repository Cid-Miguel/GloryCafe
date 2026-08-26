import { describe, expect, it } from "vitest";
import { FORM_LEVEL_KEY, errorsFor, firstErrorFor } from "./validationErrors";

/**
 * These are written against the SHAPE THE SERVER ACTUALLY SENDS, captured
 * from a real 400:
 *
 *   {"CustomerFirstName":["First name is required."],
 *    "Contact":["At least one contact method..."],
 *    "EstimatedPickupTime":["Pickup time must be at least 10 minutes..."]}
 *
 * PascalCase, after the C# property names. The form asks for
 * "customerFirstName". That mismatch is the bug this file exists for.
 */
const serverErrors: Record<string, string[]> = {
  CustomerFirstName: ["First name is required."],
  CustomerPhone: ["Phone format is invalid."],
  Contact: ["At least one contact method (phone or email) is required."],
  EstimatedPickupTime: ["Pickup time must be at least 10 minutes from now."],
  [FORM_LEVEL_KEY]: ["The cafe has paused online orders for the moment."],
};

describe("errorsFor", () => {
  /**
   * The regression that matters. Before this, every one of these
   * returned undefined and the customer saw a form that would not
   * submit and gave no reason.
   */
  it("finds a server error from the camelCase name the form uses", () => {
    expect(errorsFor(serverErrors, "customerFirstName")).toEqual([
      "First name is required.",
    ]);
    expect(errorsFor(serverErrors, "estimatedPickupTime")).toEqual([
      "Pickup time must be at least 10 minutes from now.",
    ]);
    expect(errorsFor(serverErrors, "customerPhone")).toEqual([
      "Phone format is invalid.",
    ]);
  });

  it("still finds keys that already match exactly", () => {
    expect(errorsFor(serverErrors, "Contact")).toHaveLength(1);
    expect(errorsFor(serverErrors, FORM_LEVEL_KEY)).toHaveLength(1);
  });

  it("returns nothing for a field with no error", () => {
    expect(errorsFor(serverErrors, "customerLastName")).toBeUndefined();
    expect(errorsFor({}, "customerFirstName")).toBeUndefined();
  });

  /**
   * An empty array is "no error" as far as the UI is concerned, and
   * rendering `messages[0]` of one would print "undefined".
   */
  it("treats an empty list as no error", () => {
    expect(errorsFor({ CustomerFirstName: [] }, "customerFirstName")).toBeUndefined();
    expect(firstErrorFor({ CustomerFirstName: [] }, "customerFirstName")).toBeNull();
  });

  it("hands back the first message, or null", () => {
    expect(firstErrorFor(serverErrors, "customerFirstName")).toBe(
      "First name is required.",
    );
    expect(firstErrorFor(serverErrors, "nothingHere")).toBeNull();
  });
});

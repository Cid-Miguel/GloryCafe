import { describe, expect, it } from "vitest";
import { formatMoney } from "./money";

/**
 * Money rendering. Small surface, but it replaced a hardcoded "$" plus
 * toFixed(2) that lived in five files — which meant five places making
 * their own rounding decision about a number a customer pays.
 */
describe("formatMoney", () => {
  it("renders Australian dollars", () => {
    expect(formatMoney(4.5)).toBe("$4.50");
  });

  it("always shows two decimals", () => {
    expect(formatMoney(6)).toBe("$6.00");
    expect(formatMoney(6.1)).toBe("$6.10");
  });

  it("groups thousands", () => {
    expect(formatMoney(1234.5)).toBe("$1,234.50");
  });

  it("renders zero rather than an empty string", () => {
    expect(formatMoney(0)).toBe("$0.00");
  });

  /**
   * Intl rounds half away from zero here, which matches what the server
   * shows for the same decimal. The point of the assertion is that
   * rounding happens in one place and is stated, not that this exact
   * behaviour is desirable — money is computed server-side and this is
   * only presentation.
   */
  it("rounds to the cent", () => {
    expect(formatMoney(4.005)).toBe("$4.01");
    expect(formatMoney(4.004)).toBe("$4.00");
  });
});

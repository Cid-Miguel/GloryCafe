# GC-004 — Protect Order Pricing Invariants

## Task Information

**Task ID:** GC-004
**Sprint:** Sprint 2 — Order Integrity
**Status:** Entregada (commit 1fdde7a) **Project:** Glory Cafe
**Planner / Auditor:** Codex
**Implementer:** Claude Code
**Reviewer:** ChatGPT

---

## Context

GC-001 identified the absence of automated tests.

GC-003 created the backend testing foundation and confirmed that the current
order pricing logic is not easily testable in isolation.

Current findings:

- Product prices and order totals are recomputed by the server.
- Product names and prices are stored as snapshots in each order item.
- The relevant pricing logic currently lives inside
  `CreateOrderCommandHandler`.
- The handler also coordinates persistence, transactions, daily order
  numbering and external services.
- Testing the complete handler may require excessive infrastructure or mocks.

Before integrating payments, Glory Cafe must protect the rules that determine
what the customer is charged.

---

## Objective

Protect the server-side order pricing behavior with a small, high-value set of
automated unit tests.

The task may perform the minimum production-code refactoring required to make
the pricing rules testable.

Observable application behavior and API contracts must not change.

---

## Pricing Invariants

Verify the current implementation and protect these rules:

1. Product prices come from trusted server-side product data.
2. Prices or totals supplied by the client are never trusted.
3. Every order item stores a snapshot of the product name.
4. Every order item stores a snapshot of the current server-side unit price.
5. A line total equals server-side unit price multiplied by quantity.
6. The order total equals the sum of all line totals.
7. Money calculations use `decimal`.
8. Missing products cannot produce a valid priced order.
9. Unavailable products cannot produce a valid priced order.
10. Invalid quantities remain rejected by the appropriate validation layer.

Do not assume that every rule is already implemented correctly. Verify each
one against the current code.

---

## Planning Gate

Before editing code:

1. Read:
   - `AGENTS.md`
   - `docs/CURRENT-STATE.md`
   - `docs/tasks/003-create-backend-testing-foundation.md`
   - this task
2. Inspect:
   - `CreateOrderCommandHandler`
   - the order command and validator
   - related DTOs
   - `Order`, `OrderItem` and `Product`
   - persistence and notification interfaces used by the handler
3. Identify where every pricing invariant is currently enforced.
4. Present at least two viable testing approaches.
5. Compare the approaches regarding:
   - architecture;
   - test isolation;
   - coupling;
   - maintainability;
   - security;
   - amount of production-code change;
   - number and usefulness of mocks.
6. Recommend the smallest maintainable approach.
7. List every production and test file that would be modified.

Do not begin implementation until the plan has been reviewed and approved.

---

## Possible Approaches to Evaluate

### Approach A — Test the existing handler

Test `CreateOrderCommandHandler` using controlled dependencies or mocks.

Evaluate:

- whether EF Core execution strategies and transactions make the test fragile;
- how many mocks are needed;
- whether the test verifies behavior or implementation details;
- whether missing and unavailable products can be verified cleanly.

### Approach B — Extract a pure pricing component

Extract only the pricing and snapshot construction logic into a small,
testable component.

The component should:

- receive trusted product data and requested quantities;
- calculate item snapshots and totals;
- avoid EF Core, HTTP, files, network and environment configuration;
- return deterministic results.

Do not build a generic pricing framework, discount engine or speculative
abstraction.

The exact design and location must follow the existing architecture and be
justified in the plan.

---

## Scope

Allowed:

- Add focused unit tests for order pricing invariants.
- Make the minimum production-code refactor required for meaningful unit tests.
- Add or adjust project references required by the test project.
- Update documentation directly affected by an architectural change.
- Preserve existing API contracts and runtime behavior.

---

## Out of Scope

Do not:

- integrate Stripe;
- add discounts, taxes, promotions or delivery fees;
- change API request or response contracts;
- change the database schema;
- create or modify migrations;
- alter daily order numbering;
- connect tests to PostgreSQL;
- create integration or end-to-end tests;
- redesign the entire domain model;
- introduce generic repositories or broad service frameworks;
- modify frontend, authentication or admin functionality;
- pursue an arbitrary code-coverage percentage;
- refactor unrelated code.

Report unrelated findings separately.

---

## Testing Principles

Write only tests that protect meaningful behavior.

Every test must answer:

> What realistic regression, pricing error or security failure would this test
> detect?

Prefer:

- deterministic tests;
- database-independent tests;
- one behavior per test;
- descriptive test names;
- direct assertions;
- realistic `decimal` values and quantities;
- tests that survive harmless internal refactoring.

Avoid:

- testing private implementation details;
- excessive mocking;
- duplicated validation tests;
- testing .NET, EF Core or xUnit behavior;
- broad tests with unrelated assertions;
- adding packages that are not necessary.

Do not add a mocking or assertion library unless the approved approach
genuinely requires it and the dependency is justified.

---

## Minimum Required Behaviors

The final test set should protect at least:

1. A product uses its trusted server-side price.
2. Quantity greater than one produces the correct line total.
3. Multiple products produce the correct order total.
4. Product name snapshots are preserved.
5. Unit-price snapshots are preserved.
6. A missing product is rejected.
7. An unavailable product is rejected.
8. Client manipulation cannot override the trusted price or total.

Some rejection cases may correctly remain at handler level rather than inside
an extracted pricing component.

The plan must identify the correct layer for every test.

Do not add more tests unless they protect a distinct risk.

---

## Security Requirements

- Never trust client-supplied price, total, availability, role or payment data.
- Do not weaken validation or authorization to make tests easier.
- Do not expose or read User Secrets.
- Do not connect to a real database or external service.
- Do not log customer information or sensitive configuration.
- Ensure manipulated input cannot result in an underpriced order.
- Review duplicate product IDs in one request.
- Review quantity boundaries and multiplication behavior.
- Review decimal precision and rounding assumptions.
- Justify every new dependency.

---

## Acceptance Criteria

The task is complete when:

- the location and responsibility of pricing logic are clear;
- a minimal set of high-value tests protects the pricing invariants;
- all new unit tests are deterministic and database-independent;
- server-side prices remain the source of truth;
- product-name and unit-price snapshots are verified;
- missing and unavailable products remain rejected;
- observable production behavior is unchanged;
- API contracts are unchanged;
- `dotnet build` succeeds with zero errors;
- `dotnet test` succeeds;
- `git diff --check` reports no problems;
- no unrelated files are modified;
- the final diff is reviewed;
- remaining architectural debt and risks are reported;
- the implementing agent makes no commit.

---

## Required Verification

From `glorycafe-api/`:

```bash
dotnet restore
dotnet build
dotnet test
```

From the repository root:

```bash
git diff --check
git status --short
git diff --stat
```

---

## Deliverables

Report:

1. Current location of each pricing invariant.
2. Approaches considered.
3. Trade-offs of each approach.
4. Recommended design and justification.
5. Production files modified.
6. Test files created or modified.
7. Tests added and the risk protected by each test.
8. New packages, if any, and why they were necessary.
9. Commands executed and exact results.
10. Security findings.
11. Remaining limitations or deferred decisions.
12. Final `git diff --stat`.

Do not commit.
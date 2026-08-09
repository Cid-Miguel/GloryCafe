# GC-005 — Design Order Workflow Integration Testing

## Task Information

**Task ID:** GC-005
**Sprint:** Sprint 3 — Order Workflow Confidence
**Status:** Entregada (commit 1b8d77b) **Project:** Glory Cafe
**Planner / Auditor:** Codex
**Implementer:** Not applicable during this task
**Reviewer:** ChatGPT
**Final decision:** Project owner

---

## Context

GC-003 created the backend unit-testing foundation.

GC-004 extracted and protected the order-pricing rules with deterministic unit
tests.

The following behavior is now covered in isolation:

- trusted server-side prices;
- product-name and unit-price snapshots;
- line totals;
- order totals;
- duplicate product consolidation;
- missing and unavailable products;
- quantity validation boundaries.

However, the complete order-creation workflow remains untested.

`CreateOrderCommandHandler` coordinates responsibilities that cannot be
validated adequately through the current pure unit tests:

- loading products through EF Core;
- executing the operation through the configured execution strategy;
- opening and committing a transaction;
- assigning the daily order number;
- persisting the order and its items;
- preserving pricing results in the database;
- publishing real-time notifications;
- sending email after order creation;
- avoiding partial persistence when the operation fails.

The application uses PostgreSQL-specific behavior. A test strategy that replaces
PostgreSQL with an incompatible provider could produce false confidence.

Before implementing integration tests, Glory Cafe needs a safe, repeatable and
proportionate testing design.

---

## Objective

Design the smallest reliable integration-testing strategy for the order
creation workflow.

The strategy must provide realistic confidence in persistence and transaction
behavior without:

- accessing development or production data;
- requiring manual database cleanup;
- introducing excessive infrastructure;
- testing unrelated functionality;
- starting Stripe integration;
- implementing the test infrastructure during this task.

This task produces an approved technical design. It does not implement tests.

---

## Primary Question

Determine:

> What is the smallest safe testing environment that can verify the real order
> creation workflow with sufficient PostgreSQL fidelity?

---

## Planning Gate

Before recommending a design:

1. Read:
   - `AGENTS.md`
   - `CLAUDE.md`
   - `docs/CURRENT-STATE.md`
   - `docs/tasks/003-create-backend-testing-foundation.md`
   - `docs/tasks/004-protect-order-pricing-invariants.md`
   - this task

2. Inspect:
   - `CreateOrderCommandHandler`
   - `IApplicationDbContext`
   - the EF Core `DbContext`
   - PostgreSQL registration and configuration
   - transaction and execution-strategy usage
   - daily order-number generation
   - advisory-lock implementation, if applicable
   - database migrations
   - startup migration and seed behavior
   - notification and email abstractions
   - the existing test project
   - repository `.gitignore`
   - current local development configuration

3. Trace the complete successful order-creation workflow.

4. Identify all external or infrastructure dependencies used by the handler.

5. Identify which parts require real PostgreSQL behavior and which can safely be
   replaced with fakes or test doubles.

6. Compare the candidate strategies defined below.

7. Recommend one strategy and justify why it is the smallest reliable option.

8. Describe the likely implementation for the future GC-006 task without
   modifying files.

Do not implement the selected strategy during GC-005.

---

## Candidate Strategies To Compare

### Strategy A — PostgreSQL Testcontainers

Run a disposable PostgreSQL container for the integration-test suite.

Evaluate:

- database fidelity;
- isolation;
- startup time;
- Docker dependency;
- developer onboarding;
- CI compatibility;
- migration execution;
- cleanup;
- parallel test execution;
- package and maintenance cost.

---

### Strategy B — Dedicated Local PostgreSQL Test Database

Use the locally installed PostgreSQL server with a database reserved
exclusively for automated tests.

Evaluate:

- risk of connecting to the wrong database;
- setup requirements;
- repeatability;
- cleanup and isolation;
- CI portability;
- secret management;
- differences between developer machines;
- possibility of accidental data loss.

---

### Strategy C — SQLite

Run integration-style tests using SQLite instead of PostgreSQL.

Evaluate:

- transaction behavior;
- SQL compatibility;
- decimal behavior;
- PostgreSQL-specific features;
- advisory locks;
- execution strategies;
- migrations;
- risk of false confidence.

Do not recommend SQLite merely because it is easy to configure.

---

### Strategy D — EF Core InMemory Provider

Use EF Core's in-memory provider.

Evaluate:

- whether it tests relational persistence at all;
- transaction support;
- constraints;
- query behavior;
- PostgreSQL fidelity;
- value as an integration-testing tool.

Do not treat a successful in-memory test as evidence that PostgreSQL behavior
works.

---

### Strategy E — Handler Tests With Fakes or Mocks

Test the handler without a real database by replacing infrastructure
dependencies.

Evaluate:

- amount of mocking required;
- coupling to implementation details;
- whether transactions and persistence can be meaningfully verified;
- usefulness after GC-004 already covered pure pricing behavior;
- maintenance cost.

---

### Strategy F — Hybrid Approach

Use real PostgreSQL for persistence-critical behavior and test doubles only for
external side effects such as:

- email;
- SignalR or real-time notifications;
- system clock, when appropriate;
- non-database services.

Evaluate whether this provides the best balance between fidelity and scope.

---

## Required Design Decisions

The plan must explicitly recommend how to handle:

### Database lifecycle

- creation;
- migrations;
- optional seed data;
- cleanup;
- disposal;
- failure recovery.

### Test isolation

Determine whether each test should use:

- a fresh database;
- a fresh schema;
- transaction rollback;
- table truncation;
- another documented mechanism.

The selected mechanism must prevent tests from affecting one another.

### Parallel execution

Determine whether database integration tests may run in parallel.

If not, explain how parallelism should be disabled or controlled.

### Configuration safety

The design must ensure tests cannot connect accidentally to:

- the development database;
- a demo database;
- staging;
- production.

Include fail-fast safeguards.

### Startup behavior

The application currently performs migration and seeding behavior during
startup.

Determine whether integration tests should:

- start the full API;
- instantiate infrastructure directly;
- execute migrations explicitly;
- bypass production startup orchestration.

Do not assume the normal application startup path is safe for tests.

### External side effects

Email and real-time notifications must not reach real recipients or clients.

Recommend suitable fakes or collectors that allow assertions without external
communication.

### Test data

Define how products and other required entities should be created.

Prefer explicit per-test fixtures over dependence on global development seed
data unless there is a strong justification.

### Secrets

No password or connection string may be committed.

Recommend how local and CI test configuration should be supplied safely.

### CI readiness

The initial implementation does not need to add CI, but the selected strategy
must be reasonably portable to a future CI pipeline.

---

## High-Value Scenarios For Future Implementation

Evaluate which of these scenarios belong in the first integration-test suite:

1. A valid order is persisted with its items.
2. Persisted totals match the pricing calculation.
3. Product-name and unit-price snapshots are persisted correctly.
4. Duplicate requested products are consolidated correctly.
5. A missing product creates no order.
6. An unavailable product creates no order.
7. Invalid quantities are rejected before persistence.
8. A failure during the transactional operation leaves no partial order.
9. Daily order numbers are assigned correctly.
10. Concurrent order creation does not generate duplicate daily numbers.
11. Email is triggered only after successful persistence.
12. Real-time notification is triggered only after successful persistence.

Classify each scenario as:

- essential for the first implementation;
- valuable but deferred;
- better covered elsewhere.

Do not recommend every possible test by default.

---

## Security Requirements

The recommended strategy must:

- never use production credentials;
- never connect to production, staging or demo data;
- fail immediately if the database target is not explicitly marked for tests;
- use disposable or isolated test data;
- prevent real email delivery;
- prevent real external notifications;
- avoid logging secrets or customer data;
- avoid dependence on personal machine configuration when practical;
- document any Docker or PostgreSQL prerequisite;
- minimize the chance of destructive cleanup against the wrong database.

A database-cleanup strategy must include a safety guard before dropping,
truncating or resetting anything.

---

## Out of Scope

Do not:

- create the integration-test project;
- add Testcontainers or other packages;
- modify production code;
- change database migrations;
- change startup migration behavior;
- create CI workflows;
- implement Stripe;
- create frontend or end-to-end tests;
- redesign order-number generation;
- resolve the aggregated quantity greater than 99 decision;
- change email or notification behavior;
- commit files other than this task document.

Report unrelated findings separately.

---

## Evaluation Criteria

Compare each viable strategy using:

- PostgreSQL fidelity;
- confidence provided;
- security;
- isolation;
- determinism;
- execution speed;
- local setup cost;
- CI portability;
- maintenance cost;
- debugging experience;
- number of new dependencies;
- changes required to production code;
- suitability for a solo developer;
- ability to grow with the project.

Use explicit trade-offs. Do not select a strategy only because it is currently
popular.

---

## Acceptance Criteria

GC-005 is complete when:

- the existing order workflow has been traced;
- its infrastructure dependencies have been identified;
- PostgreSQL-specific behavior has been documented;
- all candidate strategies have been evaluated honestly;
- one strategy has been recommended;
- database lifecycle and isolation have been designed;
- configuration safety guards have been defined;
- external side effects have a proposed test-double strategy;
- the first high-value scenarios have been prioritized;
- likely packages and files for GC-006 have been identified;
- risks, prerequisites and deferred decisions have been reported;
- no implementation or production code has been changed;
- no commit has been made by the planner.

---

## Required Deliverables

Report:

1. Current workflow trace.
2. Infrastructure dependency map.
3. PostgreSQL-specific behaviors.
4. Strategy comparison.
5. Recommended strategy.
6. Reasons rejected strategies were not selected.
7. Database lifecycle design.
8. Test-isolation design.
9. Parallel-execution recommendation.
10. Configuration and secret-safety design.
11. External side-effect strategy.
12. Prioritized first test scenarios.
13. Expected packages for GC-006.
14. Expected files for GC-006.
15. Local prerequisites.
16. Future CI considerations.
17. Security risks and safeguards.
18. Deferred decisions.
19. Final recommendation.

Do not modify implementation files.
Do not add packages.
Do not commit.
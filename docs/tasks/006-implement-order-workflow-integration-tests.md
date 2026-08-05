# GC-006 — Implement Order Workflow Integration Tests

## Goal

Implement the first integration test suite for the CreateOrder workflow using a disposable PostgreSQL database through Testcontainers.

The objective is to validate the complete application workflow (Application + Infrastructure + PostgreSQL) rather than isolated business rules already covered by unit tests.

This task implements the architecture approved in GC-005.

---

## Scope

Implement:

- New integration test project:
  - `GloryCafe.IntegrationTests`
- PostgreSQL Testcontainers fixture.
- Automatic execution of EF Core migrations.
- Safe database cleanup between tests.
- Fake implementations for:
  - `IClock`
  - `IEmailSender`
  - `IOrderNotificationService`
- Infrastructure required to execute MediatR handlers against a real PostgreSQL instance.
- First happy-path integration tests for `CreateOrder`.

---

## Happy Path Requirements

Implement integration tests that verify:

### Order Persistence

A valid order:

- is successfully created;
- is persisted in PostgreSQL;
- contains the expected number of items.

---

### Pricing Persistence

Verify:

- UnitPrice comes from Product.Price.
- TotalAmount equals the sum of all line totals.
- Snapshots are persisted correctly.

---

### Snapshot Persistence

Verify that persisted OrderItems contain:

- ProductNameSnapshot
- UnitPrice

and that they match the Product values at creation time.

---

### Duplicate Consolidation

Verify duplicated ProductIds are consolidated before persistence.

---

### Daily Order Number

Verify an order receives a valid DailyOrderNumber using the existing allocator.

No concurrency testing yet.

---

### External Services

Verify:

- notification is sent after successful persistence;
- email is sent after successful persistence;

using fake implementations only.

No external services should be contacted.

---

## Infrastructure Requirements

Use PostgreSQL Testcontainers.

Requirements:

- disposable container;
- automatic migrations;
- deterministic FakeClock;
- deterministic cleanup;
- isolated database for every test.

The integration suite must never depend on a developer's local PostgreSQL installation.

---

## Cleanup

Database cleanup must:

- reset all application tables;
- restart identities if required;
- never execute against a non-test database.

Implement an explicit safety guard before cleanup.

---

## Out of Scope

Do NOT implement:

- concurrent allocator tests;
- rollback stress tests;
- performance tests;
- HTTP/API end-to-end tests;
- SignalR integration;
- real email provider;
- Docker Compose;
- production deployment.

---

## Constraints

- No production behavior changes.
- No Application business rule changes.
- No pricing changes.
- No OrderNumber allocator changes.
- No new domain abstractions.
- No SQLite.
- No EF InMemory.
- No mocking framework.
- No commit.

---

## Deliverables

Production:

- New Integration Test project.
- PostgreSQL Testcontainer fixture.
- Infrastructure classes.
- Fake services.
- Happy-path integration tests.

Documentation:

Implementation report including:

1. Files created.
2. Packages added.
3. Test scenarios implemented.
4. Build result.
5. Test result.
6. Docker/Testcontainers verification.
7. Safety mechanisms.
8. Remaining deferred work.

---

## Verification

Must execute successfully:

```bash
dotnet restore

dotnet build

dotnet test

git diff --check
```

Report exact outputs.

---

## Acceptance Criteria

The task is complete when:

- PostgreSQL starts automatically using Testcontainers.
- Migrations execute automatically.
- Tests run against a disposable PostgreSQL instance.
- Happy-path CreateOrder integration tests pass.
- Fake services replace external dependencies.
- No real email is sent.
- No real notifications are sent.
- Build succeeds.
- All tests pass.
- No production behavior changes.

---

## Notes

This task implements the design approved in GC-005.

Future scenarios including rollback behavior, allocator concurrency, transactional failures and stress testing will be addressed in subsequent tasks.
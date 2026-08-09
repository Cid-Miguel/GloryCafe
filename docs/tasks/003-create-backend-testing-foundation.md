# GC-003 — Create Backend Testing Foundation

## Task Information

**Task ID:** GC-003

**Sprint:** Sprint 1 – Software Confidence

**Status:** Entregada (commit 05c4c13) **Owner:** Claude Code

**Reviewer:** ChatGPT

**Project:** Glory Cafe

---

# Context

The Project Reactivation Audit (GC-001) confirmed that the backend currently has no test project.

As a result:

- `dotnet test` executes no tests.
- There is no testing infrastructure.
- Future development (payments, pricing, ordering) would proceed without automated validation.

Before implementing new business features we must establish a professional testing foundation.

This task creates the infrastructure only.

---

# Objective

Create the minimum professional backend testing infrastructure required to support future unit tests.

The goal is **not** to increase coverage.

The goal is to enable safe development.

---

# Scope

Allowed:

- Create the backend test project.
- Follow the current solution structure.
- Use Microsoft's recommended testing approach for ASP.NET Core / .NET 9.
- Add only the packages that are truly necessary.
- Configure project references correctly.
- Ensure `dotnet test` executes successfully.
- Add one meaningful example test if an isolated domain rule already exists.
- If no suitable domain rule exists, add one infrastructure smoke test only.

---

# Out of Scope

Do NOT:

- modify production code
- refactor existing services
- implement business tests
- create integration tests
- connect to PostgreSQL
- introduce Docker changes
- modify migrations
- touch Stripe
- improve unrelated code

Stay focused on testing infrastructure.

---

# Engineering Principles

Follow MADS principles.

Prioritize:

- simplicity
- maintainability
- minimal dependencies
- clean architecture
- readability

Avoid:

- unnecessary abstractions
- unnecessary mocking
- unnecessary packages
- overengineering

Every decision should have a clear justification.

---

# Testing Principles

The objective is NOT maximizing coverage.

The objective is protecting business risk.

Create only the infrastructure required for valuable future tests.

Prefer:

- deterministic tests
- isolated tests
- fast execution

Avoid:

- brittle tests
- duplicated tests
- framework testing
- implementation-detail testing

---

# Security Considerations

Do not:

- weaken production code
- bypass validations
- expose secrets
- connect to production resources
- disable security features

Testing infrastructure must not reduce application security.

---

# Acceptance Criteria

The task is complete when:

- backend test project exists
- project is added to the solution
- project references are correct
- `dotnet test` executes successfully
- no production code has been modified
- architecture remains consistent
- documentation is updated only if necessary

---

# Deliverables

Provide:

1. Files created
2. Packages added
3. Solution changes
4. Commands executed
5. Test execution results
6. Design decisions
7. Git diff summary

Do not commit.

---

# Execution Rules

Think before implementing.

Prefer the smallest correct solution.

If multiple approaches exist:

- explain the trade-offs
- choose the simplest maintainable solution
- explain why

Do not continue beyond this task.

If additional improvements are discovered, report them separately instead of implementing them.
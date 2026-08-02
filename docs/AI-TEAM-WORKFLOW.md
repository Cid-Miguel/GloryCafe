# AI Team Workflow — Glory Cafe

## Purpose

Use Codex and Claude Code as a small, controlled engineering team.

The core rule is:

> One agent implements. The other reviews. The repository is the shared source of truth.

Do not let two agents edit the same working tree at the same time.

## Recommended roles

### Architect / Product Engineer

Use this role before implementation when requirements or architecture are unclear.

Responsibilities:

- Understand the business need.
- Define acceptance criteria.
- Inspect the current architecture.
- Propose a small vertical slice.
- Identify risks and product decisions.
- Avoid editing code initially.

Prompt:

```text
Act as the Architect and Product Engineer for Glory Cafe.

Read AGENTS.md, the relevant documentation and the current code.
Do not edit files.

For this need:
[DESCRIBE THE NEED]

Return:
1. expected behavior;
2. acceptance criteria;
3. user flow;
4. affected layers and likely files;
5. security and data risks;
6. a small implementation plan;
7. only the decisions that genuinely block implementation.

Separate verified facts from assumptions.
```

### Implementer

Use one agent only for the active implementation.

Responsibilities:

- Implement the approved task.
- Preserve architecture boundaries.
- Run relevant verification.
- Report exactly what changed.
- Avoid expanding the scope.

Prompt:

```text
Act as the Implementer for Glory Cafe.

Read AGENTS.md and:
[PATH TO THE TASK FILE]

Before editing:
- inspect the current implementation;
- check git status;
- summarize the plan;
- identify affected files.

Implement only the agreed task.
Run relevant verification and review git diff.

Do not commit.
Do not fix unrelated issues.
Do not claim success when a check was not executed or failed.
```

### QA / Code Reviewer

The reviewer should normally be the agent that did not implement the task.

Responsibilities:

- Review the diff and related code.
- Find regressions and missing cases.
- Check backend/frontend contracts.
- Check tests and scope.
- Classify findings by severity.
- Avoid rewriting the entire feature.

Prompt:

```text
Act as QA Engineer and code reviewer for Glory Cafe.

Read AGENTS.md.
Do not edit files yet.

Review the current diff for:
[TASK]

Check:
- functional errors;
- regressions;
- missed acceptance criteria;
- missing validation;
- concurrency issues;
- backend/frontend contract mismatches;
- weak or missing tests;
- unrelated changes.

List findings first, ordered:
Critical, High, Medium, Low.

For each finding include:
- evidence;
- failure scenario;
- affected file or area;
- smallest suggested fix.

If no issues are found, state what was verified.
```

### Security Reviewer

Use this role for authentication, authorization, payments, uploads, personal data,
deployment and dependency changes.

Prompt:

```text
Act as an authorized security reviewer for Glory Cafe.

Read AGENTS.md and review only:
[SCOPE]

Do not edit files yet.

Evaluate:
- authentication and authorization;
- sessions and secrets;
- input validation;
- XSS, CSRF, injection and SSRF where applicable;
- personal data exposure;
- price or state manipulation;
- uploads;
- webhook signatures, replay and idempotency;
- sensitive logging;
- production configuration.

Prioritize concrete, exploitable findings.
For each finding include a mitigation and verification method.
```

## Standard workflow

1. Define the task and acceptance criteria.
2. Save it under `docs/tasks/`.
3. Choose one Implementer.
4. Run build, lint and tests.
5. Use the other agent as QA Reviewer.
6. Correct only confirmed findings.
7. Review the final diff yourself.
8. Make the commit yourself.

Example:

```text
Planning: ChatGPT
Implementation: Codex
Review: Claude Code
Corrections: Codex
Commit: project owner
```

The tools can swap roles between tasks.

## Subagents

Use subagents for independent reading or analysis, such as:

- locating every place where totals are calculated;
- reviewing backend and frontend separately;
- inspecting tests and documentation;
- analysing long logs;
- reviewing a migration impact.

Do not use subagents to:

- edit the same files;
- compensate for an unclear task;
- create several complete competing implementations;
- make unresolved product decisions;
- run destructive operations without supervision.

## Git and parallel work

Start with one working tree.

Only use Git worktrees when two tasks are genuinely independent and you are
comfortable resolving branches and conflicts.

Each worktree must have:

- its own branch;
- one clearly defined task;
- one active implementing agent;
- no overlapping files where possible.

## First task after returning to the project

Do not start with Stripe or a new feature.

Create an audit task that verifies:

1. repository status and branches;
2. installed versions;
3. dependency restoration;
4. PostgreSQL availability;
5. backend build and tests;
6. API startup;
7. frontend lint and build;
8. frontend startup;
9. public ordering flow;
10. admin login and inventory;
11. order workflow and SignalR;
12. password rotation;
13. email in log mode.

Record results in `docs/CURRENT-STATE.md` using:

- Working
- Failing
- Not verified
- Risks
- Recommended next task

## Roadmap after the audit

1. Repair reproducible environment or application failures.
2. Establish automated test coverage.
3. Complete pre-deployment security hardening.
4. Integrate payments safely.
5. Prepare production infrastructure and observability.
6. Pilot the system with the cafe.
7. Extract a reusable ecommerce template after the cafe product is stable.

Do not build a multi-tenant platform before one real business uses the product
successfully.

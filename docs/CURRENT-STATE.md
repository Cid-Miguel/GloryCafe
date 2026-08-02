# Glory Cafe — Current State Audit

Date: 2026-08-02
Auditor role: Technical Auditor (read-only)
Scope: `docs/tasks/001-project-reactivation-audit.md`

No production code was modified. No new dependencies were installed beyond
restoring what is already declared in lockfiles/manifests
(`dotnet restore`, `npm ci`, `dotnet tool restore`). No migrations were
applied. No servers were started (see §7 for why).

---

## 1. Git status, branch, recent commits — **Working**

- Branch: `main`, up to date with `origin/main`
  (`https://github.com/Cid-Miguel/GloryCafe.git`).
- Working tree clean except one untracked file:
  `docs/tasks/001-project-reactivation-audit.md` (this audit's own task file).
- History has a single commit: `b63317a chore: consolidate Glory Cafe into
  monorepo`. There is no deeper history — this appears to be a fresh
  monorepo consolidation, so no per-feature commit history is available.

## 2. Repository structure — **Working, with a documentation mismatch (Risk)**

Actual top-level layout:

```
GloryCafeProject/
├── AGENTS.md, CLAUDE.md, README.md
├── docs/ (AI-TEAM-WORKFLOW.md, tasks/)
├── glorycafe-api/        (backend, Clean Architecture, 4 projects)
└── glorycafe-frontend/   (React + Vite frontend)
```

- **Risk**: `AGENTS.md` §Verification and `docs/SETUP.md` reference
  `GloryCafeAPI/` and `glory-cafe-web/` as folder names. The real folders are
  `glorycafe-api/` and `glorycafe-frontend/`. Commands copy-pasted from
  `AGENTS.md` as-is will fail with "directory not found." `AGENTS.md` itself
  warns "verify actual paths and scripts before execution" — this audit did,
  and confirms the mismatch.
- Backend solution (`GloryCafe.sln`) has 4 projects: `GloryCafe.Domain`,
  `GloryCafe.Application`, `GloryCafe.Infrastructure`, `GloryCafe.API`. No
  test project exists in the solution or on disk (see §5).
- `.github/workflows/` exists under `glorycafe-api/` but is **empty** — no
  CI pipeline is configured.

## 3. Tool versions — **Working**

| Tool | Found | Expected (per docs/SETUP.md) |
|---|---|---|
| .NET SDKs installed | 9.0.312, 9.0.316, 10.0.204 | 9.0.313 |
| Project TargetFramework | `net9.0` (all 4 projects) | net9.0 |
| Node.js | v22.22.2 | 20.13.1 |
| npm | 10.9.7 | — |
| PostgreSQL | Windows service `postgresql-x64-18`, **Running** | 18.3 |

- **Risk**: no `global.json` pins the .NET SDK version. Build succeeded
  using an ambient 9.x/10.x SDK selection, but behavior across machines with
  different default SDKs is not guaranteed to stay identical.
- Node major version (22) is newer than the version documented in SETUP.md
  (20). No build/lint failures were observed under Node 22, so this is a
  documentation drift, not a functional problem.
- `psql` is not on PATH; PostgreSQL is only reachable via its full install
  path or because the service is running. Not a defect, just worth knowing
  for anyone following SETUP.md's verification commands literally.

## 4. Backend restore and build — **Working**

From `glorycafe-api/`:

- `dotnet restore` — succeeded, all 4 projects restored.
- `dotnet build` — **Build succeeded. 0 Warning(s), 0 Error(s).**
- `dotnet tool restore` (installs `dotnet-ef` 9.0.0 from the committed
  `.config/dotnet-tools.json` manifest) — succeeded.

## 5. Backend tests — **Failing (absence of coverage, not a broken test)**

- `dotnet test` from `glorycafe-api/` completes immediately with no test
  projects found — there is **no test project** in the solution.
  `docs/SETUP.md` mentions a `tests/` folder as "empty for now, unit/
  integration tests later," and it was apparently never created.
- Classified as Failing against the roadmap's own stated goal ("Establish
  automated test coverage" is explicitly listed as the step after this
  audit in `docs/AI-TEAM-WORKFLOW.md`), not as a regression.

## 6. Frontend lint and build — **Working**

From `glorycafe-frontend/`:

- `npm ci` — succeeded (215 packages). Reported **9 vulnerabilities (1 low,
  8 high)** via npm's advisory database — see §10.
- `npm run lint` (`eslint .`) — **no errors or warnings.**
- `npm run build` (`tsc -b && vite build`) — **succeeded**, produced
  `dist/` (183 modules, ~426 kB JS / ~41 kB CSS before gzip).

## 7. Configuration required to run both projects — **Not verified (by design)**

Neither the API nor the frontend dev server was started during this audit.
Reason: `Program.cs` calls `await app.Services.InitializeDatabaseAsync()`
on every startup, which runs `_db.Database.MigrateAsync(...)` **and** seeds
an admin user + catalog automatically
(`GloryCafe.Infrastructure/Persistence/Seeding/DbInitializer.cs:31-33`).
There is no separate "check only" startup path — running the API would
apply any pending migrations to whatever database the connection string
points at. The task explicitly forbids applying migrations without
authorization, so this was intentionally not attempted.

What is confirmed instead, by static inspection:

- Backend config layering: `appsettings.json` (committed, secrets blank) →
  `appsettings.Development.json` (gitignored, present locally, but contains
  **no** `ConnectionStrings` or `Jwt:SigningKey` — only `Jwt:Issuer/Audience`
  overrides and log levels) → **User Secrets** (`UserSecretsId
  df799aa6-3381-4500-a282-d2655d2bf29f`; a local secrets store for this ID
  exists on disk under `%APPDATA%\Microsoft\UserSecrets\`, contents not
  read). `Program.cs:107-111` hard-fails at startup if `Jwt:SigningKey` is
  missing or under 32 characters, with a helpful error message pointing at
  `dotnet user-secrets set`.
- Frontend config: `.env` present locally (gitignored) with
  `VITE_API_BASE_URL` set; `.env.example` documents the same key
  (`http://localhost:5089`).
- Required for a full run (not verified end-to-end): PostgreSQL reachable
  at the configured connection string, `Jwt:SigningKey` (≥32 chars) and
  `AdminSeed:Password` set via User Secrets or env vars, `Email:Provider`
  left as `log` (already the committed default) to avoid needing a real
  email API key.

## 8. Migrations and expected database state — **Not verified**

- Three EF Core migrations exist in
  `glorycafe-api/src/GloryCafe.Infrastructure/Persistence/Migrations/`:
  `InitialCreate` (2026-04-26), `AddDailyOrderNumber` (2026-04-30),
  `AddMustChangePassword` (2026-05-07).
- `dotnet ef migrations list --no-connect` confirms these three are the
  full set defined in code. It cannot report which (if any) are applied to
  an actual database without connecting — and connecting was deliberately
  avoided since the API's own startup path would auto-apply pending ones
  (see §7). Whether any local/remote database is currently at, behind, or
  ahead of these three migrations is **unknown**.

## 9. Documented functionality that could not be verified — **Not verified**

Because no servers were started (§7), none of the following documented
flows were exercised, only read in source:

- Public ordering flow (menu → cart → pickup order → confirmation).
- Admin login, forced password rotation on first login
  (`MustChangePassword`), inventory management.
- Order workflow transitions (`Pending → Preparing → Ready → Completed`)
  and SignalR real-time push to the admin dashboard
  (`OrdersHub`, `useOrderNotifications.ts`).
- Email confirmation in "log" mode (`Email:Provider = "log"` in
  `appsettings.json` — matches the documented dev-mode default, but no
  order was placed to confirm a log entry is actually produced).
- Daily order numbering (`AddDailyOrderNumber` migration) under real
  concurrent inserts.

None of these appear structurally missing from the code (controllers,
hubs, stores and pages referencing them all exist), so this is a
verification gap, not a claim that they are broken.

## 10. Security / deployment risks — **Risk**

- **Payments are not implemented yet**, only prepared for: `Order` has a
  nullable `StripePaymentIntentId` column, but there is no Stripe SDK
  usage, controller, or webhook handler anywhere in the codebase. Matches
  the roadmap ("Integrate payments safely" is future work) — flagged so
  nobody assumes checkout charges a card today.
- **No CI pipeline**: `.github/workflows/` exists but is empty. Nothing
  currently enforces build/lint/test on push or PR.
- **No automated test coverage** (§5) going into a phase that will touch
  payments — this is the highest-priority gap relative to the roadmap in
  `docs/AI-TEAM-WORKFLOW.md`.
- **Frontend dependency audit**: `npm ci` reports 9 vulnerabilities (1 low,
  8 high) in the current dependency tree. Not triaged in this audit
  (`npm audit` detail not inspected) — severity/exploitability unknown.
- **JWT stored in `localStorage`** via Zustand's `persist` middleware
  (`authStore.ts`, key `glorycafe.auth`), not an httpOnly cookie. This is a
  standard XSS-exposure trade-off `AGENTS.md` itself flags for review
  before production ("Review JWT storage ... before production").
- Good practices already in place worth recording (not risks): rate
  limiting on global/`orders`/`login` policies
  (`Program.cs:50-86`), HSTS + a dedicated `SecurityHeadersMiddleware`,
  forced password rotation for the seeded admin (`MustChangePassword`),
  secrets correctly gitignored and confirmed untracked
  (`appsettings.Development.json`, `.env`, `dist/`), CORS restricted to an
  explicit allow-list rather than `*`.
- Documentation/reality mismatch (§2, §3) is itself a minor operational
  risk: anyone following `AGENTS.md` or `docs/SETUP.md` verbatim hits
  wrong paths and a version number that doesn't match what's installed.

---

## Summary table

| # | Area | Status |
|---|---|---|
| 1 | Git status/branch/commits | Working |
| 2 | Repository structure | Working (doc mismatch = Risk) |
| 3 | Tool versions | Working (no `global.json` = Risk) |
| 4 | Backend restore/build | Working |
| 5 | Backend tests | Failing (no test project exists) |
| 6 | Frontend lint/build | Working |
| 7 | Runtime configuration | Not verified (by design, see rationale) |
| 8 | Migrations vs DB state | Not verified |
| 9 | Documented flows (ordering, admin, SignalR, email) | Not verified |
| 10 | Security/deployment | Risk (see items above) |

---

## Recommended next task

**Create a backend test project and add coverage for order total/price
recomputation and the daily order numbering logic**, before touching
Stripe or any other new feature.

Rationale: this is the single highest-leverage gap. It's explicitly next
on the project's own roadmap (`docs/AI-TEAM-WORKFLOW.md`: "Establish
automated test coverage" immediately follows this audit), it's a
prerequisite for safely verifying §7–9 above without manually running the
app, and it directly protects the two invariants `AGENTS.md` calls out as
non-negotiable — server-side price/total recomputation using `decimal`,
and order-item name/price snapshots — right before payments are
introduced.

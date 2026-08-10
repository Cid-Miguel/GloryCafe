# AGENTS.md — Glory Cafe

## Project
Mobile-first ordering platform for a Brisbane cafe.
Customer: QR → menu → cart → pickup order → confirmation.
Admin: login → inventory → incoming orders → status updates.
This is an existing project. Inspect current code before changing it.

## Source of truth
When information conflicts:
1. Code and configuration.
2. Tests and reproducible command output.
3. Database migrations.
4. Current documentation.
5. Assumptions.
Historical phase documents may be outdated.

## Stack
Backend: .NET 10 (SDK pinned in `global.json`), ASP.NET Core, Clean
Architecture, EF Core 10, PostgreSQL, MediatR, FluentValidation, JWT,
BCrypt and SignalR.
Frontend: React 19, TypeScript, Vite, Tailwind CSS v4, TanStack Query,
Zustand and Axios.
Business timezone: `Australia/Brisbane`.

## Architecture
- Domain: business models and rules.
- Application: use cases, DTOs, validation and interfaces.
- Infrastructure: persistence and external integrations.
- API: HTTP transport, middleware and dependency injection.
- Keep controllers thin and business logic out of React components.
- Never expose EF Core entities as API contracts.
- Use TanStack Query for server state and Zustand for client state.
- Recompute prices and totals on the server; use `decimal` for money.
- Preserve order-item name and price snapshots.
- Reuse existing components, services and conventions.
Order workflow: `Pending → Preparing → Ready → Completed`.
Explain impact before changing architecture, contracts or this workflow.

## Security
- Never commit or print secrets, tokens, passwords or customer data.
- Use User Secrets locally and environment variables in production.
- Never trust client prices, roles, payment states or authorization.
- Do not weaken authentication, CORS, rate limiting or upload validation.
- Treat uploaded files as hostile.
- Payment webhooks must verify signatures and be idempotent.
- Review JWT storage and password rotation before production.

## Workflow
Before editing:
1. Read this file and the active task.
2. Inspect the implementation and `git status`.
3. Restate the goal and acceptance criteria.
4. Present a concise plan.

While editing:
- Implement the smallest coherent vertical slice.
- Do not modify unrelated files.
- Justify new dependencies.
- Add or update relevant tests.
- Ask only for blocking product decisions or destructive actions.

After editing:
1. Run relevant build, lint and tests.
2. Review `git diff`.
3. Report files, commands, results and remaining risks.

Never commit, push, delete data, reset databases or apply destructive migrations
unless explicitly instructed.

## Verification
Backend, from `glorycafe-api/`:
```bash
dotnet restore
dotnet build
dotnet test
```
Frontend, from `glorycafe-frontend/`:
```bash
npm ci
npm run lint
npm test
npm run build
```
Verify actual paths and scripts before execution.

## Definition of done
- Acceptance criteria are satisfied.
- Architecture boundaries remain intact.
- Relevant checks pass.
- Error and security cases are handled.
- No secrets or unrelated changes were introduced.
- Behavior changes are documented.
- Remaining limitations are reported.
For non-trivial decisions, briefly explain the approach and one trade-off.

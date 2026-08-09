# Glory Cafe API

Backend for **Glory Cafe** (Brisbane, QLD) — online ordering, admin
panel, real-time order notifications. ASP.NET Core 10 with Clean
Architecture (Domain / Application / Infrastructure / API).

The web client lives alongside this API in the same monorepo, under
[`../glorycafe-frontend`](../glorycafe-frontend).

## Stack

- **Runtime:** .NET 10 (SDK pinned in `global.json`)
- **DB:** PostgreSQL 18 (via Npgsql + EF Core)
- **Auth:** JWT (BCrypt password hashing)
- **Real-time:** SignalR
- **Validation:** FluentValidation + MediatR pipeline
- **Storage:** Cloudflare R2 in production, local disk in development
  (`Storage:Provider`)
- **Observability:** Serilog (JSON to stdout) + Sentry

## Local setup

### 1. Install prerequisites

- .NET 10 SDK (or let `global.json` tell you which)
- PostgreSQL 18 (running locally on port 5432)

### 2. Restore tools and packages

```powershell
dotnet tool restore
dotnet restore
```

### 3. Configure secrets via .NET User Secrets

The repo intentionally **does not** commit the JWT signing key, the DB
password, or the seed admin password. Set them once per developer:

```powershell
cd src/GloryCafe.API
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=glorycafedb;Username=postgres;Password=YOURPASSWORD"
dotnet user-secrets set "Jwt:SigningKey" "<paste at least 32 random base64 chars>"
dotnet user-secrets set "AdminSeed:Password" "ChangeMe!2026"
```

Generate a signing key in PowerShell with:
```powershell
[Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
```

User Secrets are stored under `%APPDATA%\Microsoft\UserSecrets\<id>`
on Windows and never enter the repo.

### 4. Run the API

```powershell
dotnet run --project src/GloryCafe.API
```

On first start it applies migrations and seeds the initial admin
(email + display name come from `appsettings.json`, password from User
Secrets). The admin lands with `MustChangePassword=true`, so the very
first login forces a password change before the dashboard opens.

## Production configuration

In production the same keys are read from environment variables.
.NET maps double-underscores to colons:

| Setting | Env var | Scope |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | `ConnectionStrings__DefaultConnection` | everywhere |
| `Jwt:SigningKey` | `Jwt__SigningKey` | everywhere |
| `Storage:R2:*` | `Storage__R2__*` | production |
| `Sentry:Dsn` | `Sentry__Dsn` | production |
| `AdminSeed:Password` | — | **development only** |

`AdminSeed:Password` is deliberately absent from the production column.
Seeding runs only in Development, so setting it on a deployed instance
does nothing — and a fresh production database therefore has no admin at
all. Creating the first one is a manual step; the procedure is in
[`../docs/RUNBOOK.md`](../docs/RUNBOOK.md).

Deployment is Fly.io (`fly secrets set`); see
[`../docs/DECISIONS.md`](../docs/DECISIONS.md) D-002. Never bake secrets
into the container image or an `appsettings.Production.json`.

## Branching

- `develop` — active work.
- `main` — behind `develop`.

## Documentation

The per-slice design docs were removed: they described a codebase that no
longer exists, and stale documentation is worse than none because an agent
believes it and acts on it. Git history has them if anyone needs the
archaeology.

What replaced them, all under [`../docs/`](../docs/):

- [`ARCHITECTURE.md`](../docs/ARCHITECTURE.md) — layer boundaries, the order
  lifecycle, the daily-number mechanism, the money rules, and what is
  deliberately absent.
- [`RUNBOOK.md`](../docs/RUNBOOK.md) — deploy, rollback, migrations, secrets,
  logs, and what to do at 6am.
- [`CURRENT-STATE.md`](../docs/CURRENT-STATE.md) — what works, what is only
  believed to work, and what is still open.
- [`DECISIONS.md`](../docs/DECISIONS.md) — standing product and infrastructure
  decisions, with their reasons.

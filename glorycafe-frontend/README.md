# Glory Cafe

Online ordering and admin platform for **Glory Cafe** (Brisbane, QLD).

## Stack

- **Backend:** ASP.NET Core 10 — Clean Architecture (Domain / Application / Infrastructure / API)
- **Frontend:** React + Vite + TypeScript (mobile-first)
- **Database:** PostgreSQL 18
- **Payments:** none. The pilot takes payment at the counter; Stripe is
  deferred behind an explicit trigger (see `../docs/DECISIONS.md` D-001)
- **Real-time admin:** SignalR
- **Auth (admin):** JWT

## Repository layout

```
GloryCafe/
├── glorycafe-api/       Backend solution (.NET)
│   ├── src/
│   │   ├── GloryCafe.Domain/
│   │   ├── GloryCafe.Application/
│   │   ├── GloryCafe.Infrastructure/
│   │   └── GloryCafe.API/
├── glorycafe-frontend/  Frontend (React + Vite)
├── docs/                Architecture, runbook, current state, decisions
├── .gitignore
└── README.md
```

## Branching

- `main`  — stable
- `develop` — active development

## Documentation

The per-phase docs were removed: they described a codebase that no longer
exists. Git history has them if anyone needs the archaeology.

- [`../docs/ARCHITECTURE.md`](../docs/ARCHITECTURE.md) — how the pieces fit,
  including why the API returns absolute image URLs rather than paths.
- [`../docs/RUNBOOK.md`](../docs/RUNBOOK.md) — deploy and incident response.
- [`../docs/CURRENT-STATE.md`](../docs/CURRENT-STATE.md) — what is verified and
  what is not.
- [`../docs/DECISIONS.md`](../docs/DECISIONS.md) — standing decisions and why.

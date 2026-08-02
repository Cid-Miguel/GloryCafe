# Glory Cafe

Online ordering and admin platform for **Glory Cafe** (Brisbane, QLD).

## Stack

- **Backend:** ASP.NET Core 9 — Clean Architecture (Domain / Application / Infrastructure / API)
- **Frontend:** React + Vite + TypeScript (mobile-first)
- **Database:** PostgreSQL 18
- **Payments:** Stripe (test mode)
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
│   └── docs/            Backend phase docs (SETUP.md, PHASE2.md, ...)
├── glorycafe-frontend/  Frontend (React + Vite)
│   └── docs/            Frontend phase docs (PHASE5-SETUP.md, ...)
├── docs/                Root docs: AI team workflow, task briefs
├── .gitignore
└── README.md
```

## Branching

- `main`  — stable
- `develop` — active development

## Documentation

Each phase is documented step by step in `docs/`:

- [`docs/SETUP.md`](docs/SETUP.md) — Phase 1: backend skeleton and Clean Architecture
- [`docs/PHASE2.md`](docs/PHASE2.md) — Phase 2: domain entities and first migration

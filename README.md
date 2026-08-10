# Glory Cafe

Mobile-first ordering platform for a cafe in South Brisbane: QR → menu →
cart → pickup order → confirmation, plus an admin panel for the owners.

Two applications in one repository, deployed separately —
`glorycafe-api/` (.NET 10 → Fly.io) and `glorycafe-frontend/`
(React + Vite → Cloudflare Pages).

**Start here:** [`docs/CURRENT-STATE.md`](docs/CURRENT-STATE.md) — what
works, what is only believed to work, and what is still open.

Layout:

```text
GloryCafe/
├── AGENTS.md                shared agent instructions
├── CLAUDE.md
├── fly.toml                 deployment (Fly.io)
├── global.json              pinned .NET SDK
├── glorycafe-api/           backend (.NET 10)
├── glorycafe-frontend/      frontend (React + Vite)
└── docs/
    ├── ARCHITECTURE.md      how the pieces fit, and what not to break
    ├── RUNBOOK.md           deploy, rollback, and 6am
    ├── CURRENT-STATE.md     what works, what is unverified, what is open
    ├── DECISIONS.md         standing decisions and why
    ├── AI-TEAM-WORKFLOW.md  how the two agents work
    └── tasks/
        ├── 008-first-deployment.md
        └── TASK-TEMPLATE.md
```

## How to use it

1. Both Codex and Claude Code follow `AGENTS.md`.
2. Claude Code also reads `CLAUDE.md`, which points back to `AGENTS.md`.
3. Create one task file from `docs/tasks/TASK-TEMPLATE.md`.
4. Let only one agent implement.
5. Let the other agent review the resulting diff.
6. You approve and commit.

The full process, and the lessons this project paid for, are in
[`docs/AI-TEAM-WORKFLOW.md`](docs/AI-TEAM-WORKFLOW.md).

The per-phase documents were deleted: they described a codebase that no
longer exists, and stale documentation is worse than none because an agent
believes it and acts on it. Git history has them.

Precedence when sources disagree: code, then tests, then migrations, then
these documents.

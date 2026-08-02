# Glory Cafe AI Team Starter

Copy this package into the root of the Glory Cafe repository.

Expected layout:

```text
GloryCafe/
├── AGENTS.md
├── CLAUDE.md
├── glorycafe-api/
├── glorycafe-frontend/
└── docs/
    ├── AI-TEAM-WORKFLOW.md
    └── tasks/
        └── TASK-TEMPLATE.md
```

## How to use it

1. Both Codex and Claude Code follow `AGENTS.md`.
2. Claude Code also reads `CLAUDE.md`, which points back to `AGENTS.md`.
3. Create one task file from `docs/tasks/TASK-TEMPLATE.md`.
4. Let only one agent implement.
5. Let the other agent review the resulting diff.
6. You approve and commit.

The historical phase documents remain useful references, but current code,
tests, migrations and reproducible command output have higher priority.

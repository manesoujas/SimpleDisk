---
trigger: always_on
---

# Engineering Notebook Protocol

The `.notebook/` folder is the project's memory. Write it **as you go**, not at the end. Every entry must
make sense to a reader with zero context. Dates are absolute (`2026-12-01`), never "today" or "yesterday".

**Tooling:** `node .agents/sd/sd.mjs` writes these entries in the exact formats below: `test`, `bug`,
`adr`, `learn`, `log`, `state`. Run `sd check` before finishing; a git pre-commit hook and CI may enforce it.

## Session log — `sessions/YYYY-MM-DD.md`
Append, never rewrite. One block per work item:

```markdown
## HH:MM — <short title>
**Intent:** what I am trying to achieve and why
**Actions:** files touched, commands run (one line each)
**Result:** what happened, with evidence (exit codes, counts, screenshots taken)
**Next:** the immediate next step, or "done"
```

## TEST-LOG.md — every verification run
Append one row each time you run tests, a linter, a type-checker, a build or a manual or browser check:

```markdown
| Date | Scope | Command / Method | Result | Evidence | Notes |
|------|-------|------------------|--------|----------|-------|
| 2026-12-01 | auth unit | `npm test -- auth` | ✅ 42 passed / 0 failed | exit 0, 3.1s | added refresh-token test |
| 2026-12-01 | checkout UI | browser @375/768/1440 | ❌ overflow @375 | screenshot noted | fixed in next row |
```

Failed runs are logged too. A test log with only green rows is a lie.

## BUGS.md — every bug, including ones you introduced
```markdown
### BUG-007: <symptom in one line>
- **Found:** 2026-12-01, by <test / user / review>
- **Reproduce:** exact steps or failing test
- **Root cause:** the actual cause (file:line), not the symptom
- **Fix:** what changed and why that addresses the cause
- **Regression test:** test name / path
- **Status:** open | fixed | won't fix (reason)
```

## DECISIONS.md — ADR log
```markdown
### ADR-012: <decision title> (2026-12-01)
- **Context:** the forces at play
- **Decision:** what we chose
- **Alternatives:** what else we considered and why it lost
- **Consequences:** what gets easier or harder, and when to revisit
```

## LEARNINGS.md — reusable lessons
Write each lesson as a rule with its reason: *"Always X because Y (seen in BUG-007)."* Before starting
work, scan this file. It is how mistakes stop repeating.

**Shared memory across projects.** If a lesson would help in *other* projects (it is about a framework,
library, tool, language or general practice, not about this codebase's own files or business rules),
also save it to the PC-wide shared memory:
`node .agents/sd/sd.mjs learn "Always X because Y" --source BUG-007 --global`.
Keep codebase-specific facts (table names, this repo's folders, client rules) local only. `/start` and
`sd context` automatically show shared lessons that match this project's stack. Never share secrets,
client data or personal data.

## STATE.md — current snapshot (overwrite, keep short)
Update it at the end of every work block: current goal, done, in progress, next three steps, blockers,
noticed-but-out-of-scope items.

## What never goes in the notebook
Secrets, tokens, passwords, personal data, or large pasted logs. Summarise logs and keep at most the 20
lines that matter.

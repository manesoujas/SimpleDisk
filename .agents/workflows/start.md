---
description: Resume or begin work. Load the engineering notebook and get oriented before doing anything.
---

# /start: Resume with full context

1. Check whether `.notebook/` exists in the project root.
   - **If it is missing:** copy `.agents/templates/notebook/` to `.notebook/` (or run the
     installer). Then run `/onboard` to fill in `PROJECT.md` before continuing.
2. Run `node .agents/sd/sd.mjs context` for a compact summary and `node .agents/sd/sd.mjs check` for
   notebook health. Then read in this order:
   1. `.notebook/STATE.md`
   2. the newest file in `.notebook/sessions/`
   3. `LEARNINGS.md`
   4. the last 5 rows of `TEST-LOG.md`
   5. any `open` entries in `BUGS.md`
3. Run a quick health check and log it as a row in `TEST-LOG.md`:
   - `git status` and `git log --oneline -5`. Is the tree dirty? What changed recently?
   - The project's test command from `PROJECT.md`, or its fastest subset if the full suite is slow, run
     through `node .agents/sd/sd.mjs test --scope health -- <command>` so the row is written for you.
4. Create or append to today's session log `.notebook/sessions/YYYY-MM-DD.md`, using `_TEMPLATE.md`.
5. Report to the user in five lines or fewer: where things stand, the health-check result, and the
   proposed next step. Then wait for direction, unless the user already gave a task.

---
description: Checkpoint. Bring the engineering notebook fully up to date and write a clean handoff.
---

# /note: Checkpoint the notebook

1. Add any entries missing from today's session log since the last checkpoint.
2. Make sure every test or check run this session has a row in `TEST-LOG.md`.
3. Make sure every bug you touched has a complete `BUGS.md` entry.
4. If you made a decision without writing it down, write the ADR now.
5. If anything surprised you, add a rule to `LEARNINGS.md` with `node .agents/sd/sd.mjs learn "..."`.
   If the lesson would help in other projects (framework, tool or general practice, not this repo's
   own details), add `--global` so every project on this PC learns it.
6. Overwrite `STATE.md` with the current snapshot: goal, done, in progress, next 3, blockers and noticed.
7. Write the **Handoff** section of the session log: what is finished, unfinished, verified and not
   verified, and where the next session should start.
8. Run `node .agents/sd/sd.mjs state` (stamps the date) and `node .agents/sd/sd.mjs check`. Fix any ERROR
   it reports.
9. Tell the user in 2–3 lines what has been recorded and what comes next. Mention
   `node .agents/sd/sd.mjs dashboard --open` if they want the visual overview.

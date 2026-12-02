---
description: Systematically find the root cause of a bug, failure or unexpected behaviour before fixing it
---

# /debug: Root cause first, always

First run `node .agents/sd/sd.mjs search "<key words from the error>"`, because the notebook may already
know this bug. Then open an entry right away with `node .agents/sd/sd.mjs bug "<symptom>" --reproduce ".."`
and fill it in as you go (`sd bug --id BUG-00N --cause .. --fix .. --test .. --status fixed`).

1. **Read the whole error:** the full message and stack trace, file:line, and any error codes.
2. **Reproduce it reliably** with the smallest exact steps or a failing test. If you cannot reproduce it,
   gather more data (logs, inputs, environment) instead of guessing.
3. **Check what changed:** `git log -p` and `git diff` on the suspect areas, dependency bumps, config and
   environment.
4. **Locate the fault.** Follow the data from the input to the symptom. Add temporary logging or use a
   debugger at the boundaries. Binary-search the code path, or use `git bisect` on the history.
5. **Form one hypothesis:** "X happens because Y". Design a test that would disprove it.
6. **Test the hypothesis** with a minimal experiment. If it is wrong, go back to step 4 with the new data.
   Record each attempt in the session log.
7. **Fix the cause, not the symptom.** Write the regression test first and confirm it fails, then make
   the fix and confirm it passes.
8. **Verify.** The original reproduction passes, the full module suite is green, and the temporary
   logging is gone.
9. **Record.** Complete the `BUGS.md` entry, including the root cause with file:line. If this kind of bug
   could happen again, add a rule to `LEARNINGS.md`.

**Escalation rule:** after 2 failed fix attempts, stop. List what you know and what you do not know, and
re-examine your assumptions. After 3, present your findings to the user before going further.
**Flaky tests are real bugs** (timing, shared state, ordering or network). Never just retry or skip them.

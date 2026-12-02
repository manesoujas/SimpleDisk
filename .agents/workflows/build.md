---
description: Implement plan tasks one at a time using test-driven development and continuous notes
---

# /build: Red, green, refactor, record

Do the following for **each** task in the plan, in order:

1. **Red.** Write the test(s) the task names and run them with
   `node .agents/sd/sd.mjs test --scope <task> -- <test command>`. Confirm they fail **for the expected
   reason**, not because of an import error or a typo. The red run is logged automatically.
2. **Green.** Write the minimum code that makes them pass, following the patterns under "Conventions" in
   `PROJECT.md`.
3. Run the task's tests and confirm they are green. Then run the **wider suite** for the affected module
   to catch regressions.
4. **Refactor.** Improve names and structure while staying green, then re-run the tests.
5. Run the linter and type-checker on the files you touched.
6. **Record.** Append to today's session log (intent, actions, result, next), add test-log rows, and tick
   the task in the plan. Put any surprise in `LEARNINGS.md` and any decision in `DECISIONS.md`.
7. If a step fails twice for reasons you do not understand, stop and switch to `/debug`. Do not stack
   guesses.

When all tasks are done, run the full test suite and the build, log the results, and then run `/review`.
For the visual parts of UI tasks, use `/frontend` instead of steps 2–4.

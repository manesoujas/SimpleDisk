---
description: Break a spec or task into small, ordered steps that can each be verified independently
---

# /plan: Plan like a tech lead

1. Start from a spec produced by `/spec` or from a clear task. If a non-trivial change has neither, run
   `/spec` first.
2. Write `.notebook/plans/<feature-slug>.md`. Each task should take about 30 minutes or less:

   ```markdown
   ### Task 3: Validate refresh token expiry
   - Files: src/auth/token.ts, src/auth/token.test.ts
   - Test first: `rejects_expired_refresh_token` fails with 200 instead of 401
   - Done when: `npm test -- token` is green and AC-4 is satisfied
   - Depends on: Task 1
   ```
3. Order the tasks: data model → core logic → API → UI → integration/E2E → docs. If a spike is needed,
   do the riskiest unknown first.
4. Mark the tasks that can run in parallel (no shared files and no dependency between them). These are
   candidates for subagents or separate agent sessions.
5. Check the plan against every acceptance criterion. Each one must map to at least one task and one test.
6. Put the first 3 tasks under "Next" in `STATE.md`. Present the plan briefly, then continue with `/build`.

---
description: Pre-release checklist. Verify, document and prepare a commit or PR, and ask before pushing or deploying.
---

# /ship: Release readiness

1. A full `/test` pass is green **in this session**. Link the TEST-LOG rows. No layer was skipped without
   a reason.
2. `/review` is done and has no open blockers. For risky changes, `/second-opinion` (security, QA) is done too.
   `node .agents/sd/sd.mjs check --strict` passes.
3. **Docs:** README, CHANGELOG and API docs are updated for user-visible changes, and `.env.example` is
   updated for any new variables.
4. **Migrations** are in order and either reversible or covered by a written rollback plan. They have
   been tested against a copy of realistic data.
5. **Observability:** new failure modes are logged or have metrics, and critical paths have alerts.
6. Risky changes have **feature flags or a rollout plan**, and the PR includes written rollback steps.
7. Generate the PR description and changelog from the notebook: `node .agents/sd/sd.mjs pr` (writes
   `.notebook/pr.md`) and `node .agents/sd/sd.mjs changelog`. Edit them, then use a Conventional Commit message.
8. **Ask the user** before committing, pushing, opening a PR or deploying. Never force-push or deploy to
   production without explicit confirmation.
9. **Vercel projects:** after the user agrees, `node .agents/sd/sd.mjs deploy` makes a **preview** deploy,
   checks it answers, screenshots it and logs the URL. Production only with the user's explicit yes:
   `node .agents/sd/sd.mjs deploy --prod --confirm`. If the folder is not linked, ask the user to run
   `vercel link` themselves.
10. Update `STATE.md` and close the session log with its handoff section.

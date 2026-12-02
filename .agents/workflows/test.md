---
description: Run a full verification pass (tests, types, lint, build, E2E or browser) and record every result
---

# /test: Prove it works

Run every layer this project has, using the commands in `PROJECT.md`. Run each one through
`node .agents/sd/sd.mjs test --scope <layer> -- <command>`. It streams the output, records the **real**
exit code and pass/fail counts in `.notebook/TEST-LOG.md`, and keeps the tail of the output in
`.notebook/runs/`. Read the whole output yourself too. **Failures are logged as well.**

1. **Static checks:** linter, format check, type-checker.
2. **Unit tests:** the full suite. Record the passed, failed and skipped counts and the duration.
3. **Integration tests:** DB, API or service tests, if the project has them.
4. **Build:** the production build must exit with 0. For frontend changes, note any change in bundle size.
5. **E2E and browser:** run the Playwright or Cypress suite if there is one. If the UI changed, also run
   `node .agents/sd/sd.mjs shot <url> --name <page>` (screenshots at 375/768/1440 px plus console errors,
   failed requests, overflow, an axe accessibility report and LCP/CLS speed numbers), then **open the PNGs
   and look at them**. If a baseline exists, the report shows the % of pixels changed and a red diff
   image: confirm every change was intended. Drive the happy path and one error path in the Antigravity
   browser.
6. **Coverage:** run the suite with coverage when the project supports it (`-- npx vitest run --coverage`,
   `-- pytest --cov`, `-- flutter test --coverage`); `sd test` records the %. Then list the acceptance
   criteria and changed code paths that have **no** test, and either add tests or record the gap in `STATE.md`.
7. **Security scan:** `node .agents/sd/sd.mjs audit` if dependencies changed (or weekly), and search the diff
   for secrets. Open a `BUGS.md` entry for critical/high findings you cannot fix now.

Report a table with columns for layer, result and evidence. Report anything red as red, with the key
lines of the failing output. List any skipped layer as skipped and give the reason.

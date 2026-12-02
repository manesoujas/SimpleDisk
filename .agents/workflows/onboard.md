---
description: Map an unfamiliar codebase and write a condensed PROJECT.md so later sessions do not need to re-read everything
---

# /onboard: Learn a codebase like a new senior hire

1. **Inventory.** List the top-level directories. Read the README, package manifests (`package.json`,
   `pyproject.toml`, `go.mod`, `Cargo.toml`, `pom.xml`, ...), CI config, Dockerfiles and env examples.
2. **Find the commands** for install, dev, test, lint, type-check and build. Start with
   `node .agents/sd/sd.mjs detect --verify --write`: it detects them from the manifests, runs the safe ones,
   logs each result to `TEST-LOG.md`, and fills the Stack and Commands tables in `PROJECT.md`. Correct
   anything it got wrong by hand.
3. **Trace one request end to end.** Pick the core user flow and follow it from the entry point (route,
   page or CLI) through the business logic to storage and back. Note the file paths.
4. **Detect conventions:** naming, folder structure, error handling, state management, test style and
   imports. Sample 3–5 representative files per layer.
5. **Spot risks:** critical areas without tests, outdated dependencies (`npm outdated` or equivalent),
   clusters of TODO/FIXME, security smells. List them under "Noticed" in `STATE.md`. Do not fix them.
6. **Write `PROJECT.md`** from the template. Keep it condensed and factual, and include the verified
   commands.
7. Add surprising findings to `LEARNINGS.md`. Summarise for the user: the stack, its health, and the top
   3 risks.

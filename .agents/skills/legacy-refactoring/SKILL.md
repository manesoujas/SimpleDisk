---
name: legacy-refactoring
description: Use when changing old, untested or poorly understood code, such as large refactors, framework or language migrations, major dependency upgrades, monolith decomposition and dead-code removal. Covers characterisation tests, seams, strangler fig, incremental migration and safe rollout.
---

# Legacy Code and Refactoring

**Definition that matters:** legacy code is code without tests. The goal is to change it **safely and
incrementally**, never in a big-bang rewrite.

## Before changing anything
1. **Understand.** Run `/onboard`, read the git history of the area (`git log -p --follow`), and find
   who calls it (search usages, logs, analytics). Record surprises in `LEARNINGS.md`.
2. **Pin current behaviour with characterisation tests.** Feed realistic inputs and assert on
   *whatever it currently outputs*, bugs included. Use approval or snapshot tests for big outputs.
   These tests protect behaviour, not correctness.
3. **Find seams:** places where you can substitute a dependency without editing the logic (parameters,
   constructor injection, module boundaries, interfaces).

## Refactoring discipline
- Use **refactoring** (behaviour unchanged) and **behaviour change** in **separate commits**. Never mix
  them.
- Take tiny steps: rename, extract function, move, inline, introduce parameter. Run tests after each one.
  Prefer IDE or automated refactorings, which are safer than hand edits.
- Use sprout and wrap: add new behaviour in a new, tested function or class and call it from the old
  code, instead of growing the legacy function.
- Delete dead code only when you can prove it is dead (coverage, logs, feature-flag data). Git
  remembers it.

## Migrations (framework, language, architecture)
- **Strangler fig:** put a façade or router in front, move one route, module or use case at a time, and
  delete the old path once traffic is zero.
- **Branch by abstraction:** introduce an interface, implement the new version behind it, switch with a
  flag, then remove the old implementation.
- **Parallel run / shadow traffic** for critical logic: run old and new, compare outputs, log
  differences, and switch when the differences are explained.
- Use codemods (jscodeshift, ts-morph, OpenRewrite, Rector, libCST) for mechanical changes across many
  files, reviewed in batches.

## Dependency upgrades
One major upgrade at a time. Read the changelog and migration guide (fetch current docs; don't trust
memory). Fix deprecations *before* bumping. Run the full suite and smoke-test the app. Keep the lockfile
diff reviewable.

## Record it
Write an ADR for the migration strategy and its exit criteria. Track progress (modules migrated out of
the total) in `STATE.md`. Log every comparison or parallel-run result in `TEST-LOG.md`.

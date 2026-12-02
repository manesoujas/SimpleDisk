---
description: Retrospective. Pull reusable lessons out of recent work and improve the rules and skills.
---

# /retro: Get better every cycle

1. Read the recent session logs, the `BUGS.md` entries and the failed rows in `TEST-LOG.md` since the
   last retro.
2. Look for patterns: bug classes that repeat, recurring friction, slow or flaky checks, and wrong
   assumptions.
3. For each pattern, produce **one** concrete improvement:
   - a new rule in `LEARNINGS.md`, or
   - a new test, lint rule or CI check that makes the mistake impossible, or
   - a proposed edit to a SeniorDev skill, rule or workflow. Show the diff, and apply it only with the
     user's approval.
4. **Share across projects.** For each `LEARNINGS.md` rule that is not specific to this codebase,
   promote it to shared memory with `node .agents/sd/sd.mjs share "<words from the line>"`. List the
   shared lessons with `node .agents/sd/sd.mjs shared --all`, and suggest removing any that are wrong or
   out of date (the file is `~/.seniordev/LEARNINGS.md`).
5. Prune `LEARNINGS.md`: merge duplicates and delete rules that no longer apply.
6. Write `.notebook/retros/YYYY-MM-DD.md` with three sections: what went well, what went badly, and what
   changed.

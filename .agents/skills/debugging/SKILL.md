---
name: debugging
description: Use when facing any bug, failing test, crash, wrong output, performance regression, flaky test or production incident, before proposing a fix. Provides root-cause techniques and tool-specific tactics. Pairs with the /debug workflow.
---

# Debugging

**Iron law: no fix without a confirmed root cause.** A fix that you can't explain is a coincidence.

## Toolkit by symptom
| Symptom | First moves |
|---------|-------------|
| Exception or stack trace | Read the bottom-most frame *in your code*. Check the inputs at that frame. |
| Wrong output | Find the first point where the data diverges from expected (binary search with logs or a debugger). |
| Worked before, broken now | `git bisect run <test-cmd>`. Diff lockfiles, env and config. |
| Only in CI or prod | Diff environments: versions, env vars, time zone, locale, CPU count, filesystem case-sensitivity, network. |
| Intermittent or flaky | Repeat 50–100×. Suspect races, shared state, ordering, time, and unawaited promises. |
| Slow | Profile, don't guess (see `performance`). |
| Memory growth | Take two heap snapshots and diff them: listeners, caches, closures, timers never cleared. |
| Hangs | Thread or async dump, deadlocks, an unresolved promise, a pool exhausted by a leaked connection. |

## Techniques
- **Minimal reproduction:** strip away everything that does not affect the bug. Often the cause becomes
  obvious along the way.
- **Trace backwards:** from the bad value, ask "where did this come from?" repeatedly until you reach
  the origin.
- **Hypothesis log:** write each hypothesis and its result in the session log. This stops you from
  going in circles.
- **Rubber duck:** explain the code line by line in writing. The wrong assumption usually surfaces.
- **Check your assumptions:** is that function actually called? Is that the file that actually gets
  loaded? Is the cache stale? Is the build output fresh?
- **Read the library source** when its behaviour surprises you. Don't guess at its semantics.

## Language-specific gotchas
- **JS/TS:** a missing `await`, `this` binding, `==` coercion, mutated shared objects, stale closures in
  React effects, ESM/CJS interop, floating-point maths with money.
- **Python:** mutable default arguments, late-binding closures in loops, naive vs aware datetimes,
  blocking calls in an async loop, circular imports.
- **Go:** nil interface vs nil pointer, loop-variable capture (before 1.22), goroutine leaks, unclosed
  bodies, data races (`go test -race`).
- **Java/Kotlin:** `equals`/`hashCode` contracts, N+1 lazy loading, thread pools without bounds.
- **SQL:** NULL semantics (`NOT IN` with NULLs), implicit casts preventing index use, isolation anomalies.
- **CSS:** stacking contexts (z-index), margin collapse, `min-width: auto` in flex/grid overflow,
  specificity.

## Production incidents
1. **Mitigate first:** roll back, flip the feature flag or scale up. Restore service before root-causing.
2. Preserve evidence: logs, traces, metrics windows, the deploy SHA.
3. Root-cause it with the steps above, then write a blameless post-mortem: timeline, impact, root cause,
   contributing factors, and action items with owners.

## After the fix
Add a regression test, remove debug code, and write a `BUGS.md` entry. If the bug class can recur, add a
`LEARNINGS.md` rule or, better, a lint rule or type that makes it impossible.

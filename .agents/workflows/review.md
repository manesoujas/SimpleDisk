---
description: Review a diff (yours or someone else's) like a demanding senior reviewer, then fix or report the findings
---

# /review: Hostile but fair code review

Load the `code-review` skill. Get the diff with `git diff`, `git diff main...HEAD`, or from the PR.

Review in this priority order, and cite `file:line` for every finding:

1. **Correctness.** Does it meet every acceptance criterion? Look for off-by-one errors, null/undefined,
   empty input, concurrency and races, time zones, Unicode, error paths, and retries and idempotency.
2. **Security.** Apply the `03-security` rule: authorisation on every object, injection, secrets, unsafe
   deserialisation.
3. **Data.** Are migrations reversible? Are backfills safe on large tables? Do new queries have indexes?
4. **Tests.** Would the tests fail without the change? Are the edge cases covered? Were any tests skipped
   or weakened?
5. **Design.** Is the code in the right layer? Does it match the conventions? Does it add an unnecessary
   abstraction or dependency?
6. **Performance.** Look for N+1 queries, unbounded loops or queries, missing pagination, extra
   re-renders and bundle bloat.
7. **Readability.** Check names, dead code, and whether comments explain why.

Classify each finding as a **blocker**, **should-fix** or **nit**. Before reporting a blocker, confirm it
is real by tracing the code or writing a quick test. Do not present guesses as facts.

When reviewing your own work, fix the blockers and should-fixes, re-run `/test`, and log the results.
Put a summary of the review in the session log. For a cross-model review, have a different model from
the author's run this workflow.

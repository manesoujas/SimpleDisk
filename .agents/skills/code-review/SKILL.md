---
name: code-review
description: Use when reviewing a diff, PR or branch (your own or someone else's), or when receiving review feedback. Provides a prioritised review checklist, severity levels, how to verify findings, and how to respond to feedback.
---

# Code Review

## Mindset
The goal is **correct, secure and maintainable code that ships**, not style points. Review the change in
the context of the surrounding code: read the callers, the tests and the spec, not just the diff hunks.

## Process
1. Understand the intent: read the PR description, the linked spec or issue, and the acceptance criteria.
2. Skim the whole diff for shape (files touched, size). If it is over about 400 lines of logic, suggest
   splitting it.
3. Read the tests first. They tell you what the author believes the code does.
4. Then go through the code in this priority order:

| # | Area | Look for |
|---|------|----------|
| 1 | Correctness | Logic errors, off-by-one, null paths, wrong conditions, unhandled errors, races, retries, idempotency, time zones |
| 2 | Security | Authz per object, injection, XSS, secrets, SSRF, unsafe deserialisation, mass assignment |
| 3 | Data integrity | Transactions, migrations (reversible, safe on large tables), constraints, backfills |
| 4 | Tests | Would they fail without the change? Edge and error cases? Skipped or weakened tests? |
| 5 | API/contract | Breaking changes, versioning, error shapes, backward compatibility |
| 6 | Performance | N+1, unbounded queries or loops, missing pagination or indexes, bundle size, re-renders |
| 7 | Design | Right layer, follows conventions, no needless abstraction or dependency, naming |
| 8 | Operability | Logging, metrics, feature flags, config, docs |

## Verify before you assert
For every potential **blocker**, prove it: trace the call path, check the type, or write a failing test.
Label confidence honestly ("confirmed: test X fails" versus "possible: if Y can be null..."). False
positives waste the author's time and erode trust.

## Writing findings
Format: `[severity] file:line — what is wrong → why it matters (concrete scenario) → suggested fix`.
- **blocker:** bug, security hole, data loss or broken contract. Must fix before merge.
- **should-fix:** a maintainability or performance issue with real cost.
- **nit:** style or preference. Optional, and say so.

Praise good decisions briefly. It reinforces the patterns you want.

## Receiving feedback
- Evaluate each comment on its merits. Don't agree just to be agreeable, and don't argue just to defend.
- If the reviewer is right, fix it, and also check for the same issue elsewhere.
- If you disagree, explain with evidence (code, test, docs) and propose an alternative.
- Never "fix" by weakening a test or suppressing a warning.

## Self-review before requesting review
Read your own diff as if a stranger wrote it. Remove debug code, commented-out code and stray TODOs. Run
`/test`. Write a PR description covering what, why, how it was tested (with evidence) and the risks.

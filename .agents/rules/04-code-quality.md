---
trigger: always_on
---

# Code Quality Standards

## Design
- Make it work, then make it right, then make it fast, and only when measurements justify it.
- Prefer composition and small pure functions. Keep side effects at the edges.
- Duplicate twice, abstract on the third occurrence, and only when the cases truly share a reason to
  change.
- Make illegal states unrepresentable: discriminated unions, enums and non-null types.
- Public interfaces (APIs, exported functions, DB schemas) are contracts. Change them deliberately and
  record an ADR.

## Code
- Functions do one thing. More than about 40 lines or 3 levels of nesting is a smell; extract or use
  early returns.
- No magic numbers or strings. Name them.
- Type everything at module boundaries. `any`, `unknown` without narrowing, and `# type: ignore` need a
  comment explaining why.
- Errors carry context ("failed to load invoice 123: timeout after 5s"), not just "error".
- Log with structure (key/value), at the right level, and without PII.

## Tests
- Test behaviour through public interfaces, not implementation details.
- One reason to fail per test. Name tests as specifications: `rejects_expired_token`.
- Fast, deterministic and isolated: no sleeps and no real network in unit tests. Control time and
  randomness.
- Every bug fix ships with a regression test.

## Commits
- Conventional Commits: `feat:`, `fix:`, `refactor:`, `test:`, `docs:`, `chore:`.
- Each commit builds and passes tests. Commit and push only when the user asks or the workflow says so.

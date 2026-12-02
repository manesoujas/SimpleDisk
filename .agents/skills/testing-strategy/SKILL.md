---
name: testing-strategy
description: Use when deciding what and how to test, setting up a test framework, writing unit, integration, E2E, contract, property-based or snapshot tests, improving coverage, or fixing slow or flaky test suites.
---

# Testing Strategy

## The shape: a testing trophy, not just a pyramid
- **Static** (types, linters) catches whole classes of bugs for free, so turn on strict mode.
- **Unit** tests cover pure logic, edge cases and algorithms. They are fast and many.
- **Integration** tests give the **best confidence per test**: real DB, real HTTP layer, fake external
  services.
- **E2E** tests cover only the critical user journeys (sign-up, checkout, core loop). Keep them few and
  stable.

## What to test (priority order)
1. Business rules and calculations (money, dates, permissions).
2. Every acceptance criterion in the spec.
3. Edge cases: empty, one, many, max, boundary ±1, null/undefined, unicode/emoji, time zones/DST, very
   long input, concurrent calls.
4. Error paths: dependency down, timeout, invalid input, unauthorised, conflict.
5. Every bug fix gets a regression test that fails before the fix.

## How to write good tests
- **Arrange–Act–Assert.** One behaviour per test. The name states the expectation:
  `returns_404_when_invoice_belongs_to_other_user`.
- Test through public interfaces. If a refactor breaks tests but not behaviour, the tests were coupled to
  the implementation.
- Mock only at **architectural boundaries** you don't own (payment APIs, email, clock, randomness).
  Don't mock what you own; use the real thing or an in-memory fake.
- Use builders or factories for test data (`makeUser({ role: 'admin' })`), never large shared fixtures.
- Make tests deterministic: inject the clock, seed randomness, no `sleep` (wait for conditions), and
  isolate state per test.

## Advanced techniques
- **Property-based** (fast-check, Hypothesis, proptest): parsers, serialisers, invariants such as
  `decode(encode(x)) == x`.
- **Contract** (Pact or OpenAPI validation): consumer/provider APIs across teams or services.
- **Snapshot:** only for stable serialised output. Review snapshot diffs like code, and never
  rubber-stamp an update.
- **Mutation testing** (Stryker, mutmut, PIT) to check whether the tests actually catch bugs, for
  critical modules.
- **Load testing** (k6, Locust) before launches and after performance-sensitive changes.

## E2E with Playwright (default)
- Select elements by role, label or text (`getByRole('button', { name: 'Pay' })`), not by CSS chains.
- Use the auto-waiting assertions (`await expect(locator).toBeVisible()`), never fixed timeouts.
- Seed state through the API or DB, not through the UI. Log in once and reuse the storage state.
- Run at least one mobile viewport, and capture traces and screenshots on failure.

## Flaky tests
A flaky test is a real bug, either in the test or in the code. Common causes are timing or race
conditions, shared state or test ordering, real network, time zone or clock, and animation. Reproduce
with repeated runs (`--repeat-each=50`, `pytest-repeat`), fix the cause, and record it in `BUGS.md`.
Never add blanket retries to hide it.

## Coverage
Coverage measures what was executed, not what was verified. Aim for high coverage of domain and service
layers, and use the coverage report to **find untested branches**, not as a target to game.

## Defaults by stack
JS/TS: Vitest + Testing Library + Playwright + MSW. Python: pytest + pytest-asyncio + Hypothesis +
Testcontainers. Go: `testing` + testify + Testcontainers. Java: JUnit 5 + AssertJ + Testcontainers.
Mobile: XCTest/XCUITest, JUnit/Espresso/Compose testing, Maestro for E2E.

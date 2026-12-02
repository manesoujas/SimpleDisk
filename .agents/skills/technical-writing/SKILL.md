---
name: technical-writing
description: Use when writing or improving READMEs, API docs, architecture docs, ADRs, runbooks, changelogs, PR descriptions, code comments, tutorials or error messages. Covers structure by doc type, clarity rules and keeping docs accurate.
---

# Technical Writing

## Know the doc type (Diátaxis)
| Type | Reader wants | Shape |
|------|--------------|-------|
| **Tutorial** | To learn by doing | Step by step, guaranteed to work, one path, no choices |
| **How-to guide** | To get a task done | Goal-titled ("Rotate API keys"), numbered steps, assumes basics |
| **Reference** | To look something up | Complete, consistent, structured like the code (API, CLI, config) |
| **Explanation** | To understand why | Concepts, trade-offs, history, diagrams |

Don't mix them. A tutorial that turns into a reference loses both readers.

## Clarity rules
- Lead with what the reader needs most: the answer, the command, the outcome. Then the details.
- One idea per sentence. Prefer short words. Write in the active voice ("the server retries", not
  "retries are performed").
- Be concrete: exact commands, versions, paths and expected output. "Run `npm test`; expect
  `42 passed`" beats "run the tests".
- Define each term once and use it consistently. Spell out acronyms on first use.
- Every code sample must be runnable as written. Test samples in CI where possible.
- Use tables for comparisons, numbered lists for sequences, and bullets for unordered sets.

## READMEs
Cover, in order: what it is and why (2 sentences), a quick start (copy-paste to a working result in
under 5 minutes), usage examples, configuration, development setup (test, lint, build), and the
contribution and licence pointers.

## Runbooks
Title each one by symptom ("API 5xx rate above 2%"). Include how to confirm, immediate mitigation,
diagnosis steps with exact queries and dashboards, escalation, and links. Write them for someone woken
at 3 a.m.

## Error messages
Say what happened, why (if known), and what to do next: "Could not connect to Postgres at
localhost:5432 (connection refused). Is the database running? Try `docker compose up db`."

## Comments and PRs
Comments explain **why** (constraints, trade-offs, links to issues or ADRs), never what the code
already says. PR descriptions cover what, why, how it was verified (with evidence), risks and rollback.

## Keep docs true
Docs live next to the code and change in the same PR. Stale docs are worse than none, so delete what
you can't maintain. Generate references from source (OpenAPI, TypeDoc, `--help`) instead of copying.

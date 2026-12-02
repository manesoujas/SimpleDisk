---
description: Turn a feature request into a clear, testable specification before any code is written
---

# /spec: Specify before building

1. Restate the request in one sentence: **who** needs **what**, so that **why**.
2. Read the parts of the code this touches. Note the existing patterns and constraints.
3. Write `.notebook/specs/<feature-slug>.md` with these sections:
   - **Problem and goal**, plus explicit **non-goals**
   - **User stories and flows:** the happy path and the main edge cases
   - **Acceptance criteria:** numbered, each one objectively testable (Given/When/Then)
   - **Interfaces:** API shapes, data-model changes, and UI states (loading, empty, error, success)
   - **Risks and open questions**
4. Resolve the open questions. Answer from the code or docs yourself wherever possible. Ask the user only
   about product decisions, in one message, with at most 3 questions, each with your recommended default.
5. Record significant design choices as ADRs in `DECISIONS.md`. Then continue with `/plan`.

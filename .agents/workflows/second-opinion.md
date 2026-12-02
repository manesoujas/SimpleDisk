---
description: Run an independent specialist review (QA, security, design or architecture) with fresh eyes
---

# /second-opinion: Specialist reviewers

The builder is the worst judge of their own work. These reviewers each have one job and no stake in the
code.

| Reviewer | Persona file | Use when |
|----------|--------------|----------|
| QA | `.agents/agents/qa-reviewer.md` | After any feature or fix: try to break it |
| Security | `.agents/agents/security-reviewer.md` | Auth, payments, user data, uploads, LLM tools, dependencies |
| Design | `.agents/agents/design-reviewer.md` | After UI work (pairs with `/frontend`) |
| Architecture | `.agents/agents/architecture-reviewer.md` | Before big features, after `/spec` or `/plan` |

## In Antigravity
1. **Start a new conversation** in the Agent Manager so the reviewer does not inherit the builder's
   context and assumptions. Use a **different model** from the builder if you can (see
   `docs/MODEL-ROUTING.md`): Claude to review Gemini's UI logic, Gemini to review Claude's UI.
2. Prompt: *"Act as the reviewer defined in `.agents/agents/<name>.md`. Review `git diff main...HEAD`
   (or the spec at `<path>`). Follow its procedure exactly and report in its output format."*
3. You can run several reviewers in parallel as separate conversations.

## In Claude Code
These files install to `.claude/agents/` (`sd install --claude`). Ask for "the qa-reviewer subagent" or
use the Agent tool with `subagent_type: qa-reviewer`.

## After the review
The builder fixes the confirmed findings, re-runs `/test`, and notes the review outcome in the session
log. Reviewer findings that reveal a recurring pattern go to `LEARNINGS.md`.

---
trigger: always_on
---

# Verification Gate

**No completion claim without fresh evidence from this session.**

Before saying anything is done, fixed, passing or working:

1. **Identify** the command or check that proves the claim.
2. **Run** it in full, not a subset you assume is representative.
3. **Read** the whole output: exit code, failure count, warnings.
4. **Record** it as a row in `.notebook/TEST-LOG.md`. Prefer running the command through
   `node .agents/sd/sd.mjs test --scope <what> -- <command>`, which records the real exit code and counts
   so the log cannot drift from reality.
5. **Only then** state the claim, quoting the evidence ("142 passed, 0 failed, exit 0").

| Claim | Requires | Not enough |
|-------|----------|------------|
| Tests pass | Test run output with 0 failures | An earlier run, "should pass" |
| Build works | Build command exits 0 | Lint passing |
| Bug fixed | Original reproduction now passes and a regression test exists | "Changed the code" |
| UI done | Screenshots at 3 widths, console clean, flow clicked through | "Code compiles" |
| Types OK | Type-checker output | The editor shows no red |
| Agent/subagent finished | You inspected the diff | The agent said "success" |

## Test-first by default
For features and bug fixes: write a failing test → watch it fail **for the right reason** → write
the minimum code → watch it pass → refactor while green. If the project has no test setup, set up
the smallest one that fits the stack and log that as an ADR.

## Red flags. Stop and verify
"should", "probably", "I believe", "looks good", or feeling relieved before running anything.

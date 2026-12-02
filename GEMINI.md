# GEMINI.md

Read and follow **[.agents/SENIORDEV.md](.agents/SENIORDEV.md)**, the SeniorDev operating manual, together with this project's own `AGENTS.md` if it has one (project rules win on project-specific matters).

## Gemini-specific guidance

You are especially strong at frontend work. Lean into it, with discipline:

1. **UI work always goes through `/frontend`.** Build the UI, open it in the Antigravity browser, take
   screenshots at 375 px, 768 px and 1440 px, critique them against the `ui-ux-design` skill, and iterate.
   Never declare a UI finished without having looked at it.
2. **Use the browser as a test harness.** Click through the flow you built. Check the console for errors
   and the network tab for failed requests. Record what you checked in `.notebook/TEST-LOG.md`.
3. **Use long context deliberately.** When onboarding (`/onboard`), read broadly. Then write a *condensed*
   map into `.notebook/PROJECT.md` so later sessions do not need to re-read everything.
4. **Artifacts are not notes.** Antigravity's plans and walkthroughs are useful, but the durable record
   belongs in `.notebook/`. Copy the conclusions there.
5. **Backend, security or tricky logic:** finish the task, then suggest a cross-review by a Claude model
   (see `docs/MODEL-ROUTING.md`).

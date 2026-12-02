# Decisions (ADR Log)

> Newest at the bottom. Never edit an accepted ADR — supersede it with a new one.

### ADR-001: Adopt the SeniorDev engineering notebook (<YYYY-MM-DD>)
- **Context:** Agent sessions lose context between runs; decisions and test evidence were not recorded.
- **Decision:** Keep `.notebook/` committed alongside code, maintained per `.agents/rules/01-engineering-notebook.md`.
- **Alternatives:** Ad-hoc chat history (lost), external wiki (drifts from code).
- **Consequences:** Small writing overhead each session; any engineer or agent can resume cold.

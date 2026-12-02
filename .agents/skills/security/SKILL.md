---
name: security
description: Use when doing threat modelling, security reviews, auth/session work, handling secrets or PII, adding dependencies, building file uploads or payment flows, or hardening an app. Covers the OWASP Top 10, OWASP LLM Top 10, supply chain, headers and cloud security basics.
---

# Application Security

## Threat model (STRIDE-lite, 10 minutes per feature)
For each new endpoint, flow or data store, ask:
- **Spoofing:** can someone act as another user? **Tampering:** can input or a stored value be altered?
- **Repudiation:** do we have an audit trail? **Information disclosure:** what leaks in errors, logs or
  responses?
- **Denial of service:** unbounded input, regex (ReDoS), file size, expensive queries?
- **Elevation of privilege:** can a normal user reach admin actions or other tenants' data?

Record the significant threats and mitigations in `DECISIONS.md`.

## OWASP Top 10 checklist
| Risk | Mitigation |
|------|-----------|
| Broken access control / IDOR | Server-side authz on every object. Deny by default. Test cross-tenant access. |
| Cryptographic failures | TLS everywhere, argon2id for passwords, KMS-managed keys, no home-made crypto. |
| Injection (SQL, NoSQL, OS, LDAP) | Parameterised queries, no shell string-building, allow-list inputs. |
| Insecure design | Threat model, rate limits, abuse cases in the spec. |
| Misconfiguration | Secure headers, no debug in production, least-privilege IAM, no default credentials. |
| Vulnerable components | Lockfiles, Dependabot/Renovate, `npm audit` / `pip-audit` / `osv-scanner` in CI. |
| Auth failures | MFA option, credential-stuffing rate limits, secure session cookies, rotate on privilege change. |
| Integrity failures | Signed artefacts, verified webhooks, no unsafe deserialisation (`pickle`, Java serialisation). |
| Logging gaps | Audit log of security events. Never log secrets, tokens or full PII. |
| SSRF | Allow-list outbound hosts. Block internal IPs and metadata endpoints (169.254.169.254). |

## Web specifics
- **XSS:** framework auto-escaping, sanitise rich HTML (DOMPurify), and a strict **CSP** (nonces, no
  `unsafe-inline`).
- **CSRF:** SameSite cookies plus CSRF tokens for cookie-authenticated state changes.
- **Headers:** `Strict-Transport-Security`, `Content-Security-Policy`, `X-Content-Type-Options: nosniff`,
  `Referrer-Policy`, `Permissions-Policy`, and `frame-ancestors`.
- **CORS:** explicit origins. Never `*` with credentials.
- **File uploads:** check type by magic bytes, cap the size, re-encode images, store outside the web
  root or in object storage, serve from a separate domain, and scan for malware if users share files.

## Secrets
Use env vars or a secret manager (Vault, AWS/GCP Secrets Manager, Doppler, 1Password). Scan with
gitleaks or trufflehog in pre-commit and CI. If a secret leaks, **rotate it first**, then clean the
history.

## LLM and agent security (OWASP LLM Top 10)
- Prompt injection: treat user content, retrieved docs, web pages and tool output as **untrusted**. Never
  let them escalate tool permissions.
- Give tools least privilege. Require human confirmation for destructive or outward-facing actions.
- Validate and constrain model output (schemas) before acting on it. Never `eval` model output.
- Keep secrets and other tenants' data out of prompts. Rate-limit and cap token budgets per user.

## Supply chain
Pin dependencies, commit lockfiles, review new dependencies (maintenance, popularity, install scripts,
typosquats), pin CI actions to a SHA, and generate an SBOM for releases.

## Review output
Report each finding as: **severity** (critical/high/medium/low), location (file:line), a concrete
exploit scenario, and the fix. Verify exploitability before calling something critical.

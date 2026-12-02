---
name: devops-cloud
description: Use when working on CI/CD pipelines, Dockerfiles, Kubernetes, infrastructure as code (Terraform/OpenTofu, Pulumi, CDK), cloud services (AWS, GCP, Azure, Vercel, Cloudflare), deployments, environments, observability or incident response.
---

# DevOps and Cloud

## CI pipeline (every PR)
`install (cached) → lint + type-check → unit tests → build → integration tests (service containers) →
E2E (on preview deploy) → security scans (deps, secrets, SAST) → artefact`

- Fail fast: put the cheap checks first. Parallelise independent jobs. Cache dependencies by lockfile
  hash.
- Pin action versions to a commit SHA. Use OIDC to the cloud instead of long-lived keys. Give
  `GITHUB_TOKEN` least-privilege permissions.
- Main is always deployable. Use preview environments per PR where the platform supports them.

## Docker
- Multi-stage builds. A small runtime base (distroless, `-slim` or alpine where libc allows). Run as a
  **non-root** user.
- Order layers for caching: copy the lockfile → install → copy the source. Use `.dockerignore`
  (node_modules, .git, .env).
- Pin base images (digest for production). One process per container. `HEALTHCHECK`. Handle SIGTERM
  for graceful shutdown.
- Scan images (Trivy or Grype). Never bake secrets into layers.

## Infrastructure as code
- Everything in code (Terraform/OpenTofu, Pulumi or CDK). No click-ops in production.
- Remote state with locking. One state per environment and component. Use modules for repeated patterns.
- `plan` on PR, `apply` from CI after approval. Run drift detection on a schedule.
- Tag every resource (owner, env, cost-centre). Set budgets and alerts from day one.

## Deployment strategies
- Rolling (default), **blue/green** (instant rollback) or **canary** (shift a percentage of traffic,
  watch metrics, auto-roll back on SLO burn).
- Decouple deploy from release with feature flags. Database migrations follow expand/contract (see
  `databases`).
- Have a rollback runbook that has been **tested**, not just written.

## Kubernetes (only when warranted)
Resource requests and limits, liveness, readiness and startup probes, PodDisruptionBudgets, HPA, network
policies, non-root securityContext, secrets from an external store (External Secrets Operator), GitOps
(Argo CD or Flux). If you don't need multi-service orchestration at scale, a managed PaaS (Cloud Run,
App Runner, Fly, Render, Vercel) is cheaper in both money and attention.

## Cloud defaults
- **Least-privilege IAM:** one role per workload, no wildcard actions in production, no root-account
  usage.
- Private networking for databases, and managed services over self-hosted (RDS/Cloud SQL, managed Redis,
  managed queues).
- Encryption at rest and in transit. Automated backups **with tested restores**. Multi-AZ for production
  data.

## Observability (the three pillars plus one)
- **Logs:** structured JSON with correlation IDs, centralised and retained per policy.
- **Metrics:** RED for services (rate, errors, duration) and USE for resources (utilisation, saturation,
  errors).
- **Traces:** OpenTelemetry end to end.
- **Alerts:** on symptoms and SLO burn rate, each linked to a runbook. Page only for user impact.

## Environments
dev → preview/staging (production-like, anonymised data) → production. Use the same artefact in every
stage, with config from the environment (12-factor). Keep secrets per environment in a secret manager.

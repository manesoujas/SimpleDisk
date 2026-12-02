---
name: architecture
description: Use when designing a new system or feature, choosing between architectural approaches, splitting services or modules, or evaluating trade-offs (monolith vs services, sync vs async, SQL vs NoSQL, build vs buy). Covers requirements analysis, C4 modelling, ADRs and scalability patterns.
---

# Architecture

## Start from the forces, not the patterns
Before drawing boxes, write down:
1. **Functional core:** the 3–5 things the system must do.
2. **Quality attributes, ranked:** latency, throughput, availability, consistency, security, cost,
   time-to-market, team skill. You cannot max all of them, so rank them explicitly.
3. **Scale numbers:** users, requests/sec at peak, data volume and growth per year, read/write ratio.
   Estimate them on the back of an envelope.
4. **Constraints:** team size, existing stack, compliance (GDPR, HIPAA, PCI), budget, deadlines.

## Default choices (deviate only with an ADR)
| Question | Default | Switch when |
|----------|---------|-------------|
| Monolith or services? | **Modular monolith** with clear module boundaries | Independent scaling or deploy cadence per team, more than about 3 teams |
| Database | **PostgreSQL** | Massive write fan-out (wide-column), graph traversal (graph DB), document-shaped data with no joins |
| API style | **REST + OpenAPI** for public APIs, tRPC/typed RPC inside a TS monorepo | Many clients with varied data needs (GraphQL), low-latency service-to-service (gRPC) |
| Sync or async? | Sync request/response | Work longer than about 1 s, fan-out, spiky load, cross-service consistency → queue + workers |
| Cache | None until measured; then HTTP/CDN → app (Redis) → DB | — |
| Auth | A managed provider (Clerk, Auth0, Cognito, Supabase) or a well-known library | Strong compliance or self-hosting requirement |
| Hosting | Managed platform (Vercel, Render, Fly, Cloud Run) | Cost at scale or special networking → Kubernetes or IaC on a cloud provider |

## Core patterns and when to use them
- **Layered/hexagonal:** domain logic sits behind ports, with adapters for DB, HTTP and queues. Use it for
  business-heavy domains.
- **CQRS:** separate read models when reads and writes differ greatly in shape or scale.
- **Event-driven with an outbox:** publish domain events transactionally (outbox table → relay).
  Consumers must be idempotent.
- **Saga:** multi-step distributed transactions with compensating actions. Prefer orchestration over
  choreography once there are more than 3 steps.
- **Strangler fig:** migrate a legacy system route by route behind a façade.
- **Backpressure and bulkheads:** bounded queues, timeouts on every network call, circuit breakers, and
  retries with jittered exponential backoff (only for idempotent operations).

## Reliability checklist
- Every network call has a timeout. Every retry has a budget. Every queue has a dead-letter queue.
- Idempotency keys for payments, webhooks and any "create" that clients may retry.
- Health checks (liveness separate from readiness). Graceful shutdown that drains in-flight work.
- Define SLOs (for example 99.9% of requests under 300 ms) and alert on error-budget burn, not raw CPU.

## Deliverables
- A **C4 context and container diagram** (Mermaid in markdown) in `.notebook/` or `docs/`.
- An **ADR for every significant choice** in `DECISIONS.md`.
- The **data model**: entities, relationships, ownership (which module or service owns which table).
- **Failure modes:** for each dependency, what happens when it is slow or down.

## Anti-patterns
A distributed monolith (services that must deploy together). A shared database across services. Resume-
driven tech choices. Premature microservices, event sourcing or Kubernetes. Abstraction layers with
only one implementation "for flexibility".

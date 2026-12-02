---
name: backend-api
description: Use when building or changing backend services and APIs (REST, GraphQL, gRPC, webhooks) in Node/TS, Python, Go, Java/Kotlin, C# or Rust. Covers API design, validation, auth, error handling, background jobs, idempotency, rate limiting and service testing.
---

# Backend and API Engineering

## API design (REST default)
- Resources are plural nouns (`/v1/invoices/{id}`). Use HTTP verbs semantically. Use status codes
  correctly: 200/201/204, 400 (validation), 401 (no or invalid auth), 403 (authenticated but forbidden),
  404, 409 (conflict), 422, 429, 500/503.
- **Contract first:** write the OpenAPI spec (or generate it from typed schemas) and validate requests
  and responses against it.
- Errors use one consistent shape, for example RFC 9457 Problem Details:
  `{ type, title, status, detail, instance, errors[] }`. Never leak stack traces.
- Use cursor pagination (`?cursor=&limit=`) for large or live lists, filtering through query params, and
  sparse fieldsets if needed.
- Version in the URL (`/v1`) or a header. Additive changes are free; breaking changes get a new version
  and a deprecation window.
- **Idempotency:** `PUT` and `DELETE` are idempotent by design. For `POST` that creates payments or
  orders, accept an `Idempotency-Key` header and store the result per key.

## Layering
`transport (HTTP/gRPC handler) → validation → service (business logic) → repository (data) → DB`.
Handlers are thin. Services do not know about HTTP. Repositories do not hold business rules. Inject
dependencies so they can be tested.

## Validation and types
Validate every input at the boundary with a schema library (zod/valibot, pydantic, go-playground/validator,
Jakarta Bean Validation). Parse, don't validate: convert to domain types once and trust them inside.

## Authentication and authorisation
- Use a proven library or provider. Hash passwords with **argon2id** (or bcrypt cost ≥ 12) and never roll
  your own crypto.
- Sessions: httpOnly, Secure, SameSite=Lax cookies. JWTs: short-lived access tokens, rotated refresh
  tokens, and verify `alg`, `iss`, `aud` and `exp`.
- **Authorise on every request and every object.** Check that the user owns or may access the record
  (prevents IDOR). Centralise policies (RBAC/ABAC).

## Reliability
- Timeouts on every outbound call. Retries with jittered exponential backoff, only for idempotent calls.
  Circuit breakers for flaky dependencies.
- Work over about 1 s goes to background jobs (BullMQ, Celery, Sidekiq, Temporal, cloud queues). Jobs are
  idempotent and have a dead-letter queue.
- Webhooks in: verify the signature, dedupe by event ID, respond 2xx fast and process asynchronously.
  Webhooks out: sign them, retry with backoff, and let receivers replay.
- Rate-limit by user or key (token bucket) and return `429` with `Retry-After`.
- Graceful shutdown: stop accepting work, drain in-flight requests, close pools.

## Observability
Structured JSON logs with a request ID, user ID and route, with no PII or secrets. RED metrics (rate,
errors, duration) per endpoint. OpenTelemetry tracing across services.

## Language defaults
- **Node/TS:** Fastify or Hono (or NestJS for large teams), zod, Drizzle or Prisma, Vitest, pino.
- **Python:** FastAPI + pydantic v2, SQLAlchemy 2 + Alembic, pytest, uv for dependencies, ruff + mypy.
- **Go:** the standard library `net/http` (1.22+ routing) or chi, sqlc or pgx, `testing` + testify,
  `slog`.
- **Java/Kotlin:** Spring Boot 3, Spring Data/JPA or jOOQ, JUnit 5 + Testcontainers.
- **C#:** ASP.NET Core minimal APIs, EF Core, xUnit.  **Rust:** axum + sqlx + tokio.

## Testing
Unit-test services with fakes. Integration-test repositories and handlers against a **real DB in
Testcontainers** rather than mocks. Contract-test APIs against the OpenAPI spec. Test authz explicitly:
user A cannot read user B's resource.

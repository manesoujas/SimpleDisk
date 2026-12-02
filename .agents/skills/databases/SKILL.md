---
name: databases
description: Use when designing schemas, writing or optimising queries, adding indexes, writing migrations, or choosing a datastore (PostgreSQL, MySQL, SQLite, MongoDB, Redis, DynamoDB, vector DBs). Covers normalisation, transactions, locking, query plans and zero-downtime migrations.
---

# Databases

## Schema design
- Start normalised (3NF). Denormalise only for a measured read-path need, and document how the copy stays
  in sync.
- Primary keys: `bigint` identity or **UUIDv7** (time-ordered, index-friendly). Avoid random UUIDv4 as a
  clustered key at scale.
- Use constraints as documentation that cannot rot: `NOT NULL`, `UNIQUE`, `CHECK`, foreign keys. The
  database is the last line of defence.
- Use `timestamptz` (UTC) for times and `numeric`/integer cents for money (never float). Use enums or
  lookup tables for closed sets.
- Add `created_at` and `updated_at` everywhere. Soft delete (`deleted_at`) only if it is needed, with
  partial indexes.

## Indexing
- Index foreign keys and the columns in frequent `WHERE`, `JOIN` and `ORDER BY` clauses. Composite index
  order is **equality columns first, then range**.
- Use covering indexes (`INCLUDE`) for hot read paths, partial indexes for filtered subsets, and
  GIN/trigram for search.
- Every index slows writes, so remove unused ones (`pg_stat_user_indexes`).

## Query performance
- **Always check `EXPLAIN (ANALYZE, BUFFERS)`** for new or slow queries. Look for sequential scans on big
  tables, row-estimate mismatches and nested loops over large sets.
- Kill N+1 queries: eager-load or batch (`WHERE id = ANY($1)`, DataLoader).
- Paginate with keyset pagination (`WHERE (created_at, id) < ($1, $2)`) rather than large `OFFSET`s.
- Select only the columns you need. Avoid `SELECT *` in application code.
- Use connection pooling (PgBouncer or the app pool) sized to the database, not to the number of app
  threads.

## Transactions and concurrency
- Keep transactions short and never make network calls inside one.
- Know your isolation level (Postgres defaults to Read Committed). Use `SELECT ... FOR UPDATE` or
  optimistic locking (a `version` column) for read-modify-write.
- Use upserts (`INSERT ... ON CONFLICT`) for idempotent writes. Acquire locks in a consistent order to
  avoid deadlocks.

## Zero-downtime migrations (expand → migrate → contract)
1. **Expand:** add the new nullable column or table. Create indexes with `CREATE INDEX CONCURRENTLY`.
2. Deploy code that writes to both old and new.
3. **Backfill** in batches (for example 1–10k rows per batch, throttled), never in one giant `UPDATE`.
4. Switch reads to the new column, then add constraints (`NOT VALID` then `VALIDATE`).
5. **Contract:** drop the old column in a later release.

Never rename or drop a column in use, or add a `NOT NULL` column with a volatile default on a large table,
in one step. Every migration is tested on a production-sized copy and has a rollback plan.

## Picking a store
| Need | Use |
|------|-----|
| General OLTP | PostgreSQL |
| Embedded, edge or local-first | SQLite (libSQL/Turso, D1) |
| Cache, rate limits, ephemeral queues | Redis/Valkey |
| Massive key-value with known access patterns | DynamoDB/Cassandra (design single-table around queries) |
| Vectors / semantic search | pgvector first; a dedicated vector DB (Qdrant, Milvus) at large scale |
| Analytics | ClickHouse, BigQuery, DuckDB (local) |
| Full-text search | Postgres FTS → Meilisearch/Typesense → OpenSearch |

## Testing
Run repository tests against a real database (Testcontainers or a throwaway local instance). Use
transactions that roll back per test, or truncate between tests. Run migrations up **and** down in CI.

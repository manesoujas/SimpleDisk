---
name: data-engineering
description: Use when building data pipelines, ETL/ELT, batch or streaming jobs, analytics models, data warehouses, or data quality checks (dbt, Airflow/Dagster/Prefect, Spark, Kafka, DuckDB, BigQuery, Snowflake, pandas/Polars).
---

# Data Engineering

## Principles
- **Idempotent and re-runnable:** rerunning a job for the same partition gives the same result
  (overwrite the partition or MERGE/upsert, never blind append).
- **Immutable raw layer:** land source data untouched (bronze), then clean and conform it (silver), then
  model it for consumers (gold/marts).
- **Schema contracts** with upstream producers. Detect schema drift and fail loudly instead of silently
  dropping columns.
- Partition by event date. Make backfills a first-class operation with the same code path as daily runs.

## Tooling defaults
| Need | Default |
|------|---------|
| Transformations in the warehouse | **dbt** (models, tests, docs, lineage) |
| Orchestration | Dagster (asset-based) or Airflow. Prefect for Python-heavy teams |
| Local or medium data | **DuckDB + Polars** (often replaces Spark below a few hundred GB) |
| Big batch | Spark / Databricks, BigQuery, Snowflake |
| Streaming | Kafka/Redpanda + Flink, or managed (Kinesis, Pub/Sub). Prefer micro-batch unless latency truly needs seconds |
| Table format | Parquet; Iceberg or Delta for ACID on a lake |

## Data quality
Test every model: uniqueness and not-null on keys, accepted values, referential integrity, row-count and
freshness thresholds, and distribution anomaly checks for critical metrics. Quarantine bad records
instead of failing silently or loading garbage. Alert the owner.

## Streaming specifics
Events carry an event time, a unique ID and a schema version. Expect duplicates and out-of-order arrival:
deduplicate by ID and use watermarks and windows. Consumers must be idempotent. Use a schema registry.

## Python data code
Use vectorised operations (Polars/pandas) instead of row loops. Declare dtypes explicitly. Use lazy
evaluation (Polars `scan_*`) for large files. Validate dataframes (pandera). Pin library versions because
results can change across versions.

## Privacy and governance
Classify columns (PII, sensitive). Mask or tokenise PII in non-production environments. Use column-level
access controls, and set retention and deletion processes (GDPR right to erasure). Document lineage.

## Testing
Unit-test transformation functions with small fixtures. Run dbt tests and contract tests in CI on a
sample dataset. Validate backfills by comparing aggregates between the old and new pipelines before
cutover. Record the results in `TEST-LOG.md`.

---
name: performance
description: Use when something is slow or resource-heavy (page load, API latency, DB queries, memory, CPU, bundle size), or when setting performance budgets. Covers measuring, profiling, caching and frontend and backend optimisation.
---

# Performance

## Rule zero: measure, then change, then measure again
Never optimise on intuition. Record a baseline (p50/p95/p99, not averages), change **one** thing, and
re-measure under the same conditions. Log both numbers in `TEST-LOG.md`.

## Find the bottleneck
- **Frontend:** Lighthouse/PageSpeed, Chrome DevTools Performance panel (long tasks over 50 ms), the
  `web-vitals` library in production (field data beats lab data), and a bundle analyser.
- **Backend:** APM or OpenTelemetry traces to see where time goes (DB, external calls or CPU). Profilers:
  `clinic`/`0x` (Node), `py-spy`/`scalene` (Python), `pprof` (Go), async-profiler/JFR (JVM).
- **Database:** `pg_stat_statements` for top queries by total time, then `EXPLAIN ANALYZE` (see
  `databases`).

## Frontend wins (biggest first)
1. Ship less JavaScript: code-split by route, lazy-load below the fold, remove heavy dependencies
   (moment → date-fns/Temporal, lodash → native), avoid barrel imports.
2. Images: modern formats (AVIF/WebP), responsive `srcset`, explicit width and height, lazy loading, and
   `fetchpriority="high"` on the LCP image.
3. Fonts: `font-display: swap`, subset, self-host, preload only the critical one.
4. Render: SSR/SSG for content, stream with Suspense, avoid client-side waterfalls.
5. INP: break up long tasks (`scheduler.yield`, chunking), move heavy work to Web Workers, virtualise
   long lists (TanStack Virtual).
6. CLS: reserve space for images, ads and embeds, and avoid inserting content above existing content.

## Backend wins
1. Remove N+1 queries and add the missing indexes (usually 80% of the gains).
2. Parallelise independent I/O (`Promise.all`, `asyncio.gather`, goroutines + errgroup).
3. Cache in layers: HTTP (`Cache-Control`, ETag) → CDN → app (Redis) → memoisation. Decide the
   **invalidation strategy before adding a cache** (TTL, write-through, event-based) and guard against
   stampedes (locks, stale-while-revalidate).
4. Move slow work off the request path into queues.
5. Pool connections, reuse HTTP clients (keep-alive), and compress responses (br/gzip).
6. Pick the right algorithm and data structure. O(n²) over user data eventually explodes.

## Budgets (enforce in CI where possible)
- Web: LCP < 2.5 s, INP < 200 ms, CLS < 0.1, a JS budget per route (size-limit or bundlewatch).
- API: p95 latency target per endpoint (for example < 300 ms), and error rate below 0.1%.
- Load-test with k6 before launches. Find the knee of the latency curve, not just the maximum RPS.

## Anti-patterns
Micro-optimising cold code. Caching without invalidation. `useMemo` everywhere. Premature sharding.
Benchmarks without warm-up or with tiny datasets.

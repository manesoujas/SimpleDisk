---
name: frontend-engineering
description: Use when building or changing web UI code in React, Next.js, Vue, Nuxt, Svelte, Angular or plain TS/HTML/CSS. Covers component architecture, state management, data fetching, rendering strategies (SSR/SSG/RSC), forms, styling, performance and frontend testing.
---

# Frontend Engineering

## Component architecture
- **One responsibility per component.** Split container (data) from presentational (props → UI) when the
  logic is non-trivial.
- Props are typed and minimal. Pass data, not whole stores. Avoid boolean-prop explosions: use a
  `variant` union or composition (`children`, slots).
- Co-locate a component, its styles, its tests and its stories. Do not create a shared `utils` dumping
  ground. Name things after the domain.
- Derive state; do not duplicate it. If a value can be computed from props or state, compute it (memoise
  only if a measurement shows it is expensive).

## State: pick the smallest scope that works
| Kind | Tool |
|------|------|
| Server data (fetched, cached, shared) | **TanStack Query / SWR / RSC fetch**, never hand-rolled in useEffect |
| URL-worthy (filters, tabs, pagination) | URL search params |
| Form state | React Hook Form + zod (or the framework's native form actions) |
| Local UI | `useState` / `useReducer` / signals |
| Cross-cutting client state | Zustand / Jotai / Pinia. Redux Toolkit only for very complex flows |

## Next.js / React 19+ (App Router)
- Server Components by default. Add `"use client"` only at interactive leaves.
- Fetch in Server Components, in parallel (`Promise.all`), to avoid waterfalls. Stream with `<Suspense>`
  and `loading.tsx`.
- Use Server Actions for mutations, with zod validation and an authorisation check inside each action.
  Revalidate with tags or paths.
- Never import server-only code (DB, secrets) into client components. Use `import "server-only"`.
- Use `next/image`, `next/font` and route-level code splitting. Dynamically import heavy client-only widgets.

## Vue / Nuxt and Svelte
- Vue: use `<script setup lang="ts">`, composables for reusable logic, Pinia for shared state, and
  `defineProps` with types.
- Svelte 5: use runes (`$state`, `$derived`, `$effect`). Keep `$effect` for real side effects only.

## Styling
- Use design tokens (CSS variables) as the single source of truth for colour, spacing, radius, type and
  shadow.
- With Tailwind: keep the config theme as the token source, extract components rather than `@apply`
  soup, and use `clsx`/`cva` for variants.
- Use container queries for component-level responsiveness and logical properties (`margin-inline`) for
  RTL readiness.

## Data fetching and resilience
- Every async UI has **loading, error, empty and success** states. Skeletons should match the final
  layout so nothing shifts.
- Use optimistic updates with rollback for snappy mutations. Prevent double-submit.
- Cancel stale requests (AbortController or the query library). Debounce search input.

## Performance budget (check against it)
- Core Web Vitals: **LCP < 2.5 s, INP < 200 ms, CLS < 0.1** at the 75th percentile on mobile.
- Initial JS under about 170 KB compressed for content sites. Lazy-load below the fold. Avoid barrel-file
  imports from large libraries.
- Avoid re-render storms: stable keys, no inline object or array props to memoised children, and split
  contexts.

## Testing
- **Vitest/Jest + Testing Library:** query by role and label as a user would. Test behaviour, not
  implementation.
- **Playwright** for critical flows, with at least one mobile viewport. Mock the network at the boundary
  with MSW.
- Use visual regression (Playwright screenshots or Chromatic) for design-system components.
- Accessibility: run `@axe-core/playwright` in the E2E suite.

## Common bugs to check for
Stale closures in effects, missing effect cleanup, hydration mismatches (dates, random values,
`window` during SSR), race conditions on fast navigation, unhandled promise rejections, keys equal to the
array index in reorderable lists.

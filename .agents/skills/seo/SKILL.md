---
name: seo
description: Use when building public websites, landing pages, blogs, docs or e-commerce that need search visibility and good link previews, covering technical SEO, metadata, structured data, sitemaps, rendering strategy, Core Web Vitals, internationalised SEO and AI-search readiness.
---

# SEO (technical first)

## Make it crawlable and indexable
- Important content must be in the **server-rendered HTML** (SSR/SSG). Don't rely on client-only
  rendering for pages that need to rank.
- One canonical URL per page (`<link rel="canonical">`). Keep URLs clean and lowercase with hyphens,
  and 301-redirect old URLs.
- `robots.txt` must not block CSS/JS or important paths. Use `noindex` for search results, carts,
  staging and thin pages. **Staging must never be indexable.**
- Provide an XML sitemap (split above 50k URLs) referenced in `robots.txt`, and a real HTTP 404 for
  missing pages (not a 200 "not found" page).

## Per-page metadata
- A unique `<title>` (about 50–60 characters, primary topic first) and a `meta description` (about
  150–160 characters, written to earn the click).
- One `<h1>` that states the page topic, then a logical heading order.
- Open Graph and Twitter card tags (`og:title`, `og:description`, `og:image` at 1200×630) for link
  previews.
- Descriptive `alt` text on content images, and descriptive link text (not "click here").

## Structured data (JSON-LD)
Add schema.org types that match the content: `Organization`, `WebSite`, `Article`, `Product` with
`Offer` and `AggregateRating`, `FAQPage`, `BreadcrumbList`, `LocalBusiness`, `SoftwareApplication`.
Validate with Google's Rich Results Test. Never mark up content that isn't visible on the page.

## Performance is ranking
Core Web Vitals (LCP, INP, CLS) are ranking signals and conversion drivers. See the `performance`
skill. Mobile-first: Google indexes the mobile rendering.

## International
Use `hreflang` alternates per locale plus `x-default`, locale-specific URLs, and translated metadata
(see the `i18n` skill).

## Content and AI search
Answer the searcher's question clearly and early. Use descriptive headings, lists and tables, which
also help AI answer engines quote you accurately. Show authorship and dates for trust (E-E-A-T). Avoid
thin or duplicate pages. Consider `llms.txt` for docs sites.

## Framework notes
Next.js: use the Metadata API (`generateMetadata`), `app/sitemap.ts`, `app/robots.ts`, and
`opengraph-image`. Nuxt: `useSeoMeta`. Astro is static by default, which is good for content sites.

## Verify
Check the rendered HTML (view-source, or `curl` the page) for title, meta, canonical and JSON-LD.
Run Lighthouse's SEO and performance audits, validate structured data, and check Search Console
coverage after launch. Log the checks in `TEST-LOG.md`.

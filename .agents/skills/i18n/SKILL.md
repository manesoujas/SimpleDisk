---
name: i18n
description: Use when making an app multilingual or multi-region, covering translations, pluralisation, date/number/currency formatting, right-to-left layouts, locale routing, time zones and translation workflows (i18next, react-intl/FormatJS, next-intl, vue-i18n, Lingui, gettext, ICU MessageFormat).
---

# Internationalisation (i18n) and Localisation (l10n)

## Foundations
- **No hard-coded user-facing strings.** Use message keys with ICU MessageFormat:
  `"cart.items": "{count, plural, one {# item} other {# items}}"`. Languages have up to six plural
  forms, so never build plurals with `count === 1 ? ... : ...`.
- **Never concatenate translated fragments** (`t('hello') + name`). Word order differs by language. Use
  placeholders: `"greeting": "Hello, {name}"`.
- Give translators context: descriptions per key and screenshots where possible. Keys are semantic
  (`checkout.pay_button`), not English sentences.
- Store and transmit UTF-8 everywhere. Test with real non-Latin scripts and emoji.

## Formatting: always via `Intl`
- Dates and times: `Intl.DateTimeFormat`. Store **UTC**, display in the **user's** time zone, and keep
  the IANA zone (`Asia/Kolkata`) per user.
- Numbers and currency: `Intl.NumberFormat(locale, { style: 'currency', currency })`. The currency comes
  from the order, not the locale.
- Relative time with `Intl.RelativeTimeFormat`, lists with `Intl.ListFormat`, sorting with
  `Intl.Collator`.

## Layout
- Text expands by 30–40% in German and Finnish. Never use fixed-width buttons for text, and test with
  pseudo-localisation (`[!!! Ŝéţţîñĝš !!!]`).
- **RTL** (Arabic, Hebrew): set `<html dir="rtl" lang="ar">`, use CSS logical properties
  (`margin-inline-start`, `inset-inline-end`, `text-align: start`), and mirror directional icons but
  not media controls or logos.
- Font stacks must cover the target scripts (for example Noto for CJK and Indic scripts).

## Routing and detection
Use locale in the URL (`/de/pricing`) for SEO, with `hreflang` alternates. Detect from
`Accept-Language` on first visit, but let the user's explicit choice win and persist it. Fall back
`de-AT` → `de` → default.

## Workflow
Extract keys automatically (i18next-parser, FormatJS extract, Lingui). Fail CI on missing keys in
shipped locales. Use a translation management system (Crowdin, Lokalise, Tolgee) for anything beyond a
couple of languages. Machine translation is fine for a first draft, with human review for key flows.

## Testing
Unit-test messages with plural edge cases (0, 1, 2, 5, 21) in a language with complex plurals (Polish
or Arabic). Run E2E in one LTR and one RTL locale, plus a pseudo-locale screenshot pass with
`sd shot` to catch truncation.

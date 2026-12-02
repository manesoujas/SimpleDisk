---
name: accessibility
description: Use when building or reviewing any user interface for accessibility, including WCAG 2.2 AA compliance, keyboard navigation, screen readers, focus management, ARIA, colour contrast and accessible forms, modals and custom widgets.
---

# Accessibility (WCAG 2.2 AA baseline)

## Semantics first, ARIA last
- Use native elements: `<button>` for actions, `<a href>` for navigation, `<label for>` for inputs,
  `<nav>`, `<main>`, `<header>` and `<footer>` for landmarks, and headings in order (`h1` → `h2` → `h3`)
  with no skipped levels.
- **The first rule of ARIA is not to use ARIA** if a native element does the job. A `div` with an
  onClick is a bug.
- Every image has `alt` (empty `alt=""` for decorative images). Icon-only buttons have an
  `aria-label`.

## Keyboard
- Everything that works with a mouse also works with a keyboard. Tab order follows visual order. Avoid
  `tabindex` greater than 0.
- Focus is **always visible** (`:focus-visible` with at least 3:1 contrast). Never set `outline: none`
  without a replacement.
- Modals trap focus, close on Esc, and return focus to the trigger. Use the native `<dialog>` where you
  can.
- Provide a skip link to `<main>`.

## Custom widgets
Follow the WAI-ARIA Authoring Practices pattern exactly (tabs, combobox, menu, listbox, disclosure):
the right roles, `aria-expanded`/`aria-selected`/`aria-controls`, and arrow-key behaviour. Prefer a
tested headless library (Radix, React Aria, Headless UI, Ark) over hand-rolling.

## Forms
Visible labels, `aria-describedby` for hints and errors, `aria-invalid` on fields with errors, an error
summary on submit that moves focus to it, and `autocomplete` attributes. Never show errors in colour
alone.

## Dynamic content
Use `aria-live="polite"` for async status messages (saved, results updated). Move focus deliberately on
route change in SPAs (to the `h1` or main region).

## Visual
Contrast of at least 4.5:1 for text and 3:1 for UI components and large text. Text resizes to 200%
without breaking. Reflow at 320 px wide. Honour `prefers-reduced-motion`. Targets are at least 24×24 px
(WCAG 2.2) and ideally 44 px.

## Testing
1. Automated: axe (`@axe-core/playwright`, `jest-axe`) and Lighthouse. These catch about 30–40% of issues.
2. Keyboard-only walkthrough of every flow.
3. Screen-reader smoke test: NVDA (Windows), VoiceOver (macOS/iOS) or TalkBack (Android). Check that
   names, roles, states and reading order make sense.
4. Zoom to 200% and 400%, and check high-contrast or forced-colours mode.

Record the results in `TEST-LOG.md` with the tool and method.

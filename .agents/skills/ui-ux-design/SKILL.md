---
name: ui-ux-design
description: Use when making visual or interaction design decisions such as layout, typography, colour, spacing, design systems, landing pages, dashboards or forms, or when critiquing a screenshot of a UI. Helps produce distinctive, usable interfaces instead of generic AI-template looks.
---

# UI/UX Design

## Ground the design in the subject
Before choosing any colour or font, answer three questions: **What is this for? Who uses it? What is the
one job of this screen?** Distinctive design comes from the subject's own world (its materials,
vocabulary and artefacts), not from a trend. A tool for radiologists and a game for 10-year-olds should
not look alike.

## Layout
- Use one grid (4 or 8 px base) and one spacing scale (for example 4, 8, 12, 16, 24, 32, 48, 64, 96).
  Never use arbitrary values.
- Hierarchy comes from **size, weight, contrast and space**, in that order. Use colour last.
- Group related items with proximity before reaching for borders or cards. Use cards only for content
  that really is a separate item.
- Keep line length at 45–80 characters. Generous whitespace signals quality and dense layouts signal
  power tools; choose on purpose.

## Typography
- Use one or two families. If two, make them clearly different (for example a serif display with a sans
  body). Choose them for the subject, not out of habit.
- Use a modular type scale (for example a ratio of 1.2–1.333). Body text is 16 px minimum on the web,
  with a line height of 1.4–1.6 for body and 1.1–1.2 for display.
- Use tabular numbers for data tables and prices.

## Colour
- Define **roles, not swatches**: background, surface, text-primary, text-muted, border, accent, and
  success, warning and danger, each with light and dark values.
- Contrast must be **at least 4.5:1** for body text and **at least 3:1** for large text and UI
  boundaries. Never rely on colour alone to convey meaning.
- Use one accent, applied sparingly, for the primary action and key state.

## Avoid the generic "AI-generated" look
These are tells. Use them only if the brief really calls for them:
- A purple/blue gradient hero with a centred headline and two buttons.
- A cream background with a serif headline and a terracotta accent, or a near-black background with an
  acid-green accent.
- Three identical feature cards with icons. Fade-up animations on every section.
- Numbered markers (01/02/03) on content that is not a sequence. Emoji as icons. One word in a headline
  highlighted in a different colour.
- Placeholder copy such as "Unlock the power of...", "Seamless", "Revolutionize".

Do this instead: real content, one strong visual idea, deliberate asymmetry where it helps, and a single
orchestrated motion moment at most.

## Interaction and states
- Every interactive element has hover, focus-visible, active, disabled and loading states.
- Feedback within 100 ms. Show progress for anything over 1 s. Use optimistic UI where it is safe.
- Forms: labels always visible (never placeholder-only), inline validation on blur, errors that say how
  to fix the problem, and the primary action at the end of the flow.
- Empty states teach: what goes here, and a button to add the first one.
- Destructive actions ask for confirmation, or better, offer undo.

## Responsive
Design mobile-first at 375 px, then 768 and 1440. Tap targets are at least 44×44 px. There is no
horizontal scroll. Put key actions within thumb reach on mobile.

## Critique protocol (use on every screenshot)
1. What is the first thing the eye lands on, and is it the right thing?
2. Can you tell what the page is for within 3 seconds?
3. Count the font sizes, colours and spacing values in use. Fewer is better.
4. What looks unaligned, cramped or orphaned?
5. Which states are missing (empty, error, long text, zero data)?
6. Does it look like a template? If so, which single change would make it distinctive?

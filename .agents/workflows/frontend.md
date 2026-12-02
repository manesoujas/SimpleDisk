---
description: Build or change UI with a design-first loop and visual checks in the browser at three viewport widths
---

# /frontend: Ship UI that is designed, not just coded

Load these skills: `frontend-engineering`, `ui-ux-design` and `accessibility`.

1. **Brief.** Who is the user? What is the main job of this screen? What world does the subject come
   from? Read the existing design system (tokens, components, Tailwind config, theme) and reuse it before
   inventing anything new.
2. **Design direction.** Write five lines in the session log covering layout, type scale, colour roles,
   spacing scale, and the one memorable element. Avoid the generic AI-template look described in
   `ui-ux-design`.
3. **States first.** List every state and design each one: loading, empty, error, partial, success,
   disabled, long content, overflow and offline.
4. **Build.** Use semantic HTML, one component per responsibility, typed props, and design tokens instead
   of hard-coded values. Test the logic (hooks, reducers, formatters) and the interactions (Testing
   Library).
5. **Look at it.** Run the dev server, then `node .agents/sd/sd.mjs shot <url> --name <page>`. It saves
   screenshots at **375, 768 and 1440 px** with a report (console errors, failed requests, overflow, small
   tap targets, axe violations) and logs a TEST-LOG row. **Open every PNG** and critique it honestly
   against the checklist below. Fix what you find and shoot again. Do at least 2 rounds. When the screen
   is approved, save it as the reference with `--baseline`; later changes then show exactly which pixels
   moved. Then run `/second-opinion` with the design reviewer.
6. **Interact with it.** Click through the flow. Do a keyboard-only pass (Tab, Shift+Tab, Enter, Esc).
   Check the console for errors and warnings and the network tab for failed requests.
7. **Measure.** Where feasible, run Lighthouse or an equivalent on the changed page for performance and
   accessibility.
8. **Record.** Add a TEST-LOG row for each viewport and interaction check, and put design choices in
   `DECISIONS.md`.

**Visual checklist:**
- Elements align to a grid, and spacing follows one consistent scale.
- The type hierarchy can be read within 3 seconds.
- Contrast is at least 4.5:1 for body text and 3:1 for large text.
- Tap targets are at least 44 px.
- There is no horizontal scroll at 375 px.
- Focus is always visible.
- Nothing shifts during load, and images have explicit sizes.
- Motion respects `prefers-reduced-motion`.

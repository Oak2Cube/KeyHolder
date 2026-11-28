# ADR 0013 — UI polish baseline

- **Status:** Accepted
- **Date:** 2026-11-28

## Context

Milestone 1 unlocked vault UI has been polished through several passes: three-panel layout, full-area editor, tags with colors, entry icons, list rows, and related spacing and controls.

## Decision

From this point, **UI polish for the unlocked vault is considered accomplished**.

Further UI changes are accepted **only when there is a justified need** (for example a real usability bug, accessibility issue, or a feature that cannot ship without a layout change). Such changes must **not break** existing views, spacing, scroll behavior, or other adjustments already in place without an explicit reason documented with the change.

## Consequences

- Cosmetic tweaks without a clear need should be declined.
- Feature work that touches the UI should reuse current patterns (panels, editor, icon tiles, tag editors) and preserve established layout and styling unless the change itself requires otherwise.

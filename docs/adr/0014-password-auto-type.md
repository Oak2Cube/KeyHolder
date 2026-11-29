# ADR 0014 — Password Auto-Type with guarded SendInput

- **Status:** Proposed
- **Date:** 2026-11-29
- **Milestone:** 2A

## Context

Copying a password exposes it through the Windows clipboard, even when clipboard history and cloud upload are disabled and the app clears its value after a timeout.
KeyHolder needs an optional way to enter only the selected password into another application without using the clipboard.

Windows `SendInput` sends keystrokes to the control that currently has keyboard focus.
It is subject to User Interface Privilege Isolation (UIPI): a normal process may inject input only into a process at an equal or lower Windows integrity level.
Focus can also change while KeyHolder minimizes, so sending without checking the restored foreground window could disclose the password to the wrong application.

## Decision

After Milestone 2, add a **Transmit** button next to **Copy** in the password row.
Its tooltip is exactly:

> Click in the password input field first, then press this button.

Transmit is password-only.
There is no notes Auto-Type, username sequence, Tab, Enter, form submission, clipboard write, or automatic Reveal.

When the user activates Transmit, the app:

1. Remembers the previously active non-KeyHolder top-level window.
2. Reads that window's process integrity level. If the process or token cannot be inspected, or its integrity level is higher than KeyHolder's, it aborts and informs the user without decrypting or transmitting the password.
3. Unlocks only the selected entry's secret envelope and obtains only its password.
4. Minimizes KeyHolder and waits 750 milliseconds for the Windows minimize animation and focus restoration.
5. Reads the foreground top-level window again. It must have the same window handle as the remembered target, still belong to the same process, and still have an equal or lower integrity level. Otherwise the app aborts before input.
6. Uses `SendInput` with Unicode keyboard input to type only the password into the control that currently has focus in that target window.
7. Clears temporary password and input buffers when possible.

The top-level-window check cannot identify or authenticate the exact child control.
The user must first place the caret in the intended password field.
KeyHolder does not use `SetForegroundWindow`, elevation, `uiAccess`, or another privilege workaround to bypass Windows focus or UIPI restrictions.

If `SendInput` reports zero or fewer input events than requested, the app must not retry automatically because a retry could duplicate a partial password.
It clears temporary data, restores KeyHolder, and shows a non-secret failure message.
Target, integrity, or focus-check failures also restore KeyHolder and show a non-secret explanation.

## Consequences

### Benefits

- The password does not enter the Windows clipboard.
- Only the selected password is decrypted and transmitted.
- Target-window and integrity checks reduce wrong-window disclosure and predictable UIPI failures.
- Unicode input avoids dependence on the active keyboard layout for most standard Windows controls.

### Limits and risks

- A focus change after the final check can still redirect some or all input.
- The target top-level window can be verified, but the exact focused child control cannot.
- Keyloggers, keyboard hooks, accessibility software, malware, screen capture, and the receiving process may observe the password.
- Some applications, remote sessions, games, browsers, and custom controls may reject or transform injected Unicode input.
- `SendInput` failure does not reliably identify UIPI as its cause, so the explicit integrity check is required for a useful error but cannot make delivery guaranteed.
- Auto-Type is a convenience and clipboard-reduction control, not protection against a compromised endpoint.

## Alternatives considered

- **Clipboard only** — simpler, but exposes the password to clipboard readers during the timeout.
- **Type into whichever window is foreground after the delay** — rejected because a focus race could disclose the password.
- **Force focus with `SetForegroundWindow`** — rejected; Windows focus restrictions are intentional, and forced focus still cannot prove the correct field.
- **Run KeyHolder elevated or use `uiAccess`** — rejected; increasing privilege expands the attack surface and weakens the UIPI boundary.
- **Browser-specific autofill or extensions** — remains outside version 1.

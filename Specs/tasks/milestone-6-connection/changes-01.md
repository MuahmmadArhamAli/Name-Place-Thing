# Review correction 01: duplicate identity and bounded recovery completion

Status: required during the first implementation review.

The current `SessionSystem.CommitVerifiedIdentity` change may replace any existing binding for the same verified service identity, including a still-live client. Distinguish a stale binding left by transport loss from a genuinely live duplicate before replacement. Keep nonce-backed proof and ban checks. Reject the live duplicate without removing its roster entry or points; allow a stale connection to be replaced and disconnected. Verify the behavior with a focused check or live MCP flow.

The `RecoverRelayAsync` grace outcome must remain usable if a cancelled service operation does not finish promptly. Do not await an unbounded cleanup after showing the terminal failure. Keep cleanup and later join operations serialized so they cannot overlap; record any service operation that remains stuck. Verify the countdown terminates and the UI has a usable action after the 20-second window.

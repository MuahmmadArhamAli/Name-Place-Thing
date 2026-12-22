# Milestone 6: host migration and resilience

Status: implementation present, end-to-end validation incomplete; see the [milestone lead review](review.md). [Request 01](request-01.md) selects simple best-effort host recovery. Task 1 client return is lead-reviewed with live MCP evidence. Task 2 roster rules pass focused checks and primary Editor compile; its live MCP pass remains open. Task 3 complete Writing/Review checkpoint delivery passed, with a later readback-pressure correction and a documented SDK no-retry limit. Task 4 has production host-wait/voluntary-transfer code and partial live evidence, but not full survivor gameplay. Task 5 found no further UI correction; its three-peer run lost Relay during Ready/Start, leaving Writing/Review/score agreement open.

## Player-visible result

A player who briefly loses the connection can return to the same live match with their identity and points. If the host disappears, peers see a paused host-wait screen, a deterministic successor restores the match, and play continues from the current phase. Voluntary host exit transfers immediately. Departed players leave the live roster, while their current-round answers and completed history remain. Kicked identities remain banned for the room.

Use the existing basic Unity UI as the demonstration. The goal is a readable gameplay flow with a few clear states and actions. Follow the [multiplayer game specification](../multiplayer-game/implementation.md), the delegated implementation workflow, and Unity coding conventions. Build on [Milestone 5](../milestone-5/implementation.md). Preserve unrelated workspace changes and asset GUIDs.

## Tasks and order

1. [Connection and client return](../milestone-6-connection/implementation.md): resolve active-match readmission and the existing Relay recovery path; show the 20-second client-only return countdown.
2. [Roster, departure, and identity](../milestone-6-roster/implementation.md): define grace, retained answers, removed live eligibility, stable identity, kick ban, and phase-specific return behavior.
3. [Protected recovery snapshots](../milestone-6-snapshots/implementation.md): version and distribute enough state off-host to restore a match while keeping unrevealed answers private.
4. [Host pause and transfer](../milestone-6-migration/implementation.md): establish the supported NGO authority restoration path, deterministic successor, peer reconnection, and voluntary transfer.
5. [Basic UI and multiplayer validation](../milestone-6-ui-validation/implementation.md): finish the player-facing states and one light end-to-end pass using Unity MCP Multiplayer Play Mode.

Agree on shared contracts before editing `SessionSystem`, `MatchSystem`, `BootstrapSystem`, or the Bootstrap scene. Serialize edits to those shared files. Keep Session responsible for service/transport state, Match authoritative for game rules, and Bootstrap the explicit scene owner and UI mediator. Do not create parallel phase machines.

## Architecture gate and limits

The [Relay investigation](../relay-review-disconnect/implementation.md) found that fresh active-match JoinById can connect NGO yet fail identity admission. That must be repaired and verified before a reconnect or migration success claim. The Sessions host-changed event does not transfer NGO authority or canonical match state; the migration task must verify a supported rebind and restore sequence using installed packages before committing to one. Public spectator snapshots do not contain the private state required for recovery.

The 20-second window starts at detected disconnection, not at an assumed network outage time. Measure actual state delivery and timer drift after a host failure; do not promise lossless crash recovery. Keep Android/network timeout claims outside this milestone's MCP-only evidence.

## Completion review

Each task receives a spec review and focused validation. The lead then reviews actual diffs and cross-task behavior: one authority, identity and ban continuity, privacy, phase/deadline agreement, retained answer scoring, stale-host rejection, visible recovery UI, and clean failure states. Use two or three independent MCP play instances, focused deterministic checks where useful, and no player build or desktop control. Record exact passes and unresolved limits. Implement only after the user asks to start.

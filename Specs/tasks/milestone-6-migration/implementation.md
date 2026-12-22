# Milestone 6 task: host wait and authority transfer

Status: production implementation present under [Milestone 6 Request 01](../milestone-6/request-01.md); receipt race corrected under [correction 01](changes-01.md). Primary Editor compile and a real voluntary transfer/exit passed. Complete three-peer Writing/Review continuation remains unverified; see [validation](validation.md). This task is not complete.

## Player-visible result

If the host connection disappears, remaining players see **Waiting for host** and a 20-second countdown. If Sessions elects a host and a fresh authority restores the match in time, players resume from the saved phase and remaining time. Otherwise the UI offers Return to entry. A voluntary host Leave freezes the match, waits for confirmation of a final checkpoint, and assigns the longest-present connected, verified player before leaving.

Read the [game plan](../multiplayer-game/implementation.md), [Milestone 5 handoff](../milestone-5/implementation.md), [Relay investigation](../relay-review-disconnect/implementation.md), [recovery checkpoint task](../milestone-6-snapshots/implementation.md), and [connection task](../milestone-6-connection/implementation.md). Follow the delegated implementation workflow and Unity coding conventions. Preserve unrelated workspace changes and Unity `.meta` GUIDs.

## Architectural gate before full implementation

Sessions host election alone is not NGO state migration. First evaluate the installed Multiplayer Services 2.5.1 `WithHostMigration(custom IMigrationDataHandler, interval, timeout)` path. Its NetworkModule appears to reset NGO and create a fresh Relay binding after host change; `Apply()` receives Lobby migration bytes before the new host starts. Use independent MCP Multiplayer Play Mode instances to prove a minimal handoff: the old host stops, one designated client obtains valid host authority and fresh Relay/NGO binding, a peer joins that binding, and both receive one authoritative phase/epoch. Prove a voluntary handoff separately; the existing host `ReleaseRoomAsync` deletes the session and must not be used for transfer. Check service-side room discoverability and join-code behavior, actual event order, payload limit, and whether staged state can be imported after NGO server start. If this path fails, revise the design and report the blocker; do not simulate success with local UI state. The active-match rejoin fault documented by the Relay investigation must be resolved or explicitly isolated before a full milestone pass.

## Authority and election rules

- Detect host loss separately from the 20-second grace timer; start grace after detection. During wait, all surviving peers freeze their displayed phase countdown at the remaining authoritative duration. There is no scoring, review advance, draft submission, or vote processing until an authority resumes.
- Voluntary transfer chooses the longest-present *connected, verified, non-banned* player using persisted join order, with stable identity as a deterministic tie breaker. Automatic recovery follows the Sessions election. An authority epoch increments once for takeover. Reject commands and checkpoints from old authorities, and restore only on the Sessions-appointed NGO server.
- After takeover, the former host may return as a regular player with a separate scoring identity. Revalidate service identity and role on every command. Rebuild connection-bound state only after NGO admission verifies each new connection.
- On successful takeover, import the newest complete acknowledged checkpoint, recreate Relay/NGO authority, reconnect peers, then unpause the saved phase clock. The roster/return task owns removal and participation details. Restore the kick ban before admitting any reconnection.
- Voluntary host Leave begins a coordinated immediate transfer while the current host can still send a final checkpoint. The current host exits only after the handoff outcome is clear; show a simple progress state to the host and peers. If no eligible successor remains, end the room with an understandable UI message.

## Ownership and expected files

`SessionSystem` owns Sessions/Relay lifecycle, host role and reconnect binding. `MatchSystem` remains the sole gameplay authority and imports the checkpoint only when running as the new NGO server. `BootstrapSystem` coordinates Session, Match, Recovery, and the existing UI through their handler interfaces. Put election/epoch state with recovery code under `Assets/Game/Recovery/`; use the existing `BootstrapUiSystem`/scene for a small waiting and error panel. Avoid sibling direct references, extra screens, global lookups, and Console-only demonstration. Exact methods and files depend on the architectural proof.

## Light validation after authorization

Use Unity MCP and independent Multiplayer Play Mode instances, without desktop control or builds. Prove the minimal handoff first. Then host a short match with at least three players, disconnect the host during Writing and once during Review, and finish a round with matching phase, remaining time, category decisions, and scores on survivors. Also try a returning host within grace and voluntary host Leave. Inspect each visible UI and Console for errors; record detection delay separately from grace, checkpoint age, and any difference between saved and restored state. Keep the test focused; do not run a broad stress suite.

## Acceptance criteria and known limits

Exactly one surviving authority resumes, the old authority cannot issue accepted commands, and no active phase time elapses during host wait. Remaining players can continue actual gameplay, including drafts/review/scoreboard, through the same room and see matching results. Recovery failure leaves a clear route to the entry screen. A crash can lose changes newer than the last acknowledged checkpoint; report the observed bound. Android network timeout tuning remains Milestone 7, and no PC or Android build is part of this task.

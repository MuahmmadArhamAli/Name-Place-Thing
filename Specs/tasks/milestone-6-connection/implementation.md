# Milestone 6 task 1: dependable admission and client return

Status: implemented and lead-reviewed. [Review correction 01](changes-01.md) covers live duplicate identity and bounded recovery completion. Unity MCP checks passed for ordinary Writing/Review admission, two real client ProtocolTimeout returns (7.360s and 6.242s), an injected scored return (6.800s), and 20.007s grace expiry with visible Return. Three views agreed on Writing round 2/revision 27 and 30/0/0 points. Final code compiled with zero C# errors in three editors and passed focused `git diff --check`. A full duplicate-login attempt and the final cleanup-pending Return click were not replayed live; the host liveness probe was checked directly. Underlying WSS close cause remains unknown.

## Player-visible result

A player can join an ongoing room and actually reach admitted, synchronized gameplay. If that player's transport drops, only that player sees a 20-second reconnect countdown. A successful return restores their verified identity, points, and current public state, then resumes any participation that remains valid for the current phase. A failed return ends with a clear, usable Join/Leave path. The other players continue their match.

## Sources and boundary

Follow [the game plan](../multiplayer-game/implementation.md), [Milestone 5](../milestone-5/implementation.md), [role snapshots](../milestone-5-role-snapshots/implementation.md), and [the open Relay investigation](../relay-review-disconnect/implementation.md), especially its [handoff](../relay-review-disconnect/session%20handoff.md). Apply the delegated implementation workflow and Unity coding conventions. Preserve Sessions/Relay WSS/NGO, service-backed identity proof, authoritative Match state, and Unity GUIDs. Do not claim that NGO connection alone is admission.

This task owns a dependable same-room join/rejoin path to a *surviving host*, client transport cleanup/retry, countdown presentation, and server-time catch-up. The [roster task](../milestone-6-roster/implementation.md) owns phase-specific eligibility and removal of live flags. The snapshot and migration tasks own off-host state and host loss. No new network stack, second phase owner, generic recovery framework, desktop control, or player build.

## Approach and ownership

1. First repair the deterministic active-match late-join failure in the existing identity challenge/proof path. Compare normal late join with Waiting join through independent Multiplayer Play Mode instances. Keep the nonce and service identity proof; admit only after it succeeds. Identify the first failed outbound hop before choosing a small fix. A late join must receive later phase and score updates, not merely its first snapshot.
2. On an unintentional *non-host* transport failure, `SessionSystem` owns bounded teardown and fresh Relay/Sessions reconnection to the same room. Repair and extend its existing `RecoverRelayAsync` and Connecting UI path; do not add a second recovery loop. Exclude explicit Leave, Kick, banned identities, and host loss. Avoid parallel retries and stale callback completion by assigning one attempt/generation to the return. Keep a 20-second grace measured from detected disconnection; detection latency is separate and recorded. Stop when admission succeeds, the room no longer exists, the player is banned, or grace expires. Do not display Connected while identity admission is pending.
3. `BootstrapSystem` owns the scene flow and forwards connection state to the existing uGUI. Show a plain status panel with remaining seconds, retry status, and a clear final action. The server continues its phase and deadline during client loss. On verified return, obtain an authoritative role-appropriate snapshot at current server time; replace stale local room state and discard responses from old attempts.
4. `MatchSystem` binds the new NGO client ID to the verified stable service identity. Completed points and accepted submissions stay attached to that identity. It rechecks current phase and deadline before permitting any resumed action. The roster task defines which current-round permissions return. Keep unrevealed answers and identity proof off public snapshots.

Expected changes: `Assets/Game/Session/Core/SessionSystem.cs`, `Assets/Game/Match/Core/MatchSystem.cs` and only necessary connection DTO/handler files, `Assets/Game/Bootstrap/Core/BootstrapSystem.cs`, existing `Assets/Game/UI/Core/` view and `Assets/Game/Scenes/Bootstrap.unity`. Add focused plain C# state data only where it simplifies ownership. Coordinate shared Match/Bootstrap edits sequentially with the other Milestone 6 tasks.

## Acceptance and light validation

- Ordinary late join during Writing and Review reaches verified admission, receives the current permitted view, and follows later transitions. A client never appears playable based only on an NGO connect callback.
- A deliberately disconnected non-host sees the countdown, rejoins with a fresh connection inside 20 seconds, keeps the same scoring identity and points, and catches up to the current server phase/deadline. The host and unaffected peer keep playing; no host-wide pause occurs.
- A late, banned, or unsuccessful return shows a clear outcome and cannot gain an old player's points by choosing the same name. Stale connection callbacks cannot overwrite newer state.
- With two independent Unity MCP Multiplayer Play Mode instances, run one ordinary active-match late join and one client failure/return through visible uGUI. Inspect both views, authoritative phase/score equality, and Console errors. Record exact result and any service/tool blocker. Keep testing light; do not use the user's PC or make a build.

The Relay WSS close reason remains unknown. This task may prove recovery without proving the socket no longer drops. If late admission or a fresh service join remains blocked, record the precise failing boundary and keep the task open rather than substitute a local fake state.

# Relay client disconnect during review

Status: repair in progress. The deterministic active-match late admission fault is the first gate, followed by bounded fresh Relay recovery and two-instance validation. Root WSS close cause remains unknown.

Current request and reproduction: [request 01](request-01.md).
Review correction: [late admission after fresh Relay join](changes-01.md).
Current continuation: [request 02](request-02.md).
Current review correction: [ProtocolTimeout recovery](changes-02.md).
Latest review correction: [Relay ClosedByRemote path](changes-03.md).
Current review correction: [recovery eligibility](changes-04.md).
Console correction: [play-mode reload initialization](changes-05.md).

## Symptom and evidence

The user reports that a multiplayer client disconnects after some time in Review. Milestone 4 MCP runs also saw Player 2 reach `Disconnected` with `TransportShutdown` after joining and saving answers. Its Console reported `Failed to establish connection with the Relay server`, `Relay allocation needs to be recreated`, and UnityTransport shutting the NGO client down. Other attempts timed out in `sessions_relay_ngo` before any review began. See [Milestone 4 validation](../milestone-4-ui-validation/validation.md), especially Runs B, E, and F.

This evidence places the observed failure at the Session/Relay/UnityTransport connection boundary. It does not establish why Relay failed, whether Editor stalls or network conditions contributed, or whether the same failure occurs in a player. Review voting and scoring are not shown to trigger it. The project currently uses Relay WSS and a 1024 packet queue; an earlier [connection repair](../milestone-2-connection-repair/implementation.md) changed DTLS to WSS after a live ProtocolTimeout.

## Objective and scope

Find the first actual connection failure and make the smallest supported change that keeps clients connected through Writing, Review, scoreboard, and final standings. Preserve the existing Sessions/Relay/NGO stack, identity checks, and server authority. Treat the separately observed host `Leaving session...` stall as related only if evidence links its cleanup path to the transport failure. Do not mask a dead connection by extending UI timeouts or by fabricating local match state. Reconnect and host migration remain Milestone 6 unless this investigation explicitly expands scope.

## Investigation and validation

Read `Assets/Game/Session/Core/SessionSystem.cs`, relevant Session/Transport configuration and diagnostics, the prior [connection repair](../milestone-2-connection-repair/implementation.md), and the Milestone 4 validation record before changing code. Capture the first Relay/UTP/NGO failure with monotonic timing and instance identity on host and client; record whether the Editor was paused or recompiling, the active protocol, server/client status, and whether a quiet Review period differs from quiet Writing or Waiting. Distinguish service allocation failure from local transport timeout where logs allow.

Use independent Multiplayer Play Mode instances through Unity MCP for a real host/join/Ready/Start and a Review period longer than the observed failure window. Verify both clients remain Connected and agree on category and scores through final standings, then Leave cleanly. Record exact pass/fail evidence and any unavailable MCP capability. Do not use desktop control or make a player build under the current user preference. If the failure cannot be reproduced or the cause cannot be isolated, report that limit instead of claiming a fix.

## Investigation and validation — 2026-12-13

Player 2's normal Editor log reproduced the failure after successful admission at 110.302 seconds, and another earlier run failed at 134.391 seconds. The first error was Unity Transport RelayLayer's `Failed to establish connection with the Relay server`; its code path means the underlying WSS connection had disconnected after the initial 60-second connection window, so it immediately marked the allocation invalid. NGO then emitted `OnTransportFailure` and `TransportShutdown`. The normal logs did not contain the underlying socket close reason, a service inactivity message, pause, compile, or frame stall for the spontaneous failure. Thus the exact initiating cause remains unknown. The package's RelayLayer drops the underlying disconnection reason; PackageCache was not changed.

A fresh scored room reproduced spontaneous Player 2 failure at 150.045 seconds while unpaused and with a 6.7 ms frame; host stayed Connected and reached FinalStandings with a 25/25 tie. A controlled client-only main-thread stall separately induced a Relay failure with host Connected, establishing one possible failure mechanism, but not proving it caused the spontaneous loss. A shared Editor pause caused service inactivity timeout on both sides; it is a different observed path.

The implementing agent tested an automatic fresh Sessions JoinById after transport failure. Fresh Relay allocation and NGO connection succeeded in the scored run, but authoritative identity challenge never reached the client during active FinalStandings. A later manual rejoin after stale-peer removal and an ordinary Leave/rejoin in empty FinalStandings failed identically. Host received the request and held a challenge; client Match object and handler were spawned, and snapshot arrived, but targeted RPC and named-message probes did not arrive. In Waiting, normal Leave/rejoin passed; a controlled client-only failure's automatic JoinById failed in Sessions before NGO with lobby event subscription error 23000. No supported automatic recovery path passed, so the attempted automatic retry was removed. The final code changes only add WSS/role/editor/frame context to transport failure diagnostics and actionable manual-rejoin guidance.

Two-player runs passed Ready/Start and normal phase progression through Review, RoundScoreboard, and identical empty FinalStandings. Normal Waiting-room Leave/rejoin passed. The failure case's scored final agreement and successful recovery did not pass. Both Unity instances compiled and were idle/stopped with no C# Console errors after the final change. Focused `git diff --check` passed for `SessionSystem.cs`; whole-tree check is affected by pre-existing whitespace in `Bootstrap.unity`. No player build was made.

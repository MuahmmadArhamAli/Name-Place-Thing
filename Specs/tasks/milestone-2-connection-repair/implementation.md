# Milestone 2 connection and lobby repair

Status: repaired and live validated for join, Ready, Start, Leave, and rejoin; package StopAsync warning remains. The later validation record supersedes earlier open two-player checks.

Review correction: [connection lifetime ownership](changes-01.md).
Review correction: [client transport and snapshot failure](changes-02.md).

Follow-up: [clone join crash and startup latency](request-02.md).
Follow-up: [player build join null reference](request-03.md).

## Objective

Repair excessive host/join delay where caused by project code, prevent a joining client from seeing or using host controls, make client Ready and host Start work after a true network connection, and handle the supplied `GameObjectsNetcodeNetworkHandler.StopAsync: Failed to stop session: session was never started` warning where caused by the project's lifecycle. Preserve Milestones 1 and 2 room, identity, kick, and match rules.

## References and scope

Follow the existing [Milestone 2](../milestone-2/implementation.md), [room](../milestone-2-rooms/implementation.md), [lobby](../milestone-2-lobby/implementation.md), and [UI](../milestone-2-ui-validation/implementation.md) specifications, plus supplied delegated implementation workflow and Unity coding conventions. The user's screenshot shows a client room screen with host settings copy and no rendered camera overlay. The pasted stack traces Unity Multiplayer Services cleanup after leaving a session whose network handler reports it never started. These are symptoms, not proof of one cause.

Focus on `Assets/Game/Session/Core/SessionSystem.cs`, `Assets/Game/Bootstrap/Core/BootstrapSystem.cs`, `Assets/Game/Match/Core/MatchSystem.cs`, `Assets/Game/UI/Core/BootstrapUiSystem.cs`, and their existing contracts. Change only files needed for the repair. Preserve user work and Unity `.meta` GUIDs. Do not introduce a second networking stack or bypass server authority. Do not edit package cache.

## Required behavior and approach

Trace actual Sessions/Relay/NGO start and callbacks. Keep the UI in Connecting until NGO is genuinely connected and the local scene Match network object is ready for intents. Distinguish a service membership from an active network connection. A failed, cancelled, or timed-out start must clean up once, show actionable feedback, and leave the entry screen usable. Avoid cleanup that invokes StopAsync for a handler that never started if the installed API permits; otherwise identify it as a package warning and eliminate the project trigger where possible.

Derive local host privileges from authoritative connection/host state, not stale prior-room state. On a client, host editing and Start/Kick controls must be hidden or clearly unavailable; Ready and Leave remain usable. Ensure the client Ready intent reaches Match with its correct sender after admission and synchronizes to the host, allowing Start only when all current players are Ready. Preserve host-only validation on the server.

Measure or instrument meaningful phases of host/join in a bounded way, identify any avoidable project-side serial wait or polling, and remove it without weakening identity verification. Do not claim internet or Unity Editor overhead is fixed without evidence.

## Validation

Review the actual diff; run focused source/compile checks, then if Unity MCP is available run two independent players through host, join, both Ready, Start, Leave, rejoin and inspect each UI and Console. Check the warning on normal Leave and failed join. Record measured timings and distinguish Editor/service latency from code delays. If Unity is unavailable, state exactly what could not be run. `git diff --check` must pass for changed files.

## Assumptions

Existing uncommitted project files are in-scope user work and must remain intact. No service credentials or external configuration changes are authorized by this repair.

## Implementation and review — 2026-12-10

Session connection now has a 45-second bound, stage timing logs, coalesced cleanup, and generation checks. Bootstrap waits for a spawned Match and the local player's authoritative roster admission before rendering Connected; its lobby timeout returns to entry. Match retains an early identity-verification request until network spawn. UI labels client settings read-only, hides Apply from clients, and only enables Ready for an admitted local player. The saved scene and scene builder bind the new settings label. [Correction 01](changes-01.md) was applied and reviewed in source.

Live host checks measured services initialization at 1.06s then 0.43s and Sessions/Relay/NGO at 11.22s then 6.56s. On the repeat, lobby admission completed in the same frame as the Sessions/NGO return. No project polling delay was identified. A normal host Leave returned to entry with zero Console warnings/errors, including no StopAsync warning. The supplied StopAsync stack is from package cleanup of a network handler that never started; no package code was changed, and failure-path warning suppression is not verified.

Final Editor.log recorded successful C# compilation and NGO IL processing. `git diff --check` passed for tracked changes. The project already contains many untracked files, including its game code, so that command does not check all changed files. The second Multiplayer Play Mode instance referenced deleted older temporary scripts in stale compiler input, and editor reload/MCP became unstable. Client join, Ready, Start, rejoin, failed join, and warning-on-failure checks were not completed after this repair. Do not treat those behaviors as live validated until a clean two-player run succeeds.

## Follow-up validation — 2026-12-10

[Request 02](request-02.md) made the settings label safe when a clone loads an older scene binding, explicitly named it in the scene and builder, and started Unity Services/Auth preparation at entry. The clone Render exception no longer occurred. Service wait after preparation was 0.00 seconds. Room-specific Relay/NGO setup still took several seconds and requires a concrete room allocation and join details.

[Correction 02](changes-02.md) followed a live client snapshot and UTP ProtocolTimeout failure under Relay DTLS. Increasing the packet queue alone did not resolve DTLS admission. Supported Relay WSS synchronized Ready and Start. The final WSS/1024-queue run passed actual UI buttons on two independent players: both Ready marks reached the client, the host could Start, and the client showed Ongoing/Round 1. The client stayed connected another 41.78 seconds, left with the host roster updated, then rejoined the Ongoing room and received its current snapshot. Host room setup took 11.47 seconds; client setup took 10.00 seconds and lobby admission 13.55 seconds; rejoin setup took 5.23 seconds and admission 6.56 seconds. Final compile passed, Console errors were zero, and no UI exception, queue overflow, Relay failure, or ProtocolTimeout occurred in the final connected run. Test room and temporary validation helper were removed; players stopped and scene clean.

The package `GameObjectsNetcodeNetworkHandler.StopAsync: Failed to stop session: session was never started` warning still appeared once on normal client Leave despite a successful room and rejoin. Installed package cleanup invokes StopAsync internally after the handler has cleared its session; no supported project-level detach or suppression path was identified. The warning did not prevent entry recovery or rejoin. DTLS failure was established by this environment's A/B result, not proven on every network. The original implementation record above reflects the earlier incomplete run and is superseded for two-player behavior by this section.

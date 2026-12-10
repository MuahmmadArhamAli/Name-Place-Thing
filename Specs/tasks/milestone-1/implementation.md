# Milestone 1: PC multiplayer foundation

Status: complete. The two-player Multiplayer Play Mode flow and post-fix Windows development build passed; the user confirmed standalone mouse/keyboard interaction and 1024×768 layout on 2026-12-10.

## Player-visible result

Run the game in the Unity Editor and a separate Windows build. One player presses **Host** and receives a private join code. The second enters it and presses **Join**. Both see **Waiting** and **2 connected**. The host presses **Start Phase Preview**; both see **Phase Preview** and the same roughly 15-second countdown, then return to **Waiting**. Either can leave. Connection failures and host loss appear on screen with a route back to the entry view. Plain Unity uGUI is sufficient; the reference image guides the later game, not the art scope of this slice.

## Tasks and order

1. [Project and service setup](../milestone-1-setup/implementation.md): compatible packages, Unity Services setup, anonymous sign-in, and reproducible PC build preparation.
2. [Connection and shared phase](../milestone-1-network/implementation.md): private code session, NGO host/client connection, authoritative `Waiting`/`PhasePreview` state and server deadline.
3. [Basic UI and PC validation](../milestone-1-ui-validation/implementation.md): one scene, two uGUI panels, visible statuses, controls, and a two-process test record.

Complete each task's focused checks before the next task depends on it. The final demonstration requires all three tasks integrated and a real two-process run.

## Integration contract

- Task 2 owns `BootstrapSystem.cs`, the root scene component and sole coordinator; task 3 owns `Bootstrap.unity` and its UI component. Task 1 owns packages and service configuration. Task 3 owns the build scene list because it creates the scene. Avoid simultaneous edits to these files.
- `BootstrapSystem` initializes `SessionSystem`, `MatchSystem`, and the UI in an explicit order. The UI sends Host, Join(code), StartPhasePreview, and Leave intents upward through its handler. The root calls Session/Match public methods. Session and Match report state to the root through their own handler interfaces. UI never calls NGO or Unity Services directly.
- The root presents a single small display state: connection status/error, local Host/Player role, join code, connected-player count, phase, and phase deadline. It updates the UI when network state changes. During preview, the UI derives remaining seconds from NGO server time; the server alone sets or expires the deadline. Exact C# method names may be chosen during implementation, but ownership and fields are fixed here.
- The preview starts only when the host has two connected players and the state is `Waiting`. The phase lasts 15 seconds and is a disposable demonstration of synchronization. No Ready state, answer input, or real round is implied.

## Foundation decisions and limits

Use the unified Multiplayer Services Sessions path with anonymous Authentication and Relay if the installed package combination resolves in Unity 6000.0.68f1. Record exact versions and any required dashboard setup during task 1; adjust this plan if the compatibility check fails. Use the existing uGUI package. Do not build public discovery, room settings, host migration, snapshots, or full game rules in this milestone.

Task 2 records where a future versioned match snapshot would be captured. The initial recovery design is to publish a versioned snapshot after each authoritative state change and refresh remaining phase time at least once per second. That aims for at most one second of timer drift after an unexpected host loss; actual state loss depends on delivery and must be measured during milestone 6. No snapshot distribution or lossless recovery claim belongs to this demo. For milestone 1, host loss ends the session and both clients see a useful UI state.

## Milestone review gate

Review the actual Unity compile/build result and a host/join/preview/leave run using two independent processes. Check that both clients agree on phase and connected count, only the host can start the preview, the deadline expires on the server, and failure/disconnection is visible without Console inspection. Record unavailable checks honestly. Review task diffs and Unity convention compliance before marking any implementation complete.

## Implementation review (2026-12-09)

The three tasks produced package setup, a small Session/Match/Bootstrap code path, a wired uGUI scene, and a Windows development build. Unity reported a successful build with zero errors. In Editor Play mode, the Host button displayed the expected missing-cloud-link error and left retry controls enabled. A preview and disconnected display state were injected into the UI and inspected; these were presentation checks only. The network and UI task corrections removed an empty method and incidental asset changes. `git diff --check` passed.

At the initial build, the project had no `cloudProjectId`, so an actual Relay session and two-process phase synchronization could not be tested then. The project has since been linked. The remaining live checks are recorded in the [validation procedure](../milestone-1-ui-validation/validation.md); the Windows build alone does not satisfy that gate.

## Host-error follow-up (2026-12-09)

The Unity Cloud project is now linked. A user-supplied host attempt reported that `MatchSystem` was a pre-instantiated `NetworkObject` without a valid in-scene identity. The scene had `GlobalObjectIdHash: 0` and `m_InScenePlaced: 0`. The scene builder now saves and reloads the scene, invokes NGO validation after the scene has stable IDs, and asserts a valid identity. The saved scene has a nonzero hash and `m_InScenePlaced: 1`. The live host retry is still pending.

Unity Multiplayer Play Mode 1.2.1 was installed for the local two-player test. The current Editor retained stale package assembly import records during version selection, so compilation needs an Editor restart/reimport. No desktop control or player window automation was used for this follow-up. After the owner restarts the Editor, complete the [MPPM host/join/preview/leave checks](../milestone-1-ui-validation/validation.md). Do not mark this milestone complete until those checks pass.

## Two-player verification (2026-12-09)

After the user restarted Unity, compilation passed and the real Host path spawned `MatchSystem` as an in-scene NGO object without the reported error. Multiplayer Play Mode Player 2 connected with a distinct Authentication profile. Both clients showed Waiting/count 2 and then the same server preview deadline. The client could not start the phase; both returned to Waiting at expiry. Participant leave/rejoin, host departure visibility, and invalid-code retry passed through per-instance Unity MCP checks. A temporary Editor-only bridge helper enabled clone inspection and was removed after testing. The post-fix Windows development build succeeded with zero build errors. No desktop automation was used. A redundant package cleanup warning appeared on Leave but did not prevent rejoining; its stack and the remaining standalone UI checks are recorded in the [validation record](../milestone-1-ui-validation/validation.md).

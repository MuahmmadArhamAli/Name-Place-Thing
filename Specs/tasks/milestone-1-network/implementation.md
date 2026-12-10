# Milestone 1 task: connection and shared phase

Status: complete. Two-player Multiplayer Play Mode service validation passed after Unity Cloud linking, including host/join, shared phase, leave/rejoin, host disconnect, and invalid-code retry. This is task 2 of the [milestone 1 plan](../milestone-1/implementation.md).

Review correction: [changes-01.md](changes-01.md) removes the empty recovery hook; future recovery remains a documented boundary only.

## Objective

Make a real host and one client connect from the bootstrap screen, then show the same server-controlled phase and countdown on both PCs. This is a foundation demonstration, not a playable round. The host can start one short **Phase Preview**; it automatically returns to **Waiting** after 15 seconds. The preview button is temporary and will be replaced by the Ready/start rules in milestone 2. No `Debug.Log` output is required to understand the result.

## Scope and references

- Follow the [main multiplayer specification](../multiplayer-game/implementation.md), [Request 12](../multiplayer-game/request-12.md), `C:/Users/muham/.codex/skills/delegated-implementation-workflow/SKILL.md`, and `C:/Users/muham/.codex/skills/unity-coding-conventions/SKILL.md`.
- Task 1 owns package selection, UGS project linking, service configuration, and package/version records. This task uses its confirmed Sessions, Authentication, Relay, NGO, and Unity Transport API choices. Do not add a parallel connection stack.
- Task 3 owns the bootstrap scene and Unity UI. This task supplies callable operations and state events for that UI. Coordinate exact names before implementation if the other spec uses different names.
- No public room list, settings, Ready gate, answers, voting, scoring, late join rules, reconnect, or host migration in this task. A private join code is sufficient for the two-client foundation test. Do not claim an NGO session can migrate its authoritative state merely because Sessions can elect a new session host.

## Minimal behavior and contracts

1. On launch, the UI asks the root bootstrap owner to host or join. The Session system initializes Unity Services once, signs in anonymously, creates a private Relay-backed session for **Host**, or joins by the entered code for **Join**. Return the join code and a clear connection status or error to the root for display. A successful client join reaches the same NGO session as the host. Provide **Leave**, including cleanly stopping the local connection and resetting the displayed state. If the host leaves or the session disconnects, report a user-displayable disconnected state to the remaining client and provide a return-to-entry path.
2. The session connection starts or binds the scene-owned NGO match component. Only its server instance changes phase. Define a small phase contract with `Waiting` and `PhasePreview` and a server deadline; avoid fields for future rules that have no present use. The network component publishes phase, deadline, and connected-player count to both peers.
3. The host UI requests **Start Phase Preview** through the root owner. The server accepts it only from the current host while in `Waiting` and with two connected players. It sets `PhasePreview`, a 15-second deadline in NGO server time, then returns to `Waiting` on deadline. A client request cannot start it. Repeated requests while active have no effect.
4. The root owner is the only bridge between Session, Match, and UI. Children report changes upward through small handler interfaces; the root calls children through public methods. The UI reads a presentation snapshot or receives an update from the root rather than reaching into `NetworkManager.Singleton`, session singletons, or another sibling. The scene's initialization order is explicit in the root's `Awake`/initialization method.
5. UI countdown is computed from the replicated deadline and NGO server time. Do not send a remaining-seconds RPC each frame. Clamp at zero, and show `Waiting` after the server changes phase. Keep server authority over the transition.
6. Reserve a single, explicit place on the match owner for a future versioned recovery snapshot of phase and remaining time. Milestone 1 records the intended cadence and maximum known state-loss window in the milestone review; it does not ship a pretend migration system. For this demo, state exists only on the host, and host loss ends the connection visibly.

## Expected files and ownership

- `Assets/Game/Session/Core/SessionSystem.cs`: the single runtime service initialization path and host/join/leave lifecycle. It reports status, join code, connected count, and errors through `ISessionHandler` under `Session/Interfaces/`.
- `Assets/Game/Match/Core/MatchSystem.cs`: one scene-owned `NetworkBehaviour` for the replicated phase and deadline, server-side preview transition, and request validation. If a separate plain C# clock helper makes transition timing easier to test, keep it in `Match/Core/`; otherwise avoid an extra class.
- `Assets/Game/Match/Core/MatchPhase.cs`: phase enum, one declared type in the file. Add one small state data type only if it actually simplifies the root/UI boundary.
- `Assets/Game/Match/Interfaces/IMatchHandler.cs`: reports changed presentation state to the root. Do not create unused future interfaces.
- `Assets/Game/Bootstrap/Core/BootstrapSystem.cs` and its UI-facing handler contract are owned by this task. One root scene component owns initialization and routes Session ↔ Match ↔ UI. Task 3 owns the UI view code and scene wiring and adds the scene to build settings.
- `Assets/Tests/EditMode/` for any plain timer/phase transition test; task 3 owns the final two-client manual check record.

Follow system-first folders, `NamePlaceThing.<System>` namespaces, one type per file, explicit owner initialization, convention naming, and `.meta` preservation. No extra coordinator or generic event bus is needed.

## Implementation sequence

1. Confirm the task 1 package APIs in the installed editor and agree on the root/UI call and status contract with task 3.
2. Implement Session host/join/leave with private code and status/error callbacks.
3. Implement the scene-owned authoritative phase and deadline, then the root routing and host-only preview command.
4. Connect task 3's UI. Test in two independent processes, not two views of one process.

## Acceptance and validation

- Host sees a usable join code; a separate PC Editor or standalone client enters it and both show **Waiting** and a two-player connection indication.
- Host starts **Phase Preview** once; both see the same phase and countdown (allowing display rounding), and both return to **Waiting** after the server's 15-second deadline.
- Client cannot start the preview; repeated host clicks do not extend it. Leaving resets that client's visible state. Host loss gives the remaining client a visible disconnected state and return path. Failed join displays a readable error and lets the player retry.
- Run a focused EditMode check if transition logic is extracted to plain C#, then a real two-process host/join/preview/leave check. Record Unity/package versions and actual results in the milestone review. A passing compile alone is insufficient.
- Inspect the Unity Console for errors and the UI for status feedback. The UI is the demonstration; console logs are diagnostics only.

## Assumptions and later work

- The preview uses a fixed 15 seconds and two connected players as a deliberately small foundation proof. It is not a match round, and its button/phase will be replaced or repurposed when milestone 2 adds Ready and Start.
- Task 1 must confirm the exact Sessions/Relay integration supported by Unity 6000.0.68f1. If the chosen API differs, adjust the connection adapter, not the server-authoritative match behavior.
- Stable player identity, phase-complete snapshots, host migration, and reconnect are later tasks. The root and match owners should expose a clear point to add them without implementing those features now.

## Implementation record (2026-12-09)

- Implemented the Sessions Relay adapter in `SessionSystem`, scene-owned NGO `MatchSystem`, and `BootstrapSystem` with a small immutable UI presentation contract. `BootstrapView` is the abstract view boundary; task 3 supplies its concrete UI and scene references.
- Verified installed Multiplayer Services 2.5.1 source for `WithRelayNetwork`, `CreateSessionAsync`, `JoinSessionByCodeAsync`, `LeaveAsync`, `RemovedFromSession`, and `SessionHostChanged`. Its default NGO network handler uses the scene NetworkManager and binds Relay automatically. Verified NGO 2.14.0 callback signatures in installed source. No second connection stack was added.
- The preview has server-written NetworkVariables for phase, deadline, and connected count. Only local host code can request it; there is no remotely callable start RPC. Root refreshes the view from synchronized NGO server time during preview. Client disconnect, network stop, removal, and session host changes end this demo visibly.
- Future recovery boundary: capture the authoritative `MatchSystem` phase, deadline, and remaining server time after each transition. No placeholder method or capture implementation is shipped. Future versioned state capture should occur on every authoritative transition, refreshed at least once/second. Intended timer state-loss window is one second plus delivery/detection effects; it is unmeasured, and this milestone distributes no snapshots. Host loss ends the session.
- Focused check: Roslyn compiled all task-owned Bootstrap/Session/Match C# files against installed Unity 6000.0.68f1 NetStandard/UnityEngine and compiled package assemblies, exit 0. Warnings were expected inspector-assigned serialized references and the compiler response-file `/noconfig` notice. This is a source/API compile check, not Unity's NGO IL postprocessing or a multiplayer test.
- Unity MCP `mcpforunity://editor/state` reported `no_unity_session`; the custom-tools resource also reported no active Unity instance. Editor compile/Console and two-process host/join/preview/leave checks were not run by task 2.
- `Application.cloudProjectId` is blank. Host/join now report a visible instruction to link Unity Services. Owner must link the intended UGS project and confirm services before any real Relay test can pass. Do not mark this task complete until the Unity and two-process acceptance checks pass.

### Correction 01 validation and host-departure uncertainty

- Removed the empty recovery method and its calls per [changes-01.md](changes-01.md). Future snapshot cadence remains documentation only.
- Source inspection confirms the receiving non-host has three routes to publish `Disconnected`: NGO local disconnect callback, NGO local client stop, or MPS session removal/host-change notification. `HandleDisconnect` publishes before awaiting service cleanup, so service cleanup cannot delay that status text. `BootstrapSystem` relays this to the UI; leaving returns to entry after cleanup.
- Actual host departure detection still depends on Relay/transport timeout and MPS event delivery. NGO callback signatures and code paths were inspected, but callback order, latency, and successful notification after graceful host departure or abrupt process/network loss were not exercised. Blank UGS project linking and unavailable Editor prevent a real two-process check. This is implemented behavior with service-dependent uncertainty, not a passed disconnection test.
- Correction check: focused Roslyn source/API compile rerun passed (exit 0), with the same four inspector-assigned-reference warnings and response-file notice.

### Integrated check from task 3

The Bootstrap scene compiled with this task's scripts in Unity 6000.0.68f1, and a Windows development build succeeded with zero build errors. The Editor Host button reached the expected visible cloud-link error. This verifies script integration and that the UI presents a service failure; it does not verify a connected NGO session, phase replication, or host departure.

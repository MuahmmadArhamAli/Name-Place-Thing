# Milestone 2 task 3: basic room UI and multiplayer validation

Status: UI implemented and accepted for Milestone 2 on 2026-12-10. Authenticated Kick's normal path passed agent checks; the user confirmed the other remaining behavior and accepted the service-removal failure/retry check as unrun. See [validation.md](validation.md), [milestone Request 01](../milestone-2/request-01.md), and [corrections 01](changes-01.md), [02](changes-02.md), [03](changes-03.md).

## Player-visible result

The existing Bootstrap scene becomes a small usable room flow. A player can host a public or private room, browse and join public rooms, join a private room by code, configure a room as host, mark Ready, see who is Ready, and start only when the server permits it. A kicked player sees a clear message and returns to entry. Public listings show Ongoing and the current round after start. The screen is functional Unity uGUI, without final art or extra menus. All feedback appears in the game UI, not only in `Debug.Log` or the Console.

## Sources and ownership

- Follow [main game specification](../multiplayer-game/implementation.md), [Milestone 1 UI task](../milestone-1-ui-validation/implementation.md), `delegated-implementation-workflow`, and `unity-coding-conventions`.
- Task 1, [rooms](../milestone-2-rooms/implementation.md), owns Unity Services session creation, discovery, public listing, join codes, connection and leave. Task 2, [lobby](../milestone-2-lobby/implementation.md), owns authoritative settings, roster, Ready, kick and Start. This task owns only Unity UI presentation and scene wiring, plus the integrated multiplayer validation record. Do not add another networking path or decide game rules in button handlers.
- Keep `Assets/Game/Bootstrap/Core/BootstrapSystem.cs` as the one scene owner and bridge. It receives Session and Match/Lobby reports through handlers, composes one display snapshot, and calls the view's `Render`. `Assets/Game/UI/Core/BootstrapUiSystem.cs` sends player intents only through the existing `IBootstrapHandler` boundary. Task 2 owns changes to that root, handler, presentation contract, and Match phase; task 1 owns `SessionSystem` and service-facing data. Agree on the exact fields and methods before editing the UI.
- This task owns `Assets/Game/UI/Core/BootstrapUiSystem.cs`, `Assets/Game/Scenes/Bootstrap.unity`, and any scene builder under `Assets/Game/UI/Editor/` needed to wire them. Preserve existing `.meta` GUIDs. Add no empty view controllers, generic event bus, or second Canvas. Do not edit task 1 or 2 owned code to make the UI work; ask the lead to reconcile contracts.

## Minimal screen flow

1. **Entry:** show a required room-name input and 2–20 player cap input for hosting, Host Public and Host Private buttons, a public room list with Refresh, private code input with Join, and a status/error line. An empty public list says so. Listing rows show room name or short identifier, players/cap, and Waiting or Ongoing with round number. Selecting a row joins that room. While a request is running, disable duplicate actions and show progress.
2. **Waiting room:** show public/private status, join code when relevant, player count/cap, names or simple player labels, each Ready state, and the host's settings. The cap is fixed at room creation and displayed read-only here. Host gets simple controls for round count, normal/review/tick-tick timers, tick-tick and edit-after-Done toggles, and category names plus optional description and examples. Start with the six basic categories and allow adding/removing custom categories while retaining at least three. Use plain inputs and a simple scroll area as needed; avoid a complex editor or decorative layout. Show inline validation errors returned by the owner. A settings change clears Ready and the UI reflects the new state.
3. **Actions:** each player can toggle Ready; host can Start when the authoritative gate is open and can Kick another player. Start does not optimistically switch screens. Replace the temporary Phase Preview button and text. Everyone has Leave. The kicked player sees the reason and a return-to-entry path. A normal leave clears old code, roster, settings, and errors before the next room.
4. **Started room:** show Ongoing and current round/phase from the server. No answer, review, scoring, chat, or pretend countdown controls in this milestone. Ongoing/Round 1 is an observation-only phase marker until milestone 3 adds writing and participation. Keep public discovery accessible to an independent client so the live room can be observed and joined according to the task 1/2 contract.

## Implementation sequence

1. Confirm the data and command contract with tasks 1 and 2: room listing summary, connection progress/errors, selected room details, local role, roster/Ready, settings and validation, start eligibility, kick result, and started phase/current round. The root owns any derived presentation flags.
2. Rework the current two-panel uGUI scene into Entry and Room panels, reusing existing controls where possible. Use an explicit serialized reference for every control and the root-led `Initialize` call. Keep the text large enough for a normal desktop Editor Game view and avoid clipped scroll content.
3. Bind controls to handler methods. Render the latest owner snapshot after every network change; never infer authority from a button state. Show busy, empty, invalid input, full room, disconnected, and kicked states in the UI.
4. Use Unity MCP to compile/inspect the Editor and test the integrated flow with Multiplayer Play Mode instances. Record evidence and any unavailable check in `validation.md`. No player build, desktop automation, or use of the user's PC is authorized for this milestone planning request.

## Multiplayer validation gate

Use Unity MCP's available Editor, active-instance, scene, Console and test tools; use the project's Multiplayer Play Mode instances for independent host/client state. If a required UI interaction cannot be driven by the MCP interface, use a temporary Editor-only test hook that invokes the same UI handler path and reads presentation state, then remove it before completion. Do not bypass the root or inject server state for a passing network claim. Do not use a local build, native desktop control, or `Debug.Log` alone as evidence. Record exact instance identities, commands, observed UI/presentation on each instance, and pass/fail in `validation.md`.

- Create public and private rooms. Verify a second instance discovers the public room, joins it, and joins the private room only by code. Refresh must show an empty state when appropriate and readable errors for an invalid code or full room.
- Verify host settings and categories appear identically on a client; edits are host-only, invalid values are rejected visibly, and a changed setting clears Ready.
- With two players, verify one Ready is insufficient to Start; all Ready enables Start; a direct non-host Start attempt is rejected by the server. Verify the phase/start state agrees across instances.
- Verify a live public room remains in the browser and says Ongoing plus current round, without showing a fabricated round number. Verify join/late-join behavior according to tasks 1 and 2. If future writing-specific spectator restrictions cannot yet be exercised, record that boundary explicitly.
- Verify Kick removes the selected non-host from roster and displays a clear result on both sides. Attempt rejoin to the same room with the kicked authenticated identity and verify rejection. Repeat Kick during Ongoing and verify the same roster and rejoin behavior. Verify Leave and disconnect return usable UI states. Test host and participant departure in the waiting room; full host migration is milestone 6.
- Read Unity compile and Console errors after the run. No task is marked complete from source inspection or a single local instance alone.

## Acceptance and limits

The complete Host/Join -> Waiting -> Ready -> Start flow is visible in plain Unity UI on at least two Multiplayer Play Mode instances, with server decisions reflected on both. Public discovery, private code, cap, settings, categories, kick and leave have focused observations. All requested milestone 2 features have visible controls or status, including errors and empty states. Record actual MCP capabilities and results rather than claiming unrun checks. Responsive Android presentation, writing/review/scoring, chat/history, reconnect and host migration remain later milestones.

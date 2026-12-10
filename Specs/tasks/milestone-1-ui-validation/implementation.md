# Milestone 1 task: basic Unity UI and PC validation

Status: complete. Two-player Multiplayer Play Mode host/join/phase/leave and invalid-code checks passed; the post-fix Windows development build succeeded with zero errors. The user confirmed standalone mouse/keyboard interaction and 1024×768 layout on 2026-12-10. See [validation record](validation.md).

## Objective and scope

Make the networking foundation usable as a tiny game flow in the Unity Editor and a Windows PC build. A player can host, copy or read a join code, join from a second instance, see both players in the same waiting phase, and watch a host-triggered phase change appear in both instances. The screen must show connection progress and failures directly. `Debug.Log` may help diagnosis but is never the user-facing result.

This is a functional test screen, not the final reference art. Use standard Unity uGUI controls with a simple, readable layout. Do not add room browsing, settings, Ready, letters, answers, scoring, chat, migration, or Android-specific work; those belong to later milestones. The temporary phase change is a foundation proof, not a shortcut that defines the later game rules.

## Sources and boundaries

- Main game specification: [multiplayer implementation plan](../multiplayer-game/implementation.md) and [simple PC test request](../multiplayer-game/request-12.md).
- Follow the supplied `delegated-implementation-workflow` and `unity-coding-conventions` skills.
- The setup task owns packages and Unity Services configuration. The network task owns `BootstrapSystem.cs`, session join/leave, connected count and phase state, and the server clock. This task owns the visible Unity UI, scene, build scene list, and PC test procedure.
- Existing `Assets/Scenes/SampleScene.unity` is a template only. Prefer a new bootstrap scene under `Assets/Game/Scenes/` so existing assets remain undisturbed.

## Player flow

1. On launch, show a plain title and a **Host** button, a join-code input and **Join** button, plus a status line. Disable buttons while connecting.
2. On successful host creation, show the join code prominently and the waiting view. On successful join, show the same waiting view. Give a clear, visible error with a way to retry if service initialization, hosting, or joining fails.
3. The waiting view shows whether the local player is Host or Player, a connected-player count from session state, the shared phase label, and server-derived remaining time during preview. Avoid a locally invented clock.
4. Host alone sees **Start Phase Preview**. Pressing it sends intent through the network owner; it does not change the displayed phase locally. The server updates the phase and both instances show the result. The client cannot trigger the transition. Preview lasts 15 seconds, then both return to **Waiting**.
5. **Leave** returns to the entry view and clears stale code, roster, phase, and error display. If the host leaves and the session closes in this milestone, the other client gets a visible disconnected state and can return to entry. Host migration remains milestone 6.

## Ownership and interface handoff

- One `NamePlaceThing.UI` scene component owns the screen references and presentation lifecycle. It receives an explicitly initialized session/match-facing interface from the scene owner; no `FindObjectOfType`, singleton reach-through, or direct NGO calls from button handlers.
- UI button callbacks report host, join, advance, and leave intent through that interface. The owner passes immutable display state or explicit update calls back to the UI. UI only formats and renders; session and match code decide what is allowed.
- The networking task exposes: connection state and error text; local role; join code; connected-player count; current phase and server clock/deadline; operations for Host, Join(code), StartPhasePreview, and Leave. The root owns the concrete interface and initializes the view. Do not duplicate authority in the UI task.
- Keep a single canvas and two simple panels (entry and waiting/demo), with status text reused for errors and progress. Avoid extra view controllers, factories, service locators, and placeholder systems.

## Expected files

- `Assets/Game/Scenes/Bootstrap.unity` and its `.meta` file, coordinated with the setup/network tasks.
- A small UI-owned folder such as `Assets/Game/UI/Core/` for one presentation component; add an interface under `Assets/Game/UI/Interfaces/` only if the agreed ownership hierarchy needs it.
- UI hierarchy/assets under `Assets/Game/UI/` only when scene references are insufficient. Use existing uGUI package; avoid adding a UI framework.
- A short test record or checklist in this task folder after implementation, including actual build path, package versions, and pass/fail observations.

## Implementation steps

1. Agree on the session/match display contract with the network task, including connection/error and role changes.
2. Create the bootstrap scene and minimal uGUI entry and waiting panels; wire explicit serialized references and owner-led initialization.
3. Bind button actions to intent handlers, and render only state received from session/match owners. Show busy, invalid-code, disconnected, and retry states.
4. Add the scene to build settings and produce a Windows desktop build when the project can compile. Test with Editor plus independent build or two independent builds; avoid running two clients in one Editor process as the only check.
5. Record exact reproduction steps and observed results. Fix UI defects within this task before marking it complete.

## Acceptance and validation

- A player can complete Host -> join-code -> Join -> waiting -> host phase transition -> Leave using visible controls, without relying on Console logs.
- Both independent instances show **Phase Preview** with the same roughly 15-second countdown and return to **Waiting**; the client cannot advance it. The connected-player display agrees across clients after join and departure.
- Connection progress, invalid code/service failure, and disconnection have readable on-screen states. Buttons cannot issue duplicate connection requests while busy.
- At a typical desktop window size, all controls are legible, focusable with mouse/keyboard, and neither clipped nor overlapping. No final visual polish is required.
- A Windows build and two-client test are recorded as actually run, or clearly marked unavailable with the reason. A Unity compile check alone is insufficient to claim the multiplayer demo passed.

## Open handoff details

The network task must settle the exact phase names, roster display data, clock fields, and session API. The UI should adapt to those contracts without inventing parallel models. A join-code route is assumed for this test slice; if selected Unity Services packages cannot provide it with the chosen setup, the lead should revise the three task specs together before implementation.



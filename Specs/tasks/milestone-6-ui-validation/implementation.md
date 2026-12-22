# Milestone 6: player flow and multiplayer validation

Status: authorized integration review performed; existing basic recovery UI needs no additional correction from this pass. The single three-peer MCP attempt was blocked by transport/service instability before Writing. Task remains open; see [validation](validation.md). [Milestone 6 Request 01](../milestone-6/request-01.md) governs best-effort unexpected host recovery.

## Objective

Make recovery understandable in the existing basic Unity UI and verify the completed Milestone 6 flow through Unity MCP Multiplayer Play Mode. This is the integration task after connection, roster, snapshots, and migration. Follow the [game plan](../multiplayer-game/implementation.md), [Milestone 6 plan](../milestone-6/implementation.md), delegated implementation workflow, and Unity coding conventions.

## Player flow

- A disconnected client sees a 20-second return countdown and a clear outcome. On successful verified return, the view catches up to the current phase and retains the player's identity and points. A failed return offers an actionable way back to room entry.
- During host loss, connected peers see the same host-wait state and paused game countdown. After restoration, they return to the current gameplay screen without duplicate chat/history or stale controls.
- The host can leave voluntarily from the existing UI; peers see the transfer, and the successor resumes play. A kicked player sees removal and cannot rejoin that room.
- Use the existing uGUI screens and controls. Keep status text and a small number of actions; do not add a separate diagnostic screen or rely on Console text as the player-visible result.

## Ownership and files

`Assets/Game/UI/Core/BootstrapUiSystem.cs` presents states and controls; `Assets/Game/Bootstrap/Core/BootstrapSystem.cs` routes intent and state through existing handlers; `Assets/Game/Session/Core/` and `Assets/Game/Match/Core/` remain authoritative in their respective domains. Update the existing Bootstrap scene and its builder only if required for the controls. Preserve GUIDs and use owner-led initialization. No new general event bus.

## Implementation steps

1. Agree on the connection and migration state contract supplied by the preceding tasks.
2. Wire the smallest UI state changes into the current screen flow; clear stale local match state only when the recovery outcome requires it.
3. Run focused source/compile checks and a short multiplayer gameplay pass, recording exact observations in this task folder.

## Acceptance and validation

Use independent Unity MCP Multiplayer Play Mode instances. Exercise host/join/Ready/Start, a client loss and verified return during Writing, host loss during Writing and Review, and voluntary host departure. Use three peers for host migration so the two survivors can compare phase, deadline, roster, and points. Finish one scored round and compare scores; inspect visible UI on each peer and Console errors. Keep testing light: one representative pass per path plus focused follow-up for failures. Do not use desktop control or create a player build. Record any MCP/service limits, especially whether actual crash loss and Android timeout behavior remain unverified. Do not call the task complete from NGO connection alone; admission and authoritative state must agree.

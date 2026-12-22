# Milestone 7: Android usability and network hardening

Status: the three scoped tasks are implemented and lead-reviewed with Editor evidence; Android device and build validation are deferred by the user's no-build instruction. See the [milestone review](review.md). This milestone plan is a scoped update to the [multiplayer game plan](../multiplayer-game/implementation.md): the current request excludes player builds and desktop control.

## Player-visible result

The existing Unity uGUI flow is comfortable to use in portrait orientation: players can reach a room, enter and revise multiline answers, chat, review, see scores, and recover from ordinary empty or failed states through visible controls. Network interruption shows a clear route back to play or room entry. The UI stays deliberately basic and extends the current scene rather than introducing a new screen framework. Console messages are not the demonstration.

## Tasks and order

1. [Portrait layout and touch controls](../milestone-7-portrait-ui/implementation.md): make the existing gameplay panels and primary actions usable at narrow portrait sizes with touch-sized targets, scrolling, and readable text.
2. [Multiline input and player feedback](../milestone-7-input-feedback/implementation.md): handle the mobile keyboard and answer editing reliably; show actionable errors, loading, and empty states in the actual room and match flow.
3. [Network behavior and light multiplayer regression](../milestone-7-network-validation/implementation.md): verify the existing timeout and return behavior through Unity MCP Multiplayer Play Mode, make only evidence-backed small fixes, and run a short cross-client gameplay pass.

Task 1 owns layout and target sizing. Task 2 owns input and feedback. Task 3 owns transport behavior and final multiplayer validation. Coordinate changes to `BootstrapUiSystem`, `BootstrapSystem`, and the Bootstrap scene serially. Keep Session responsible for service/transport state, Match authoritative for rules and phase, and Bootstrap the explicit scene and UI mediator. Reuse the current owner/handler flow and preserve Unity GUIDs. Follow the delegated implementation workflow and Unity coding conventions.

## Validation and limits

Use Unity MCP and its multiplayer tools for a light pass with independent peers. Check visible host/join, Ready/Start, writing with multiline answers, review, score, and one recoverable or clearly failed connection path. Inspect only enough UI state and focused errors to establish the observed behavior. No desktop PC control and no player build. Without an Android build and device run, touch feel, soft keyboard behavior, device safe areas, Android-specific network timeout, and a playable Android build remain unverified. The original Milestone 7 build demo is therefore deferred by the user's current constraint, not marked passed.

Milestone 6's [lead review](../milestone-6/review.md) still has an open end-to-end survivor gameplay check after migration and an SDK checkpoint retry limit. Task 3 should use that as an integration risk and record any observed blocker. It should not expand this milestone into a new migration architecture or claim that a UI pass closes Milestone 6.

## Lead review gate

Before implementation, review the task specs together for coherent flow, minimal script count, explicit ownership, no conflicting scene edits, and clear observed versus unverified validation. After implementation is authorized, inspect each diff and focused evidence against its spec, write correction specs for needed fixes, then review one complete room-to-score flow and the failure/return path. Mark complete only for behavior actually verified.

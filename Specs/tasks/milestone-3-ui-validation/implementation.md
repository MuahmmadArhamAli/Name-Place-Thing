# Milestone 3 task 3: writing UI and multiplayer validation

Status: implementation pass complete; Unity compilation, scene wiring and isolated view smoke checked. Independent multiplayer validation remains unrun because only the main Editor is exposed through Unity MCP; see validation.md.

## Player-visible result

Starting a fully Ready room opens a usable writing screen in the existing Unity uGUI scene. Each participating player sees the server's round number, letter, category names, writing state and countdown, can type newline-separated answers, mark Writing Done, and use the end vote when allowed. A late joiner sees the letter and live round status with a clear "Join next round" message, but no editable answers or voting controls. When writing locks, all clients see a locked state and cannot change drafts. Feedback is in the game UI; Console or `Debug.Log` is diagnostic only.

## Sources and task boundaries

- Follow the [main game plan](../multiplayer-game/implementation.md), [Milestone 2 UI task](../milestone-2-ui-validation/implementation.md), `delegated-implementation-workflow`, and `unity-coding-conventions`.
- [Task 1: round rules](../milestone-3-round-rules/implementation.md) owns authoritative letter, participants, phase, Done/vote decisions, server deadlines, and lock. [Task 2: answers](../milestone-3-answers/implementation.md) owns local draft synchronization, validation, privacy, and accepted locked answers. This task only presents their state, forwards player intent, wires the scene, and records integrated validation. UI button state never decides server rules.
- Keep `Assets/Game/Bootstrap/Core/BootstrapSystem.cs` as the one scene owner/bridge and `BootstrapPresentation` as the UI-facing snapshot. `BootstrapUiSystem` sends intent through `IBootstrapHandler`; Match and Answers return state through their handler hierarchy. Confirm the exact task 1/2 presentation fields and commands before modifying shared Bootstrap contracts. Do not have the UI call Match, Answers, Session, or NGO directly.
- Expected task-owned files: `Assets/Game/UI/Core/BootstrapUiSystem.cs`, `Assets/Game/Scenes/Bootstrap.unity`, and, only if required for scene wiring, `Assets/Game/UI/Editor/BootstrapSceneBuilder.cs`. The owners of task 1/2 update `BootstrapSystem`, `BootstrapPresentation`, `IBootstrapHandler`, and their own system folders. Preserve scene/script `.meta` GUIDs and existing Entry/Waiting flows. Add no second Canvas, generic event bus, decorative screen, or empty controller.

## Minimal UI flow

1. Reuse the existing Entry and Waiting panels. Once the authoritative phase is Writing, show a simple Writing panel: `Round X / Y`, large letter, current mode, time remaining or "Waiting for first Done", category names, one multiline input per category in a scrollable area, and a concise status/error line. Keep category description/examples available as plain helper text if present. A category list or simple vertical stack is sufficient; avoid a custom answer grid.
2. There is no Submit button. Input changes are handed to task 2's draft path, with local text retained while accepted server updates arrive. Preserve line breaks and avoid resetting cursor/focus on each timer or roster update. Show pending/rejected draft feedback without clearing the player's text. The display must not impose an answer-count cap; task 2 may bound each network message.
3. Show Writing Done and its current state. If typing is still pending, flush and await the draft acknowledgement before sending Done; a failed save leaves Done unset with a visible error. When marked Done, inputs are read-only. Offer Unmark only when the server says editing is allowed; if the local Done triggered active tick-tick, keep it unavailable. A failed or stale command visibly restores the authoritative state and shows a short reason.
4. Basic mode shows the server-derived normal countdown. Tick-tick shows the protected normal countdown, then either "Waiting for first Done" with no invented deadline or the active tick-tick countdown. Show the end vote only after normal time and only to a round participant while writing remains open; label its current yes/no state and the authoritative tally/required count. Display timer values from the server clock/deadline, never from a locally started timer.
5. A late joiner gets a read-only waiting view with the current letter, phase/time and public roster/status. Do not create answer inputs for that player's current round or expose other players' drafts. An eligible player's own drafts are local/private; the screen does not render anyone else's writing answers.
6. On server lock, disable editing, Done, and voting immediately. Show "Writing locked — review follows" (or equivalent) with the round and letter. Milestone 4 supplies review/scoring and next-round progression; this task must not fabricate a review screen, score, or next letter. Keep Leave and existing kick/disconnect feedback usable. Empty/error states remain readable.

## Implementation sequence

1. Agree on a small UI contract with tasks 1/2: current round/total, letter, phase, mode/deadlines, server time, participant/spectator flag, categories, local Done/editability, vote state/tally, per-category local draft/acknowledgment/errors, and locked status. Use stable category IDs from Milestone 2. Prefer one presentation snapshot over several UI-specific RPCs.
2. Extend the existing scene and view with serialized references and root-led initialization. Bind text input, Done, vote, and Leave to `IBootstrapHandler`. Render from the latest authoritative snapshot while preserving local input focus and unacknowledged edits.
3. Inspect the resulting UI at the normal Editor Game view. Verify readable text, multiline typing, scrolling, timer changes, participant/spectator controls, lock state, and in-game validation feedback. This is a functional basic layout, not Android polish.
4. Use Unity MCP and the already started Multiplayer Play Mode instances for the integrated network checks below. Record observed states and any unavailable checks in this task's `validation.md`. No local build, native desktop control, or manual use of the user's PC.

## Multiplayer validation gate

Use Unity MCP to inspect and drive the Editor and independent Player 2, Player 3, and Player 4 instances where available. Confirm each instance actually loaded and is independent before counting it. If MCP cannot operate a UI control, a temporary Editor-only probe may invoke the same root/UI intent path and read the real presentation; remove that probe afterward. Do not inject server outcomes, bypass the root, or count Console messages as a gameplay demo. Record instance identity, room settings, actions, observed per-instance presentation/UI, pass/fail, and Console/compile results.

- Start a two-player room through the ordinary Ready/Start flow. Both see the same server-selected letter, round, category set, mode, and deadline. Check late client clock display is consistent with the server deadline.
- Enter multiple newline-separated answers in two categories on Player 2 and a distinct draft on Player 3. Check each local screen keeps its own text, no writing answer appears on the other client's screen or network-visible public snapshot, and edit feedback/invalid first-letter handling appears in UI.
- In basic mode, exercise Done/read-only, allowed or disallowed Unmark according to host setting, automatic time lock, and rejection of an edit or vote after lock. Observe the locked state on both clients.
- In tick-tick mode, verify Done before protected time cannot start tick-tick; at protected-time expiry a still-Done player starts it; with nobody Done, the screen shows indefinite writing until a later Done; the triggering player's Unmark is blocked while other permitted participants may keep editing. Check both clients show the same active deadline and lock.
- Use at least three round participants when available to check the `ceil(0.70 × participants)` vote threshold and changing a vote. Join another instance after start and verify "Join next round," no answer entry/Done/end vote, no private drafts, and no effect on the vote denominator. If Player 4 is unavailable, state which scenario remains unrun instead of implying a pass.
- Inspect the Unity compile state and Console after each representative run. Test actual UI/presentation changes and authoritative rejection, not just code paths or logs. Record any existing service/clone errors separately from new gameplay failures.

## Acceptance and limits

A player can complete a real Start -> Writing -> Done/vote/timer -> Locked flow through basic Unity UI on independent multiplayer instances. Eligible clients agree on letter, round, state, and deadline; each sees only its own drafts; late joiners wait visibly. All actions and errors have an in-game result. Task 3 is complete only after the integrated MCP checks are recorded, with unavailable cases named. Review, scoring, chat, history, reconnect/host migration, Android polish, art, and a player build are outside this task.

## Task 3 integration contract — 2026-12-10

The existing Bootstrap root ticks `View.RenderClock(Match.ServerTime)` each connected frame. The view updates only countdown text through this path; full snapshots preserve existing input instances and avoid assigning unchanged input text. `BootstrapView.RenderClock` is virtual for compatibility with the older diagnostic view. The obsolete room-publication message is replaced by “Writing round started.” The same Canvas receives one Writing scroll panel, with multiline category inputs, category status, Done, vote, retry saves, Leave and public roster. Drafts remain owner-only through the existing presentation. These integration edits were explicitly coordinated with the lead after task 1 released the shared root files.


## Review correction 01 — roster capacity

[changes-01.md](changes-01.md) is applied. Writing roster height uses the displayed player count at runtime (`max(60, player lines × 26)`, plus spectator category helper space). The scene builder and saved scene now use the same 60px minimum rather than a misleading fixed 100px default. This stays within the existing Writing ScrollRect and does not recreate answer inputs on roster changes. Explicit 2/20 player view-only layout checks passed; see validation.md.

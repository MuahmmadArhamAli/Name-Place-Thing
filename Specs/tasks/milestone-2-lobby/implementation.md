# Milestone 2 task 2: authoritative lobby rules

Status: implemented and accepted for Milestone 2 on 2026-12-10; authenticated Kick passed its successful-path live checks under [Request 01](request-01.md). The user confirmed the other remaining behavior and accepted service-failure retry as an unrun exception. Room and UI contracts are integrated. This is the rules task between [room discovery and session lifecycle](../milestone-2-rooms/implementation.md) and [basic UI and multiplayer validation](../milestone-2-ui-validation/implementation.md).

## Player-visible result

In a connected room, all players see the same roster, Ready marks, and match settings. The host can edit settings and categories, then start only when at least two players are present and **every** player, including the host, is Ready. A kicked player is removed and sees a useful message. Starting changes the shared phase to **Ongoing, Round 1** so the public listing can display it. There are no answers or playable round timers yet; those belong to milestone 3.

## Sources and scope

- Follow the [multiplayer game specification](../multiplayer-game/implementation.md), the existing [milestone 1 foundation](../milestone-1/implementation.md), and the supplied `delegated-implementation-workflow` and `unity-coding-conventions` skills.
- Extend the scene-owned `Assets/Game/Match/Core/MatchSystem.cs` and root `Assets/Game/Bootstrap/Core/BootstrapSystem.cs`. Replace the temporary Phase Preview command and phase rather than keeping a second start path. Preserve the existing Session / Match / Bootstrap / UI ownership hierarchy.
- This task owns lobby state and validation. The room task owns Unity Multiplayer Services creation, public list, join/leave, and publication of listing fields. The UI task owns all visible controls and the scene. Coordinate the state and command contract before code changes; do not edit the other tasks' owned files concurrently.
- No writing, letter draw, answers, voting, scoring, chat, recovery, or host migration. Starting Round 1 is a visible phase marker only. A late join during this marker can see the lobby status, but participation rules start in milestone 3. Host loss still follows the foundation's visible disconnect path.

## Settings and categories

The server owns one room settings snapshot. Use the smallest practical plain C# data types for the settings and category entries, with one declared type per file. UI edits are proposals sent through Bootstrap to Match; only the current host can change settings and only while Waiting. The server validates the whole proposed snapshot before replacing it and reports a user-visible reason when rejected. An invalid edit must leave the last accepted settings intact.

| Setting | Initial value | Accepted value |
| --- | --- | --- |
| Maximum players | Chosen at room creation | 2–20; read-only after creation, enforced by Session and Match |
| Rounds | 3 | 1–26 |
| Normal writing time | 60 seconds | 10–600 seconds |
| Review time per category | 30 seconds | 10–300 seconds |
| Tick-tick mode | Off | On or Off |
| Tick-tick countdown | 15 seconds | 5–120 seconds; stored even while mode is Off |
| Edit after Writing Done | Off | On or Off |

The initial categories are Name, Place, Thing, Animal, Food, and Entertainment. The host can add, rename, reorder, and remove categories while Waiting. A match requires at least three categories; allow at most 20 to bound the lobby payload. Names are trimmed, nonempty, unique ignoring case, and at most 40 characters. Optional description and examples text are trimmed and at most 160 characters each. A blank optional field is valid. Validate category count and each field on the server. Category IDs should remain stable across edits so future answer data can refer to them; a simple generated ID in the accepted snapshot suffices. Do not add category ScriptableObjects or a generic configuration framework for this task.

Host setting or category changes clear all Ready marks and publish the new snapshot. A new join clears every Ready mark, and that player starts Not Ready. A departing or kicked player is removed from the active roster. A player can toggle only their own Ready mark while Waiting. The server derives **Can Start** from its roster and settings; never trust a client's displayed button state. On start, freeze the settings snapshot for the match and reject later edits. Capacity is chosen before session creation and is not an editable lobby setting.

## Server authority and integration contract

- `MatchSystem` remains the only scene-owned NGO authority for phase and now owns the roster, Ready flags, accepted settings, and current round. It handles connection and disconnection callbacks, validates each client intent against the sender ID and current phase, and publishes one presentation snapshot through `IMatchHandler` to `BootstrapSystem`. A client cannot set another player's Ready state, edit host settings, kick, or start. A duplicate or stale command cannot restart or reset an ongoing match.
- Prefer compact targeted RPCs for intents and a replicated snapshot/collection or targeted state message for lobby presentation. Avoid per-frame RPCs, a second network manager, and speculative generic messaging. Ensure a newly joined client receives the complete current lobby state.
- `BootstrapSystem` routes UI intent to Match and passes the resulting snapshot to the UI. At room creation, the root passes one validated cap to both Session and Match; it does not update that cap later. It passes Ongoing/current-round changes to `SessionSystem` for room publication. Start must publish Ongoing/Round 1 to the public listing, and report a visible error if publication fails while preserving authoritative match state.
- Kick is a host-only target-player command. `MatchSystem` validates host and target, resolves the target's authenticated service identity, and reports an accepted kick through the root. `BootstrapSystem` passes that identity and visible reason to `SessionSystem`, which removes the player at the service/connection layer and rejects that identity on a later join to the same live room. Match removes the target from the active roster. Never kick the host through this control. Keep the ban for the room's lifetime in host memory; durable bans across host migration belong to milestone 6. Admission must check the ban before adding a player to the active roster, so a simultaneous rejoin cannot briefly appear or reset Ready. If service removal fails, report the error and reconcile the roster with the actual connection instead of claiming a completed kick. Confirm the installed APIs expose stable service identity and removal/admission hooks before implementing; do not use a transient NGO client ID as the ban key.
- Leave and kick must update roster and readiness immediately on the authoritative host, including when the UI is showing Ongoing. Later phase-specific gameplay effects are handled in later milestones. A host leaving still ends this milestone's match visibly; host migration is not implied.

## Expected files and ownership

- `Assets/Game/Match/Core/MatchSystem.cs`, `MatchPhase.cs`, and small settings/category/roster data files under `Match/Core/`.
- `Assets/Game/Match/Interfaces/IMatchHandler.cs` for the upward state contract.
- `Assets/Game/Bootstrap/Core/BootstrapSystem.cs` and its UI presentation contract for routing only.
- Room task owns `Assets/Game/Session/`; UI task owns `Assets/Game/UI/`, `Assets/Game/Scenes/Bootstrap.unity`, and test execution record. Preserve existing Unity `.meta` GUIDs and system-first folders.

## Implementation sequence

1. Agree with room and UI tasks on the snapshot fields, intent methods, creation-time capacity, listing update, and kick removal/admission APIs.
2. Add settings/category validation and the server-owned roster/Ready state. Use focused plain C# tests for validation and start gating where practical.
3. Replace preview with host-only Start, set Ongoing/Round 1, and publish accepted state to the root and room service.
4. Add kick with authenticated-identity rejoin rejection. Wire UI through the root, then run the multiplayer checks below.

## Acceptance and validation

- With two or more connected players, both clients see identical roster, settings, categories, Ready marks, and phase. A new joiner sees the current state immediately. Joining at capacity is rejected with readable UI feedback.
- Host Start is rejected until the roster has at least two and every member is Ready. Settings change or new join clears readiness. Client Start, client settings edit, spoofed Ready, and client kick are rejected by the server; no state changes on either screen.
- Valid host edits appear for all clients; invalid values and fewer than three categories are rejected without changing accepted state. Optional description and examples are displayed consistently. The displayed read-only capacity and actual session admission limit agree.
- Starting changes both clients to Ongoing/Round 1 and the room task's public listing reflects it. A second Start or settings edit cannot alter the frozen match. A host kick removes the selected non-host player, shows the reason, updates the roster, and prevents immediate rejoin to that room. Check kick in both Waiting and Ongoing.
- Validate with Unity Editor multiplayer tools/MCP and two independent Multiplayer Play Mode players. Inspect each player's visible UI and synchronized state, plus Unity Console for errors. Do not require a PC build or desktop control. Record the exact tool checks and results; source compile or simulated UI alone is not a multiplayer pass.

## Open integration checks

Confirm the installed Multiplayer Services 2.5.1 and NGO 2.14.0 APIs for creation-time session capacity, session metadata publication, service identity at join/kick, removal and admission hooks, and complete late-join lobby snapshot delivery before fixing the final transport implementation. If an API cannot support a rule, record the blocker in this spec and bring the narrow design decision back to the milestone review; do not silently weaken the player-visible rule.

## Implementation record — 2026-12-10

Match and Bootstrap implementation is in progress. Added server-validated settings/category snapshots, stable accepted category IDs, roster and per-sender Ready intents, host Start gating, frozen Ongoing/Round 1 state, complete reliable snapshot publication and late-join requests. Bootstrap routes the room task's create/browse/join/leave APIs and retries listing publication without reverting the match. The preview phase and timer were removed.

Kick remains blocked and fails visibly: installed Sessions exposes authenticated member IDs, but its NGO integration does not expose an authenticated binding from those IDs to NGO client IDs. A claimed ID in NGO connection data is insufficient proof. Bootstrap intentionally refuses identity resolution instead of removing/banning a potentially spoofed identity. Consequently authenticated kick, room-lifetime rejoin ban enforcement, and ban admission/race checks are not complete. Connected NGO peers can use the other lobby functions. Session's removal/ban helper is not called until a verified binding exists.

Package source inspection confirms NGO 2.14.0 unified RPC targeting, sender IDs, server-only invocation permissions, and targeted errors. Unity refresh/compilation passed with zero Console errors before a real two-instance MCP Multiplayer Play Mode run. That run observed synchronized settings/categories/Ready, rejected client Start and settings intents, readiness reset on accepted edits, host-only Start to Ongoing/Round 1, public ongoing listing and late-join delivery, participant Leave/rejoin, and visible host loss. Main and clone Console error queries returned zero errors during the connected run. No player build or desktop control was used. Exact evidence and limitations are in the [UI validation record](../milestone-2-ui-validation/validation.md).

Focused pure C# check ran with PowerShell Add-Type against the actual Match DTOs and LobbyRules: PASS for defaults, rounds/capacity/category limits, case-insensitive duplicate category names, optional text length, trimming and retained category IDs, all-ready start gate, and ongoing restart rejection. This does not verify NGO transport or Unity RPC code generation.

Review correction 01: joined-room visibility now reads Session.IsPrivate when connection succeeds; presentation MaximumPlayers comes directly from Session.MaximumPlayers, so the read-only display uses accepted service capacity. Host Match capacity remains the same validated creation input. The two-instance run confirmed Public after public-list join and Private/2 of 2 after private-code join, matching the service capacity.

### Remaining validation limits

The two-instance run actually exercised Kick in Waiting and Ongoing and observed its authenticated-identity error without removal. Kick, target reason delivery, same-identity ban/rejoin rejection, and kick race admission therefore remain failed or unverified acceptance gates. Full-room rejection needs a third independent identity and was not run. Publication-failure retry, abrupt participant transport loss, Android input/layout, mouse/keyboard interaction and simultaneous visual inspection were not run. Combined category rename plus reorder in one Apply may create a new ID; ordinary rename and separate reorder preserve IDs.

The run found stale validation feedback after accepted settings; [UI correction 02](../milestone-2-ui-validation/changes-02.md) added explicit settings acceptance/rejection callbacks and root message-source tracking. Focused source checks passed for acceptance after authoritative publication, targeted validation rejection and retention of unrelated service/kick feedback. Consult the validation record for its post-correction runtime outcome; the initial connected run does not establish that correction's result.

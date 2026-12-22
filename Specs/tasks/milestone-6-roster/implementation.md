# Milestone 6 task 2: departures, bans, and verified return

Status: implemented; source review and focused deterministic checks passed. Lead review and cross-task multiplayer validation remain. See [validation](validation.md). Off-host ban continuity depends on tasks 3 and 4 consuming the server-only ban handoff.

## Player-visible result

When a player leaves, disconnects, or is kicked, the room promptly shows the correct active roster. Their already accepted answers remain in the current round and may still earn points. Their live Done marks, end vote, invalid votes, and Review Done no longer affect the match. A verified player returning during the 20-second grace keeps their identity and points and sees the current phase; a kicked identity cannot rejoin this room. Other players see thresholds and review decisions update without starting the phase over.

## Sources, dependencies, and boundary

Follow [the game rules](../multiplayer-game/implementation.md), [Milestone 5 role snapshots](../milestone-5-role-snapshots/implementation.md), [round rules](../milestone-3-round-rules/implementation.md), [review](../milestone-4-review/implementation.md), [lobby kick](../milestone-2-lobby/implementation.md), and the two supplied skills. Implement after [dependable admission and client return](../milestone-6-connection/implementation.md) has a verified identity path. This task owns the authoritative membership and eligibility policy; it does not implement Relay retries, off-host snapshots, or authority migration.

## Rules and ownership

1. `MatchSystem` remains the only server authority for roster, phase, and current-round membership. `SessionSystem` reports verified service identity and service-level departure/kick outcome through `BootstrapSystem`; do not infer identity from a transient NGO client ID or display name. Its existing disconnect path already removes the roster member and live eligibility; extend that path without duplicating removal. Separate a temporary connection loss from voluntary Leave and Kick. Start the 20-second return grace on detected loss, while the connection task runs the client retry. Do not keep a disconnected peer in live vote or Done denominators.
2. On confirmed departure, remove live Writing Done, end vote, invalid-answer votes, and Review Done exactly once. Recompute the current 70% end threshold, 50% invalid threshold, and all-Done advance at the authoritative point. Preserve accepted draft versions, answer attribution, completed history, points, and old chat. A kick request that fails at the service boundary does not falsely remove a connected player; pending kick rejects new gameplay intents until resolved, as the existing design requires.
3. For a verified return within grace, rebind the connection to the same stable identity and points. If the same round and phase are still open, restore the original round slot; retain accepted drafts and any irreversible Writing Done lock, but start live votes and reversible Done flags cleared. Recheck server phase/time before each action. If that phase closed while the player was away, show the current permitted view and wait for the next round. A return after grace may rejoin as a spectator under normal room admission if not kicked; it cannot reclaim the expired live slot. Never use reconnection to bypass a permanent answer lock or reopen a review category.
4. Record kicked service identities in the recoverable room state so a migrated host enforces the same ban before roster admission. Preserve the existing immediate rejection behavior on a surviving host. A host cannot use the normal kick control against itself. Voluntary host transfer belongs to the migration task.

Expected changes: `Assets/Game/Match/Core/MatchSystem.cs` and relevant roster/round snapshot data, `Assets/Game/Answers/Core/` and `Assets/Game/Review/Core/` only for narrow removal/return handoffs, `Assets/Game/Session/Core/SessionSystem.cs` for service outcome/ban checks, `Assets/Game/Bootstrap/Core/BootstrapSystem.cs` for routing, and existing uGUI roster/status presentation. Preserve Unity `.meta` GUIDs, system-first folders, owner-led initialization, and handler-based communication. Coordinate shared files sequentially.

## Acceptance and light validation

- An active departure during Writing recalculates Done and end-vote state without erasing accepted answers. Review scoring still includes the departed author's answer and can change unique/shared points accordingly.
- An active departure during Review removes that player's live votes and Review Done, recomputes answer decisions and eligible-reviewer completion, and never reopens a locked category.
- A successful verified return keeps points and permitted view; duplicate identity bindings and display-name impersonation are rejected. Removed live flags do not reappear. A kicked identity stays banned before and after host migration.
- Use focused plain C# checks for threshold/removal/retention and one or two Unity MCP multiplayer flows through visible UI: disconnect in Writing or Review, then return; kick and attempted rejoin if the service can support it. Inspect both clients' roster, phase, answers/scores, and Console errors. Record unrun cases precisely. No desktop control or build.

Integration check: the current departure code removes live participation immediately. Preserve a separate grace record for the original slot and round so a verified return can restore it only under the rule above. Confirm this contract with the Answer and Review owners before editing shared code.

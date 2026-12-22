# Roster implementation validation

Implementation continuation reviewed the inherited task-2 diff against the roster, connection and umbrella specifications. No further gameplay-code correction was identified. Task-1 connection changes and unrelated workspace assets were preserved.

## Checks passed

- `dotnet run --project Specs/tasks/milestone-6-roster/checks/RosterChecks.csproj --no-restore`: 26 assertions, covering idempotent participant removal, 70% threshold changes, irreversible and reversible Writing Done return, duplicate identity rejection in round rules, retained accepted answer/version versus discarded partial upload, invalid-vote threshold recomputation, removed Review votes and Done, retained departed-author answers, category closure, and uncertain local draft upload restart without resending Done.
- Existing RoundRules checks: 103 assertions passed. Existing Answers checks: 269 assertions passed. Existing Review checks passed.
- Unity MCP primary editor `Name_Place_Thing@11a46f3c641e454e`: requested script compilation; editor returned idle, not compiling, no pending reload, ready for tools. Error Console returned zero entries.
- Focused `git diff --check` for Answers, Match, Review, Session, Bootstrap and UI passed.

## Source review findings

The authoritative departure path removes live participants once, retains stable answer attribution and accepted versions, and recomputes Writing/Review state. Verified returns require the original identity, round, phase and a nonexpired 20-second slot; Review additionally requires the same open category. Permanent Writing locks are separate from live Done flags and are applied to server edit eligibility and UI. A new round clears grace records.

Kick requests reject intents while pending. Service removal success commits the ban and removes/disconnects the peer; exhaustion of retries releases the pending gate without falsely removing a connected player. Normal host self-kick remains rejected. `CopyKickBans` and `RestoreKickBans` supply server-only recovery integration; there is no off-host snapshot or migration implementation in this task, so survival across host migration is not yet verified.

## Live validation limits

No disconnect/return or kick/rejoin multiplayer gameplay pass completed during this continuation. The primary entered Play. Its initial private-host UI click was rejected before service admission because the room-name input was empty; this was test setup, not a demonstrated admission defect.

The selected MPPM clone `mppm02b68f35@5a1eba323d54e7c6` had a stale compiled assembly: reflection found no `RoundParticipant.IsWritingLocked`. A Play command reported success, but the subsequent query showed Play false. One forced script refresh/compile was requested; it eventually returned `compile_started: true` and `resulting_state: compiling`, without verified completion. Per the lead's scope limit, no further clone troubleshooting was attempted. Therefore clone compilation, synchronized visible roster/phase/score delivery, real kick service outcomes, grace expiry and return during Writing/Review remain unrun for task 2. Task-1's prior live evidence does not verify this new roster implementation.

No desktop control, build, scene edits, or unrelated task implementation was performed. Cross-task validation should retry the two-client flow after the clones have imported current scripts, then verify ban recovery when tasks 3/4 integrate the handoff.

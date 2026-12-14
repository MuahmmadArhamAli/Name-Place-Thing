# Milestone 4: review and scoring

Status: gameplay complete by the user's manual multiplayer sign-off on 2026-12-13. The separate [Relay disconnect](../relay-review-disconnect/implementation.md) remains unresolved. MCP coverage limits remain in [UI validation](../milestone-4-ui-validation/validation.md). [Request 01](request-01.md) records this disposition.

## Player-visible result

After writing locks, the game reveals one category at a time. Eligible players see its answers, vote on other players' answers, and mark Review Done. The server closes each category at its configured deadline or when every eligible reviewer is Done. Players then see the round's points and cumulative scores. The match starts the next writing round with a new letter, or shows final standings after the configured last round. The complete path uses the existing basic Unity UI and real multiplayer state rather than Console output.

## Tasks and order

1. [Category review and voting](../milestone-4-review/implementation.md): server-owned reveal, sender-bound invalid votes, Review Done, timed/early category lock, and immutable category results.
2. [Scoring and progression](../milestone-4-scoring/implementation.md): deterministic best answer selection, points, cumulative totals, round scoreboard, next-round handoff, and final standings.
3. [Basic UI and multiplayer validation](../milestone-4-ui-validation/implementation.md): extend the existing Bootstrap uGUI screen for review, votes, scores and final standings; exercise the actual gameplay path through independent Unity MCP Multiplayer Play Mode instances and record observations.

Agree on the review-to-scoring handoff and Match phase ownership before editing shared files. Implement in this order, avoiding concurrent edits to `MatchSystem`, `BootstrapSystem`, or the Bootstrap scene. The lead reviews every task diff and the integrated milestone against the game rules and coding conventions.

## Integration decisions

- `MatchSystem` remains the sole authoritative phase owner. `BootstrapSystem` remains the scene owner and UI/network bridge. Review and scoring rules can be plain C# systems under their own system-first folders, initialized by their owner. Commands carry intent; the server derives sender, phase, eligibility and deadline. No second networking path or global event bus.
- `BootstrapSystem.CopyLockedAnswers(round)` is the server-only input. Canonical answers stay private until their category is revealed. Reveal only one category; do not leak future category text in a public snapshot or to spectators. Freeze the category's votes and decisions before advancing. Scoring consumes locked review decisions, never client-calculated points.
- Keep original round answer identities even after departure so selected answers can still earn points and affect uniqueness. A departed player has no live invalid vote or Review Done flag. Late joiners may observe revealed categories and scores but cannot vote or affect the current round's Done threshold. Reconnect and host migration remain later milestones.
- Round progression must wait for every category's review decision and score publication. Keep completed-category result summaries visible while later categories are reviewed. Show the round scoreboard for a fixed 15 seconds on the server clock, then automatically start the next round. This is not a new host setting or player control. Change the current `BeginNextRound` gate, which only permits `WritingLocked`, as part of this milestone. After the configured final round, show final standings persistently without drawing a further letter.
- Reuse one Canvas with simple readable controls and visible disabled/error states. Keep the existing lobby, writing, Leave and kick paths. Do not add chat, history, masking, Android polish, desktop automation, or a player build.

## Milestone review gate

Review all three task specs and their diffs for rule fidelity, authority, privacy, identity handling, UI clarity, and Unity conventions. Focused deterministic checks must cover vote threshold and ties, Done/departure behavior, category lock, answer normalization, selection optimality and deterministic ties, cumulative scoring, 20-player adversarial cases, and final-round stop. Use Unity MCP with independent Multiplayer Play Mode instances for a real lobby → writing → review → scoring → next round → final standings path. Check each instance's visible UI and authoritative state, including invalid commands and late joining where available. Record exact actions, observations, errors, and unavailable checks in the UI task's `validation.md`. Source checks or a single-instance synthetic screen cannot substitute for the multiplayer gate.

Milestone 3's recorded four-instance checks establish a usable path, but its remaining checks and limitations must not be silently treated as Milestone 4 passes. Preserve existing user changes and Unity `.meta` GUIDs.

## Implementation and lead review — 2026-12-11

Three separate implementation chats delivered Review, Scoring, and the Unity UI in task order. The lead inspected the actual Match/Bootstrap integration, Review and Scoring sources, public snapshot types, UI diff, and the corrected final Game view. Review's [privacy correction](../milestone-4-review/changes-01.md) removed authenticated identities from public answer snapshots. Scoring's [privacy](../milestone-4-scoring/changes-01.md) and [completed-result](../milestone-4-scoring/changes-02.md) corrections keep identities server-only and retain fixed answer decisions in public completed-category summaries. The UI [layout correction](../milestone-4-ui-validation/changes-01.md) makes final standings readable at the top of the existing scroll view. Existing user changes in package, rendering, and project settings were left alone.

Focused Review and Scoring source-linked checks passed; the scorer compared 250 generated cases against an independent exhaustive oracle and measured 20-player overlap inputs. Unity 6000.0.68f1 compiled the integrated scene and scripts with zero final Console errors. Through Unity MCP, two independent instances completed a two-round empty-answer progression and a one-round scored review with accepted drafts, invalid vote and retraction, and host final score 25–15. A later empty-answer run showed identical persistent final standings on two clients, and the corrected final Game view was inspected. Exact evidence and limits are in [validation.md](../milestone-4-ui-validation/validation.md).

At the end of agent validation, Player 2 disconnected before the scored final comparison, and later Sessions/Relay join timeouts prevented the late-join and Review Done run. The 15-second scoreboard duration, scored final agreement on independent clients, departure effects, stale/self-vote rejection, and several UI stress cases were not verified through MCP. On 2026-12-13 the user reported the remaining Milestone 4 gameplay works in their manual test and accepted it as done. This is user-reported acceptance, not a retroactive MCP pass. The disconnect is tracked separately. No player build or desktop control was used by the agents.

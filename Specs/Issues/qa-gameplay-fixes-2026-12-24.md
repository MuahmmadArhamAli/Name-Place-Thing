# Gameplay rule fixes (2026-12-24)

Branch `claude/fix-gameplay-rules-bdb671`, based on `fix/host-recovery-rejoin` (`a802c0b`). Scope: the writing, review and scoring issues left open by `qa-retest-2026-12-23.md`. Issue IDs refer to `qa-test-report-2026-12-23.md` and the retest's N-series.

## Summary

| Issue | Status | Change |
| --- | --- | --- |
| M3 one bad line loses the category | **Fixed** (rule decision below) | Server keeps the valid lines of the latest version and still reports the bad line. Done stays blocked until it is fixed. |
| N7 trigger's unmark refused silently | **Fixed** | The refusal is correct per spec. The server now says why, and the writing screen explains the disabled Finished button. |
| N8 edit after Done (edit-after-Done off) | **Fixed** (different cause than reported) | The server already refuses edits after Done. The real bug was that unmarking Done didn't cancel a Done still waiting for its saves. |
| N9 edits during the round intro dropped | **Fixed** | Drafts typed during the intro are kept and sent when writing opens. |
| M6 lock → review handoff runs once | **Fixed** | Match retries the handoff every second. The handoff can now be repeated safely, with a fallback if no answer set exists. |
| Low 3 empty category waits full timer | **Fixed** | A category with no answers closes after 3 s. |
| Low 4 single-player match | **Fixed** (rule decision below) | The next round waits on the scoreboard until at least 2 players are present. |
| Low 8 shared answer in another player's capitalisation | **Fixed** | Each award shows the player's own spelling. |
| Low 16 null checks after JsonUtility | **Fixed** | Empty `Round` and `Review` are set back to null after every JsonUtility round-trip. |
| M2 (check only) any characters after the first letter | **Already allowed** | Only the first character is checked. Covered by tests. |

Verification: new standalone harness, 42/42 pass. The full game assembly (all 90 runtime scripts in `Assets/Game`) compiles from this worktree against the project's Unity and NGO assemblies. Older harnesses show no regressions. Details in [Test evidence](#test-evidence). Nothing was run in the Unity editor or MPPM.

## Rule decisions

These two need the user's sign-off; both are easy to change.

1. **M3: invalid lines.** The spec says to reject the update and keep the last accepted version. Now the server stores the **valid lines of the newest version**, returns the line error with that commit, and keeps Done blocked until the player fixes it. Answers are private until lock, so this only matters at lock. If writing locks first, the valid lines count and the invalid ones are dropped. This follows the player's latest text: if they replaced "Vera" with "badline", Vera isn't kept. Lines over 256 characters are treated like any other invalid line.
2. **Low 4: one player left.** Nobody can vote a lone player's answers invalid. Rather than ending the match (request 13 lets players return with their points at any time), the **next round does not start while fewer than 2 players are in the room**. The scoreboard shows "Waiting for another player to start the next round" and continues when someone joins or returns. A round already in progress when the others leave still finishes; the lone player's answers in that round can't be vetoed. Final standings are unaffected.

## Issues

### M3. One bad line discarded the whole category
- **Root cause:** `AnswerParser.TryParse` rejected the whole text on the first bad line. `AnswerSystem.Receive` then kept nothing for that version. `DraftSystem` also stopped sending a draft that failed the local parse, so the server never saw it. If writing locked before the fix, the category scored 0 (QA: Ben's "Victor / badline", Cid's whole Name category).
- **Change:**
  - `AnswerParser.ParseValidLines` returns every valid line and an error naming the first bad line, plus a count of any others ("Line 2 must begin with V. 2 more line(s) also need fixing."). `TryParse` now wraps it and behaves as before.
  - `AnswerSystem.Receive` commits the valid lines and returns the error in the same acknowledgement (`Committed = true`, `Error` set).
  - `DraftSystem` sends drafts that have bad lines. On a commit with an error it marks the version saved but keeps `NeedsCorrection`, so Done stays blocked and nothing is re-sent in a loop. A transport error, such as a rate limit, still waits for Retry as before.
  - Status text: "Line 2 must begin with V. Until you fix it, only lines starting with V count." After lock: "Writing locked with lines to fix. Only lines starting with V were kept." The writing screen already shows this with "Fix this answer before you finish."
- **Evidence:** harness checks `M3 *` (22 checks): parser, server partial commit, lock keeps "Victor", a fix replaces the partial version, the client sends the bad draft without sending Done, no resend loop, the Retry path, and Done goes through once fixed.

### N7. Trigger player's "unmark Done" refused silently
- **Verified:** The spec (`multiplayer-game/implementation.md` §3, request 07) says the tick-tick trigger may not unmark, so refusing is correct. The server already sent an error, but a generic one ("Writing Done cannot be cleared for this participant."). The real UI disables the button and labels it "Finished", with no reason shown. `_matchError` is also cleared on phase changes, which may explain why the live test saw no text.
- **Change:**
  - `RoundRules.SetDone` gives a specific reason: "Your Done started the countdown, so it can't be undone this round." or "Editing after Done is off in this room, so Done can't be undone."
  - `BootstrapUiSystem.RenderWriting` shows the reason under the disabled Finished button while writing is open.
- **Evidence:** `N7 *` checks: the trigger is refused with the countdown reason, other Done players may still unmark, and edit-after-Done off has its own reason. UI text compiles only; it was not seen live.

### N8. Edit after Done with edit-after-Done off
- **Verified:** The server is correct. `RoundRules.CanEdit` requires `!Done`, and `TryGetEditingIdentity` checks it again when each draft arrives (`N8 server refuses edits…` check).
- **Root cause of what QA saw:** `Done(true)` only sets a pending Done in `DraftSystem`, which is sent after the saves are acknowledged. `Done(false)` went straight to the server, where the player wasn't Done yet, so it did nothing, and it didn't cancel the pending Done. The edit then saved normally, and the pending Done was sent afterwards. The player ended Done and locked, against their last intent, with the edit scored. The edit reached the server before Done, so scoring it was correct.
- **Change:** `DraftSystem.CancelDone()`, called by `BootstrapSystem.SetWritingDone(false)`.
- **Evidence:** `N8 *` checks: with Done(true), Done(false), then an edit, Done is never sent and the edit still saves.

### N9. Edits during the 3.5 s round intro dropped
- **Root cause:** The client counted itself as able to edit during the intro (participant not Done), so it sent the draft. The server refused it ("Writing hasn't started yet."). The draft then sat in the Retry state, and nothing re-sent it. The real UI blocks the inputs during the intro, so only scripted input hit this, but the text was lost.
- **Change:** `DraftSystem.SetWritingOpen(bool)`. `BootstrapSystem.Update` passes `ServerTime >= round.WritingStartsAt`. While writing is closed, edits are kept, nothing is sent, and the status is "Saves when writing opens". Saves start once writing opens. The client's NGO `ServerTime` trails the host's, so the client never opens before the server does.
- **Evidence:** `N9 *` checks.

### M6. Lock → review handoff ran once
- **Root cause:** `SynchronizeRound` latches `_notifiedLockedRound` and calls `OnWritingLocked` once. If that returned early (no answer set for the round), or `StartReview` declined, the match stayed in WritingLocked for good. A second call couldn't have helped either: `OnWritingLocked` returned early whenever the round's answers were already stored.
- **Change:**
  - `MatchSystem.AdvanceMatch` calls `RetryWritingLocked` in WritingLocked. It calls `OnWritingLocked` again every second until review opens, the same pattern as `RetryReviewComplete`.
  - `BootstrapSystem.OnWritingLocked` is now safe to repeat: it stores the locked answers once, then always calls `StartReview`, which ignores repeats.
  - If no answer set exists for the round, it logs a warning, retries for 5 s, then opens review with no answers so the match can continue.
  - The retry also covers a new host that resumes a checkpoint in WritingLocked.
- **Evidence:** Compiles in the full game assembly. `MatchSystem` and `BootstrapSystem` are NGO components and can't run outside Unity, so the behaviour is **not tested**. Live retest: lock a round and confirm review opens. The retry path is hard to trigger live.

### Low 3. Empty category waited the full review timer
- **Change:** `ReviewSystem.OpenNext` sets the deadline to `min(reviewSeconds, 3)` when the category has no answers (`EMPTY_CATEGORY_SECONDS`). "Nobody answered this one." shows briefly, then review moves on.
- **Evidence:** `Low 3 *` checks: a category with answers keeps 60 s, an empty one closes after 3 s, and a review time under 3 s is kept.

### Low 4. Single-player match
- **Change:** `MatchSystem.BeginNextRound` returns false while there are fewer than `MINIMUM_ROUND_PLAYERS` (2) admitted players, so `AdvanceMatch` keeps trying each frame. `BootstrapUiSystem` shows "Waiting for another player to start the next round" on the scoreboard once the countdown ends. See rule decision 2.
- **Evidence:** Compiles in the full game assembly. **Not tested**; needs a live check (two players, one leaves at the scoreboard, then rejoins).

### Low 8. Shared answer shown in another player's capitalisation
- **Root cause:** `ScoringSystem` matched words case-insensitively, then reported every award with one canonical spelling (the ordinal-smallest across all players).
- **Change:** Each player's choice set maps the word to that player's own spelling. If one player wrote several case variants, their ordinal-smallest is used, so input order never changes the result. Matching, points and the optimiser are unchanged.
- **Evidence:** `Low 8 *` checks. The scoring-fix session's brute-force harness (`side-session-notes/.../scoring-harness`) was rerun against this code. Its exact-spelling expectations were updated to the new rule: each award must equal one of the player's own answers exactly, and the full award vector must match case-insensitively. Result: **ALL PASSED** (20,404 award vectors compared, deterministic under shuffled input, optimal totals). The first run without the ordinal tie-break caught order-dependent spellings; that is fixed.

### Low 16. Null checks on Review and Round never fired
- **Root cause:** JsonUtility serializes a null `[Serializable]` field as a default object. After `PublishState`, `SendPublicSnapshot`, `ReceiveSnapshotRpc` and the recovery export, `Round` and `Review` were never null.
- **Change:** `LobbySnapshot.ClearEmptySections()` sets `Round` to null when `Number == 0` and `Review` to null when `CategoryId` is empty. It is called after each `JsonUtility.FromJson<LobbySnapshot>` and after reading the recovery checkpoint.
- **Evidence:** `Low 16 *` checks, using the default-object shape directly because JsonUtility isn't available outside Unity. All existing readers already use `?.` or null checks, and the full assembly compiles.

### M2 (out of scope, checked)
`AnswerParser` checks only the first character against the round letter. `V123 €!?` and `vé😀` are accepted; `1Victor` is refused (`M2 *` checks). `Trim()` still removes tabs and non-breaking spaces, as before; that wasn't changed.

## Test evidence

All of this ran without the Unity editor.

1. **New harness:** `Specs/tasks/gameplay-fixes-2026-12-24/checks`. It compiles the real Answers, RoundRules, Review, Scoring and LobbySnapshot sources.
   `dotnet run --project Specs/tasks/gameplay-fixes-2026-12-24/checks/GameplayFixesChecks.csproj` → **42 passed, 0 failed.**
   It references Newtonsoft from the main checkout's `Library/PackageCache`, like the earlier harnesses.
2. **Full compile:** a scratch copy of Unity's generated `Assembly-CSharp.csproj` pointed at this worktree's `Assets/Game`, plus the Newtonsoft and DOTween references the generated file lacked. Result: **Build succeeded**, 0 errors. All 90 runtime scripts are included, and none is missing from the project. This covers the `MatchSystem`, `BootstrapSystem` and `BootstrapUiSystem` changes.
3. **Regressions:** the milestone-3 answers, milestone-3 round rules and milestone-4 review harnesses were run with failures logged instead of thrown, against both the base commit and this branch.
   - Each failure set is **identical** before and after: answers 2, round rules 50, review 1.
   - All are pre-existing stale expectations: the round intro delay and profile metadata postdate those harnesses.
   - The answers harness reports 269 assertions run.
4. **Scoring brute force:** see Low 8.

## Merge notes

- `MatchSystem.cs` is also edited by the network session. My hunks are small and separate:
  - `ClearEmptySections()` calls in `PublishState`, `SendPublicSnapshot`, `ReceiveSnapshotRpc`, `ExportRecovery` and `ImportRecovery`;
  - the `_nextWritingLockedRetry` field and its resets;
  - `RetryWritingLocked`;
  - the 2-player check in `BeginNextRound`.

  The recovery hunks are one line each.
- `BootstrapSystem.cs`: `SetWritingDone`, `Update` (writing-open gate) and `OnWritingLocked`.
- `DraftAcknowledgement` now means "committed with a warning" when both `Committed` and `Error` are set. The fields are unchanged, so no wire-format change.

## Still open

- Live retest needed for M6 (normal lock → review), Low 4 (pause and resume at the scoreboard), N7 (the message under the Finished button), N9 (scripted edit during the intro), and M3 end to end (lock with a bad line, check the score and history).
- The user should confirm the two rule decisions above.
- The old milestone harnesses (`milestone-3-*`, `milestone-4-*`, `high-issues-2026-12-23`) are stale and some no longer compile. They should be refreshed or retired; this branch doesn't change them.

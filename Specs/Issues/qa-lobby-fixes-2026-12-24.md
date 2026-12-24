# QA lobby and moderation fixes, 2026-12-24

Branch: `claude/fix-lobby-moderation-bf1fbc`, cut from `fix/host-recovery-rejoin`.
Scope: the lobby, room list, kick, profile, chat filter and text issues from [the QA report](qa-test-report-2026-12-23.md), with status from [the retest](qa-retest-2026-12-23.md) and rules from [request 13](../tasks/multiplayer-game/request-13.md).

## Summary

| Issue | Status |
| --- | --- |
| M21 Ready cleared on join | Fixed |
| M7 room list stuck on "Round 1" | Fixed |
| Low 1 swear filter misses inflections | Fixed |
| Low 2 name not applied on first join | Fixed. The cause is inferred from code; it was not reproduced live. |
| Low 5 rich-text tags in category text | Fixed. Answers, chat and names were already safe. |
| Low 7 waiting overlay over the main menu | Fixed. Needs a live check. |
| Low 9 can't kick a player in their reconnect window | Fixed |
| Low 10 pending kick side effects | Fixed |
| Low 15 profile changes not rate-limited | Fixed. Renaming during review is still allowed. |

None of the issues had already been fixed: each was confirmed in code before it was changed.

## How this was verified

The Unity editor and the MPPM players were not used. They belong to the network session.

1. **Type check of all game code.** Every runtime file under `Assets/Game` (not the `Editor` folders) was compiled with `dotnet build` against the real references: the Unity 6000.0.68f1 managed DLLs, the package assemblies in the main checkout's `Library/ScriptAssemblies`, Newtonsoft and DOTween. These are the references listed in `Assembly-CSharp.csproj`. **Result: build succeeded, 0 errors.**
   - This catches API and signature errors in `MatchSystem`, `BootstrapSystem`, `SessionSystem` and `BootstrapUiSystem`.
   - It does not run NGO's RPC code generation. The new RPC `KickAwayRpc(string, RpcParams)` follows the same pattern as the existing RPCs.
   - The project file lives in the session scratchpad and is not committed. It can be regenerated from `Assembly-CSharp.csproj`.
2. **Rule harness:** [`lobby-fixes-harness/`](lobby-fixes-harness/Program.cs). To run it: `cd Specs/Issues/lobby-fixes-harness && dotnet run`.
   - It compiles the plain C# rule classes straight from `Assets/Game`: Match without `MatchSystem`, Review, Scoring, History types, `RecoveryJson`, `RoomListingStatus` and `RoomStatusPublication`.
   - **Result: 83 passed, 0 failed.**
3. **Independent review.** A separate reviewer read the diff; its findings are recorded under "Review" below.

`MatchSystem`, `BootstrapSystem` and the UI are NGO and MonoBehaviour code, so they cannot run outside Unity. For those, the evidence is the type check, a code review, and harness tests of the plain rule systems they call (`RoundRules`, `ReviewSystem`, `LobbyRules`). The live retest should cover them using the checks listed under each issue.

## Issues

### M21: Ready is cleared for every player whenever anyone joins or reconnects
- **Root cause:**
  - `MatchSystem.AddPlayer` called `ClearReady()` on every admission.
  - `UpdateSettingsRpc` cleared Ready on every save, even when nothing had changed.
- **Decision (per spec):** Ready means "I accept these settings and I'm here." The spec only requires that everyone is Ready before Start (implementation.md, rule 1).
  - A joining or reconnecting player adds a row that is **not Ready**. That already holds Start until they tap Ready, so clearing everyone else's Ready protects nothing.
  - A reconnecting player's own Ready resets, because they come back as a new row. Everyone else keeps theirs.
  - Saving settings clears Ready **only if the accepted settings differ** from the current ones.
- **Changes:**
  - Removed `ClearReady()` from `AddPlayer`.
  - Added `LobbyRules.HaveSameSettings`. It compares every setting and each category's id, name, description and examples. `UpdateSettingsRpc` clears Ready only when this returns false.
  - Changed the host's settings hint to: "If anything changed, everyone taps Ready again."
- **Evidence:** 6 harness checks. Re-saving unchanged settings keeps Ready, and so does whitespace that the validator trims away. Changing the round count, renaming a category, toggling masking or adding a category clears it.
- **Live check:** Ava and Ben tap Ready, Cid joins. Ava and Ben stay Ready. The host saves without changes: everyone stays Ready. The host changes the round count: everyone is un-readied.

### M7: The public room list shows "Round 1" for the whole match
- **Root cause:** `BootstrapSystem.PublishOngoing` ran only while `!_publishedOngoing`, so it published once, at round 1. Nothing published a later round or the end of the match.
- **Changes:**
  - Added `RoomStatusPublication.TryDescribe(phase, round)`:
    - Waiting: publishes nothing. The room is created as Waiting and never returns there.
    - Any in-match phase: `Ongoing` with the current round.
    - FinalStandings: `Finished`.
  - `BootstrapSystem.PublishRoomStatus` replaces `PublishOngoing`:
    - It stores the last published key and republishes whenever the key changes.
    - It re-checks after each request, in case the match moved on while the request was in flight.
    - On failure it keeps the existing Try Again button for that status. The next status (the next round, or Finished) is still tried automatically, so one failed request can't leave the room stuck on an old round.
  - Added `RoomListingStatus` (Waiting, Ongoing, Finished). `SessionSystem.PublishRoomStatusAsync` takes it.
  - The room list reads `Finished` into the new `RoomSummary.IsFinished`. A finished room is shown as **"Finished"** and is **not joinable**.
- **Evidence:** 3 harness checks. One runs a 3-round phase timeline and gets exactly `Ongoing:1, Ongoing:2, Ongoing:3, Finished:0`.
- **Live check:**
  - Another client refreshes the public list during round 2: it shows "Round 2".
  - After final standings it shows "Finished" and the row can't be tapped.
  - The host publishes once per round, which stays well inside the Lobby update rate limit.

### Low 1: The swear filter misses plurals and suffixes
- **Root cause:** `VulgarWordMask` matched only the bare stems and required a word boundary on both sides. So "fucked" and "shits" never matched, because the letters after the stem failed the boundary check.
- **Changes:** The regex now allows each stem with its common inflections and compounds, and the match must still be a whole word:
  - Suffixes: -s, -ed, -er(s), -ing, -in, -ty, -head, and others.
  - Prefixes: mother-, bull-, horse-, dog-, chicken-.
  - New words: asshat, asswipe.
  - ASCII lookarounds let an optional suffix backtrack. The existing Unicode and surrogate-aware boundary check still runs after each match.
- **False positives:** these harmless words stay unmasked: shitake, Shiite(s), class, passage, assess, bass, Scunthorpe, cocktail, pushit, unfucked, Assholeish, Dickens, Sussex, Hitchcock. "shité" also stays, because of the accented letter.
- **Uniqueness and first letter:** masking stays a display projection.
  - `LobbyDisplayProjection.ApplyMask` runs only on the detached public copy in `PublishState` and `SendPublicSnapshot`, and on chat and history projections.
  - Answer parsing, review and scoring read the canonical text.
  - A harness check shows "Shits" and "Shitty" both display as `****`, while their canonical text stays distinct and keeps the first letter S.
- **Evidence:** 51 harness checks.
- **Not covered:** obfuscations such as "sh1t" or "f*ck", and the wider dictionary. These are product choices; implementation.md lists the dictionary as an implementation choice to tune.

### Low 2: Display name not applied on first join
- **Root cause (from code; not reproduced):**
  - The client sent its profile only after it saw itself admitted (`CompleteLobbyConnection`), so the first published roster row always said "Player". This explains the roughly 1 s of "Player" seen in the retest.
  - The longer case, where Cid stayed "Player" until he reconnected, matches a second gap. A profile that reached the server before the sender was fully admitted was held in `_pendingProfiles`. It was retried only on admission, on a failed kick or on recovery. If it missed those points, nothing applied it.
- **Changes:**
  - `BootstrapSystem` now marks the profile pending on `Admitting` and sends it while Admitting. `Update` calls `SubmitPendingProfile` before the Connected-only gate.
  - The server already holds a profile from a not-yet-admitted connection and applies it inside `AddPlayer`. So the first roster snapshot now carries the saved name.
  - The post-admission send still happens. It is a no-op when nothing changed.
  - `MatchSystem.Update` now retries held profiles every 0.25 s (`ApplyHeldProfiles`, shared with Low 15), so a held profile can no longer be stranded.
- **Live check:** a player with a saved profile joins. Every other client's roster shows their name from the first frame, with no "Player" flash.

### Low 5: Category names keep raw rich-text tags
- **Root cause:** `LobbyRules.TryValidate` only trimmed category text. The UI already escapes `<` in the two rich-text labels that show category text (the answer card caption and the review header). So the tags weren't interpreted, but they showed up as `‹b›Colour‹/b›`.
- **Changes:** `LobbyRules.StripMarkup` runs on the category name, description and examples during validation:
  - Whole tags (`<…>`) are removed.
  - Any stray `<` or `>`, line break or control character is dropped.
  - The text is trimmed.
  - A name that is empty after stripping is rejected. A stripped name that duplicates another category is rejected.
- **Injection audit of the other text:**
  - **Labels:** all 129 TMP labels in `Bootstrap.unity` have `m_isRichText: 0`. This was checked by parsing the scene. Rows are instantiated from those templates, so answers, chat bodies and authors, roster names, standings, history and review rows render as literal text.
  - **Code that turns rich text on:** only the answer card caption and `ReviewDetails` do, and both escape `<`.
  - **Player names:** these already drop `<` and `>` (`PlayerProfileRules`). Avatar faces render with rich text off (`AvatarView`).
  - **Answers:** these are deliberately left unchanged. Request 13 allows any characters after the first letter, and they are displayed safely.
  - **Chat:** also left unchanged; it is displayed safely.
- **Evidence:** 13 harness checks (bold, colour, size and nested tags, noparse, stray brackets, settings round trip, tag-only names, tagged duplicates).

### Low 7: The "Waiting for the host" overlay sits on top of the main menu
- **Root cause:** `BootstrapUiSystem.Render` treated every status other than `Connected` as "not in a room":
  - It showed `EntryPanel` and hid the game panels.
  - Because `_wasConnected` was true, it also ran the leave-room cleanup (`ReturnToMainMenu`, clearing rows and chat).
  - So during Reconnecting, WaitingForHost, TransferringHost and re-Admitting, the loading overlay appeared over the main menu.
- **Change:**
  - When the player was in a room and the status is one of those four recovery statuses, `Render` now calls `RenderHeldRoom` and returns.
  - `RenderHeldRoom` shows the loading overlay with its countdown, which blocks input as before. It hides the status banner and disables Leave.
  - It changes no panels and re-renders nothing from the recovering presentation, whose lobby may be empty. So the last game screen (writing, review, results or waiting room) stays visible under the overlay.
  - The clock is frozen, because Bootstrap only ticks it while Connected.
  - **Back to Connected:** `ResumeHeldRoom` clears the client-ID-keyed row caches (roster, answers, review, settings). Client IDs can change across a host migration, so the screen rebuilds from the new snapshot.
  - **Disconnected, Error or Entry:** the normal leave path runs as before and returns to the main menu.
- **Live check:**
  1. During writing, stop the host. Every client still shows the writing screen (letter, answers, roster) dimmed under "Waiting for the host… Ns", not the main menu.
  2. Repeat during review and on the round scoreboard.
  3. After recovery, the game screen updates in place and the roster has no duplicate rows.
  4. If recovery fails, clients return to the main menu with the error.
  5. A client-only reconnect (Reconnecting) also stays on the game screen.

### Low 9: The host can't kick a player who is inside their reconnect window
- **Root cause:**
  - On a drop, `RemovePlayer` removes the player from the roster immediately.
  - `KickRpc` needs the player in the roster, and the UI only lists roster rows.
  - So the host had nothing to tap while the player could still come back. Request 13 lets a returning player back in at any time while they're still a room member.
- **Changes:**
  - **Away list.** `MatchSystem` keeps `_awayPlayers` for players who dropped. It is filled in `OnClientDisconnected`, so voluntary leaves and kicks are not included, because those remove the player first.
    - An entry is removed when the player is re-admitted, kicked, or no longer a Lobby member. Membership is checked every 2 s through the new `IMatchHandler.IsRoomMember`.
    - The list is published as `LobbySnapshot.AwayPlayers`. Rows carry player key, name and avatar, never the service identity, and names are masked.
  - **Roster UI.** The roster shows away players as "Reconnecting…" rows. For the host they say "Reconnecting… · Tap to remove", and tapping calls `KickAway(playerKey)` → `KickAwayRpc` (host only, any phase).
  - **Bootstrap (`OnAwayKickRequested`):**
    - If the player is still a Lobby member, it removes them through `Session.RemovePlayerAsync`, which commits the ban, with the same automatic retry as a normal kick.
    - If they have already left the Lobby, there is nothing to remove, so the new `Session.BanIdentity` bans them directly. The ban goes into the same ban set that the recovery checkpoint already exports.
    - `MatchSystem.CompleteAwayKick` then drops the away row and their return slot.
  - **Racing return.** While the away kick is pending, `AddPlayer` refuses that identity, and the session already refuses verification during a pending removal. A player whose return wins the race is no longer away, so the request is rejected with "That player is no longer away."
- **Live check:**
  1. Cid drops (kill the client) in the waiting room. The host sees "Cid · Reconnecting… · Tap to remove" and taps it.
  2. Cid's rejoin is refused with "The host removed you from this room."
  3. Repeat with a drop during writing.
  4. If Cid returns before the tap, he is back in the roster and the away row is gone.

### Low 10: A pending kick has side effects
- **Root causes:**
  1. `SetReadyRpc` refused Ready for **everyone** while any kick was pending (`_pendingKicks.Count > 0`), with the message "Ready is only available in the waiting lobby."
  2. During the pending window, the target's Writing Done, end vote, invalid votes and Review Done stayed counted but frozen. A decision could close using them, for example "all Done" locking a category.
  3. `BeginNextRound` builds its roster from authenticated participants, which leaves out a pending-kick target. If the kick then failed, the target sat out the round.
  4. Start was refused with the generic "everyone must be Ready" message.
- **Changes:**
  1. Ready now blocks only the target. `TryGetAdmittedIdentity` already refuses them.
  2. **Suspension during the kick.** `SuspendForKick` removes the target from round and review participation as soon as the kick is requested: their live Done flag and votes stop counting and decisions are recomputed. This matches implementation.md rule 6 for departing players.
     - Their saved answers stay, as for any departure.
     - If the service removal fails, `ResumeAfterFailedKick` restores their seat (`RoundRules.RestoreParticipant` or `ReviewSystem.RestoreParticipant`). **Updated 2026-12-24 (decision after the retest, R7):** the kick didn't happen, so the target is unaffected: a writing seat comes back with its own Writing Done and writing lock (the suspension reuses `RoundReturnSlot`, which carries them since the network fix M1). End votes and invalid votes are not given back.
     - If the round or category has moved on, they can't be restored mid-category, which is the same limit as a reconnect. They rejoin at the next round or category they can enter.
  3. `BeginNextRound` waits while a kick is pending. `AdvanceMatch` retries it every frame, and the pending window is about 1–3 s.
  4. Start says: "A player is still being removed. Try again in a moment."
- **Evidence:** 10 harness checks on the primitives:
  - The target's end vote stops counting, the vote threshold is recomputed for the remaining players, and the seat comes back after a failed kick without the old vote.
  - The target's invalid vote stops rejecting an answer, their own answer stays in review, and they can review again after a failed kick, with eligible others back to 2.
- **Known edge:** suspending the only reviewer who hasn't marked Done completes "all Done", which locks the category. That is the intended behaviour for a departure.

### Low 15: Profile changes have no rate limit and each one broadcasts a full snapshot
- **Root cause:** every `SubmitProfileRpc` that changed anything applied the change immediately and called `PublishState()`, which sends a full snapshot to everyone.
- **Changes:**
  - The server applies at most **one profile change per player (by identity) every 3 s**. The limit holds across reconnects.
  - Later submissions are not rejected. Each one overwrites the player's single pending entry, so a flood of RPCs costs one dictionary write each and the latest wins.
  - `ApplyHeldProfiles` runs every 0.25 s and applies every change that has come due, with **one** `PublishState` for all of them.
  - The first profile at admission and profiles applied on recovery are not throttled, so a joining player's name is never late.
  - Worst case is one snapshot per player per 3 s. For 20 players that is under 7 snapshots per second, and it only happens if everyone is renaming nonstop.
- **Still open:**
  - The snapshot is still a full snapshot, not a delta. A delta protocol was out of scope.
  - Renaming during review is still allowed. The spec doesn't forbid it, and existing rows update their author names. If renames should be locked during a match, that is a product decision; they could be held until the match ends.

## Review
An independent reviewer, which had not written the code, read the diff. It found no wrong admission or ban, no publish loop, no RPC permission problem and no stuck held screen.

**Fixed after review:**
- **A kick target who drops while the kick is pending.** Before the fix, they lost the round seat that the suspension took and got no away row. Now:
  - The suspension becomes a normal return slot.
  - If the kick then fails, the player is listed as away, so the host can try again.
- **One failed room-status publish.** Before the fix, it latched the failure and blocked every later round and "Finished". Now only the failed status waits for Try Again; later statuses publish automatically.

**Accepted or noted, not changed:**
- **"A player is still being removed" isn't visible during a pending kick.** The Start button is already disabled, because `CanStart` is false, so the server-side message can't be reached from the UI. The waiting text then says "Waiting for everyone to tap Ready."
- **A failed kick restores the seat with the target's Writing Done and writing lock, but not their votes** (updated 2026-12-24, R7: the kick didn't happen, so the target keeps Done and the lock). If the suspension met the end-vote threshold or completed "all Done", the lock stands. This is the same as any departure.
- **Players who drop during a paused host transfer that is then cancelled get no away row.**
- **A host migration during a pending kick loses the suspension**, because it isn't in the recovery export. This joins Low 11, which belongs to the network session.

## Out of scope, and notes for the other sessions
- **Low 11: pending kicks are lost on host migration.** This belongs to the network session. Two related notes:
  - The away list (`_awayPlayers`) and pending away kicks are not in the recovery checkpoint either. After a migration, a dropped player is not listed as away until they drop again.
  - Kick **bans**, including those from `BanIdentity`, are exported as before.
- **Merge touchpoints with the network/reconnect session.** These files may conflict:
  - `MatchSystem.cs`: `AddPlayer`, `OnClientDisconnected`, `RemovePlayer`, `ImportRecovery` (`AwayPlayers` is reset there), `BeginNextRound`, `CompleteKick`.
  - `BootstrapSystem.cs`: `OnSessionChanged` Admitting branch, `Update`.
  - `SessionSystem.cs`: `PublishRoomStatusAsync` and the room query.
- **Former-host identity.** `KickAwayRpc` uses `ServiceIdentity()` to strip the `:after-host` suffix before calling the session. If the network session removes that suffix (request 13: former hosts get their identity back), `ServiceIdentity` becomes the identity function and this still works.
- **No in-match kick UI.** The roster with the kick rows is shown only in the waiting room, but implementation.md says "the host can kick a player at any time". The server accepts kicks in any phase. Adding a kick entry point to the in-match screens is a separate UI task.
- **No EditMode tests.** The project has no test assemblies, and game code lives in `Assembly-CSharp`, which an asmdef test assembly cannot reference. That is why the checks are a standalone `dotnet` harness.

# QA: request 16 group A (host passing, kick, alarm), 2026-12-26

Branch `feat/phone-feedback`. Spec: `Specs/tasks/multiplayer-game/request-16.md` section A (as updated in c912dbd).
Live tests: main editor (Hana) + MPPM clones Ava, Ben, Cid, Unity 6000.0.68f1, Relay DTLS, real Lobby/Relay services.
Screenshots: `Specs/Issues/screenshots/r16-host-kick/`. Logs (not committed): session scratchpad `r16a/run*.log`.

## Result

| Item | State |
|---|---|
| A1 Leaving host goes straight out, hand-over in background | Done, verified live (mid-writing and mid-review, scores checked) |
| A2 Silent host / paused host / old host returns | Done, verified live (3 long pauses, 1 short pause) |
| A3 Kick at any time from a Players panel | Done, verified live in all 6 phases |
| A4 Alarm only in writing | Done, verified by sound log over full matches |
| Compile | 0 errors |
| Harnesses | lobby-fixes 154/154 (135 + 19 new), gameplay-fixes 110/110 (92 + 18 new) |
| APK | Not built for the final code (dropped from scope by the user; an earlier dev APK `Builds/Android/Name_Place_Thing-r16a-test.apk` exists but predates the leave fix, do not hand it out) |

## A1. A leaving host does not wait (primary item)

**Before:** Leave/Quit as host ran the voluntary transfer: the match paused, the host uploaded a checkpoint, set the successor, then sat behind "Passing the host role…" until the successor restored (several seconds, up to 25 s).

**Now:**
- `BootstrapSystem.Leave` no longer starts a transfer; a host leaves like anyone else.
- `SessionSystem.LeaveAsync`, for a host with other players in the room: captures one last checkpoint synchronously, publishes `Leaving`, uploads that checkpoint (best effort, 2.5 s budget, one retry on a rate limit), then leaves the Lobby (`LeaveOrDeleteRoomAsync`), so the Lobby elects at once.
- The checkpoint is captured **before** `Leaving` is published (Bootstrap clears its match state on `Leaving`), and regular uploads stop from that moment (`_admitted = false`).
- `Leaving` shows no loading overlay (`BootstrapUiSystem.Render`): the player sees the menu at once; Host/Join stay disabled for the ~1 s release.
- Clients: NGO tells them `"Disconnected due to host shutting down."` on a clean host shutdown. That reason used to end the room for them ("server reason"); it is now a host loss (`HostHandoverRules.IsHostShutdown`), so they wait for the elected host with the non-modal banner and restore.

**Live (runs 7–9):**

| Case | Host on menu | Last checkpoint | Election seen by clients | Clients playing again | Scores |
|---|---|---|---|---|---|
| Hana quits mid-writing (run 7) | +0.02 s, no overlay | stored in 342 ms | +0.9 s | +9.8 s (Cid host) | (run 7 exposed the empty-checkpoint bug, fixed, see below) |
| Cid quits mid-review (run 7) | +0.03 s | 775 ms | +1.3 s | +11.8 s (Ava host) | |
| Hana quits mid-review, round 2 (run 8) | +0.02 s | 425 ms (33 KB) | +1.0 s | +11.7 s (Cid host) | final: everyone 60 = 30 + 30, Hana's round-2 answers counted |
| Hana quits 8 s into writing (run 9) | +0.02 s, menu screenshot at 0.4 s | 316 ms | +0.8 s | +10.7 s (Cid host) | final: everyone 30, Hana's saved answers counted |

Bug found and fixed during these runs: the first version uploaded the leaving checkpoint *after* `Leaving` was published, so it held an empty match (the leaver's answers lost, totals reset to the current round; run 7 final showed 20/20/20 instead of 50). Fixed by capturing before `Leaving`; runs 8 and 9 above are after the fix.

Screens: `leave-host-after-0.4s-writing.png`, `leave-host-after-0.4s-review.png` (host on the menu), `client-waiting-for-new-host-Waiting.png`, `client-host-changed-notice-*.png` (clients).

Trade-off: the old transfer paused the match and confirmed a paused checkpoint before handing over. Now up to the last ~0.5 s of the leaver's own actions (a vote, a Done) can be lost if the final upload fails; the other players' drafts are always resent (see A2). The voluntary-transfer code (`SessionSystem.TransferHostAsync`, `MatchSystem.PauseForHostTransfer`/`CancelHostTransfer`/`FindTransferSuccessor`, the `TransferringHost` status) is no longer called; it is left in place for a separate cleanup.

## A2. Silent host, paused host, returning host

**What happened before:** an Android host that backgrounds or locks stops sending entirely. Clients noticed only at the 30 s transport timeout, checked with peers (up to 12 s), then sat behind a full-screen "Waiting for the host… 170s" overlay until the Lobby elected someone (its dashboard "Disconnect Host Migration Time"; 26–165 s measured in December). A host that came back before the election stayed host of a room whose clients had all dropped.

**Now:**
- **Silence notice at 10 s** (`HostHandoverRules.HOST_SILENCE_SECONDS`): clients stamp every data packet from the host; NGO's host sends a time sync about once a second, so 10 s of nothing is well past mobile jitter. It shows a non-modal "The host isn't responding…" banner and changes nothing else: the election is the Lobby's, so cutting the link earlier would not speed it up and would break the existing "who lost whom" check.
- **No blocking screen:** while the host changes (or the client reconnects), the last game screen stays with only the status banner; answers typed meanwhile are kept and sent when the room is back. "Host changed: X is the host now." shows for 4 s afterwards (also for the new host: "you're the host now").
- **Drafts resent after any hand-over:** the new host restores the last checkpoint, which can predate a player's latest saves, so every client resends all its drafts once writing reopens; an ack that timed out while the host was silent no longer needs a Retry tap.
- **Paused host hands over on resume:** a host whose app was paused at least as long as the clients' transport timeout (30 s, read from `UnityTransport.DisconnectTimeoutMS`) steps down on `OnApplicationPause(false)` (Lobby elects at once) and then rejoins as a normal player by itself (retries for up to 60 s while its seat is held; identity and points come back at admission).

**How a paused host was simulated in the editor:** on the host editor, `EditorApplication.delayCall` → `SessionSystem.OnApplicationPause(true)` by reflection → `Thread.Sleep(N s)` on the main thread (no frames, no transport ticks, no clean shutdown, like a backgrounded Android app) → `OnApplicationPause(false)`.

**Live:**

| Case | Silence notice | Election | Match restored | Old host back as player |
|---|---|---|---|---|
| Host Hana paused 45 s mid-writing (run 1) | +8 s | +45 s | +54 s (Ava) | +66 s, 30 pts kept |
| Host Hana paused 45 s mid-writing (run 2) | +9 s | +45 s | +56 s (Ben) | +57 s |
| Host Ben paused 45 s mid-review (run 2) | +8 s | +42 s | +50 s (Hana) | +62 s |
| Host Hana paused 15 s mid-writing (run 4) | +8 s, cleared at resume | none (correct) | — | stayed host |

In all three long pauses the Lobby elected on its own at 42–45 s, i.e. right as the host resumed, so the "host resumes before any election" branch (step-down) ran each time but was not the trigger of the election. A 33 s pause to isolate that branch was cut short by the PC shutting down and was not repeated. Run 1 also found the lost-draft problem fixed above (Ben's last answer stayed "Unsaved" and needed Retry); run 2 after the fix had all 4 answers in review.

Screens: `client-host-silent-notice-Ongoing.png`, `client-host-silent-notice-Review.png`, `client-waiting-for-new-host-Waiting.png`, `client-host-changed-notice-Ongoing.png`, `client-host-changed-notice-Review.png`.

## A3. Players panel, kick at any time

- `UI/Core/PlayersPanel.cs` (built at runtime from the scene's row and button templates): a **Players** tab cloned from the Game tab and placed left of it; it is shown only while `presentation.IsHost`, so clients never see it and a new host gets it after a migration. The panel lists every player and away player: avatar, name (+ "(You)"), host crown, "N pts · Connected / Host / Reconnecting…", and a red **Kick** button per other player. Two taps: Kick → "Sure?" (3 s, `KickConfirmation`) → kick (existing rules: ban, answers kept for the round). Tapping outside the card, Close, or another tab closes it.
- Removed: the per-screen kick lists (`MatchKickList`) and the tap-to-remove on the waiting-room roster, so the panel is the one way to kick.

**Live (6 phases, 2 rooms):** Cid in writing, Ben in review, Ava in final results (room NPHP9L); Ava in the waiting room, Ben at the round-1 standings, Cid in the round-2 letter draw (room D7FHJ6). Each: first tap showed "Sure?", second tap removed the player, the host's roster updated within 3 s, and the kicked player saw "You were removed by the host and cannot rejoin this room." with no Rejoin offer. Clients had no Players tab and no tappable roster rows. After a migration, the new host (Ava) had the tab and the panel showed the former host Hana with her 30 points.

Screens: `players-panel-waiting-room.png`, `kick-armed-*.png`, `kick-done-*.png` (the writing/review/final ones are from before the row widths were tightened; waiting/standings/letterdraw show the final layout).

## A4. Alarm only in writing

`TimerSoundCues` now decides the alarm from the countdown key: only `writing:*` countdowns (including the hurry-up, which keeps the writing key) sound the alarm, either at zero, on the host's time-up, or when the screen moves on right at the deadline. Review, scoreboard and the final screen never alarm; every timer still beeps in its last 10 s.

**Live sound log (main editor; clones have no audio clips in their read-only asset DB):** run 2 full match: `alarm` exactly twice, "time up (now showing writing:1)" and "(now showing writing:2)"; every review category and the scoreboard beeped 10→1 with no alarm; no sound at all during a 50 s host hand-over.

## Harness checks added

- lobby-fixes-harness: silence threshold, pause hand-over rule (long/short pause, alone, client, no timeout), NGO shutdown reason vs kick reason, two-tap confirm (arm, confirm, move, expiry, re-arm), row text and Kick label.
- gameplay-fixes checks: offline edits kept and sent after the hand-over, locked players stay locked, the room's lock ends offline editing, saved answers resent to a new host, a timed-out ack resent without Retry, alarm per countdown kind (writing, review, scoreboard, hurry-up time-up, writing→review switch, review→review switch), beeps kept on review and scoreboard.

## Files

- New: `Session/Core/HostHandoverRules.cs`, `UI/Core/PlayersPanel.cs`, `UI/Core/KickConfirmation.cs`, `UI/Core/PlayerRowText.cs`, `UI/Interfaces/IPlayersPanelHandler.cs` (renamed from `IMatchKickListHandler`).
- Removed: `UI/Core/MatchKickList.cs`.
- Changed: `Session/Core/SessionSystem.cs` (leave, silence, pause hand-over, auto-rejoin, shutdown reason), `Bootstrap/Core/BootstrapSystem.cs` (leave, offline edits, silence flag), `Bootstrap/Core/BootstrapPresentation.cs` (`HostSilent`), `Answers/Core/DraftSystem.cs`, `LocalDraft.cs` (offline edits, resend), `UI/Core/BootstrapUiSystem.cs` (panel wiring, notices, no overlay while held or leaving, roster without kick), `UI/Core/TimerSoundCues.cs`.
- No scene or prefab changes.

## Open points

- A 30–40 s pause (host back before any election) was not isolated live; the step-down path ran in the 45 s runs.
- Election time still depends on the Lobby dashboard "Disconnect Host Migration Time" for silent drops (42–45 s here). A host that leaves on purpose is replaced in about a second.
- Unused voluntary-transfer code is left for a cleanup.
- Phone test of A1/A2 needs a new APK (the user builds after all groups).

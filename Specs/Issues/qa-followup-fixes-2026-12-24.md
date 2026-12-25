# Follow-up fixes after the 2026-12-24 retest

Branch `fix/retest-followups`, cut from `fix/network-remaining` at `cf6b090`. Committed locally; not pushed or merged.

| Commit | What |
| --- | --- |
| `a474002` | R1, R2, R4/R9, R5, R8, N9 fixes. Also an R3 change that turned out to be unreachable; `963c699` replaces it. |
| `963c699` | Review fixes. Real R3 fix. A voluntary leaver keeps its own Done and lock on rejoin. Players who return during a recovery pause are restored. Stricter "is full" match. |
| `7786529` | New, found live. A failed kick just before a host crash came back as a ban. The checkpoint is now refreshed when a pending removal changes. |

Issues refer to [the retest](qa-retest-2026-12-24.md) (R1–R9). Rules come from [request 13](../tasks/multiplayer-game/request-13.md) and [implementation.md](../tasks/multiplayer-game/implementation.md).

## Summary

| Issue | Status | Live evidence |
| --- | --- | --- |
| R1 late return (Medium) | **Fixed** | 2/2. Cid returned 13 s, and Ben 15 s, after the next round began. Both joined it and scored. All four players ended on 180. |
| R2 no kick row after a crash (Medium) | **Fixed** | 3/3 crashes showed the crashed host as away on the new host. The crashed host was removed from that row, and its rejoin was refused. |
| R3 chat lost on a client drop (Medium) | **Fixed** | 2/2. The text and "wasn't sent" error were kept through the whole return. Run 2 included a failed return attempt. Each message reached the host once, after the resend. |
| R4 joiner delays a returner (Low–Medium) | **Improved, partly open** | Returner back 6.7 s after waking with no collision, and 13.4 s with one collision (was about 20 s and more). An outsider can still take the seat once per 15 s. |
| R5 stale "Connected" after a freeze (Low) | **Fixed** | 6/6 client freezes. The stall check saw the host's drop record 0.35–1.24 s after waking, and the return started at once (was up to 30 s). |
| N9 intro edits (Low) | **Fixed** (cheap) | 2 rounds with drafts typed during the intro, all saved. The resend path itself is covered by the harness, not seen live. |
| R8 stale "Player removal failed" (Low) | **Fixed** | 1/1. The first removal failed, the retry succeeded, and both texts cleared 0.07 s later. |
| R9 full room says "Couldn't find" (Low) | **Fixed** | "That room is full. Try again later." The host's admission refusal says "This room is full right now…". |
| R7 failed kick keeps Done (decision) | **Doc updated** | The lobby report now states that Done and the writing lock come back. No code change. |
| New: failed kick before a crash becomes a ban | **Fixed in code, not retested live** | See "Found during testing". |

Harnesses:
- `Specs/tasks/gameplay-fixes-2026-12-24/checks`: **50 passed, 0 failed** (42 before, plus 4 N9 and 4 R1 checks).
- `Specs/Issues/lobby-fixes-harness`: **83 passed, 0 failed**.

Every commit compiles in the editor with 0 errors.

Also forced live for the first time: the M11 transfer-failure branch, the M6 retry branch, M1, N8 and Low 13 all pass. Low 11 was checked in place, not across a real migration.

One normal 4-player match ran with no disconnects, errors or warnings on any instance: 20:27:30–20:33:13, 3 rounds, epoch 1, final standings 180 each.

## Issues

### R1. A player who returns just after a round starts sat out the round
- **Root cause.**
  - `MatchSystem.BeginNextRound` cleared every return slot.
  - `RestoreRoundSlot` only restored a slot from the current round.
  - A drop during review or the scoreboard often made no slot at all: `TryCreateRoundSlot` only handled Ongoing and Review.
  - So a returner whose round had changed was treated as a first-time late joiner.
- **Fix** (`MatchSystem`):
  - Slots outlive the round. Expired ones are pruned when a round starts.
  - Every phase except FinalStandings creates at least a seat-only slot.
  - A new set, `_matchPlayers`, is exported in the checkpoint. It holds identities that started a round, or held a live slot when one started.
  - On admission, a slot from the current round restores its own seat with Done and the lock (M1). Otherwise `TryJoinOpenRound` gives a match player a fresh seat through `RoundRules.RestoreParticipant`, which refuses once writing has locked.
  - A former seat in the same round is rebound, so its saved answers stay the player's.
  - First-time late joiners still wait for the next round.
  - Request 13 lets a return of any length restore the player, so restoring a same-round slot no longer checks its deadline. The deadline now only limits how long the seat is held (M5).
- **Review fixes** (`963c699`):
  - A voluntary leave keeps its seat state as a slot that holds no seat. A rejoin in the same round therefore gets its own Done and lock back, instead of an unlocked fresh seat.
  - Players admitted while a resumed host is still paused are restored when the pause ends.
- **Live** (room A, J6MTCB):

  | Run | Who | Round began | Returned | Host round roster |
  | --- | --- | --- | --- | --- |
  | 1 | Cid | 19:56:41.46 (round 2) | 19:56:54.8 | `0,1,2` → `0,1,2,4` |
  | 2 | Ben | 19:58:40.03 (round 3) | 19:58:55.6 | `0,1,4` → `0,1,4,5` |

  - Cid's round-2 drafts all saved.
  - Final standings: Hana, Ava, Ben and Cid all 180 (60 per round). Before the fix, the returners would have had 120.
  - Room B: crashed host Cid came back into round 2 (`parts=0,6,7`).
  - Room D: Hana rejoined round 3 about 30 s after her slot's deadline and was given her seat (`parts=1,0,2`).
- **Harness.** 4 R1 checks on `RoundRules.RestoreParticipant`:
  - a returner joins during the intro and can write;
  - one identity gets one seat;
  - no seat once writing has locked.

### R2. No away row after a host crash
- **Root cause.**
  - The away list isn't in the checkpoint, and `ImportRecovery` resets it.
  - `ResumeRecovery` gave missing players (Low 12) a return slot, but no away row.
  - `PruneAwayPlayers` would also drop a row as soon as the player left the Lobby, while the slot still held the seat.
- **Fix.**
  - After a resume, every live return slot for an identity that isn't admitted gets an away row. That covers the crashed host and players who were already away before the crash.
  - Pruning keeps a row while its slot is live.
- **Live.**
  - **Run 1, room B (BWTRRR).**
    - Ava (host) froze at 20:02:31, and Cid was the new host at 20:03:15.9.
    - Every client listed `away: scorer-1:Ava`.
    - Cid tapped remove at 20:03:53.7. The slot was removed, Ava's identity was banned, and she was not a member.
    - Ava woke and got "You lost connection, so another player is now the host. Join again…".
    - Her rejoin was refused at 20:05:20: "The host removed you from this room."
  - **Run 2, room B, crash during review.**
    - Cid (host) froze at 20:05:36, and Hana was the new host at 20:06:38.9 with `away: scorer-4:Cid`. The slot was a review slot.
    - Cid woke and rejoined. The row cleared, and he joined the open round 2.
  - **Run 3, room D.**
    - Hana (host) froze at 20:21:29, and Ben was the new host at 20:22:27 with `away: scorer-1:Hana`.
    - Ava had been kicked earlier, so she got no row.

### R3. A chat message sent just before a client drop was lost silently
- **Root cause.**
  - My first diagnosis was wrong. The `Error` publish I suppressed in `a474002` can't be reached during recovery, because recovery attempts return earlier. The independent review caught this.
  - The real cause: when the client's transport fails, NGO despawns `MatchSystem`. Its empty snapshot reaches `BootstrapSystem.OnMatchChanged` while the status is still Connected, before the session publishes Reconnecting.
  - The "room lifetime changed" branch then cleared `_sendingChatText` and `_rejectedChatText`.
  - The host-crash path publishes WaitingForHost first, which is why it already worked.
- **Fix.** An empty snapshot (a despawn) marks the in-flight message as lost (`MarkChatSendLost`) instead of clearing it. A change to another real room still clears it. The unreachable line was removed.
- **Live.**

  | Run | Sent | Frozen | Return | Kept | Delivered |
  | --- | --- | --- | --- | --- | --- |
  | 1 | Cid, 19:56:05 | 40 s | Reconnecting → Admitting → Connected | Text and "Your message wasn't sent because the connection dropped. Send it again." | The host had exactly one copy after the resend, so the original never arrived and nothing was duplicated. |
  | 2 | Ben, 19:58:02 | 40 s | Attempt 1 failed (Lobby events error) → attempt 2 → Connected | Same through every status, including "Connection attempt failed. Retrying…" | Host chat count 2: one copy each. |

### R4. A joiner can take a returning player's seat (M5 side effect)
- **Root cause.**
  - A returning client must remove its stale Lobby membership before it can join again, and the SDK has no atomic rejoin. `ReconnectToSessionAsync` takes no Relay or host-migration options, so it doesn't fit this recovery.
  - An outsider joining in that gap holds the seat until the host refuses it at NGO admission, about 5–7 s per try. With retries every second, the outsider kept winning.
- **Fix.**
  - A full refusal now has its own reason, `RoomCapacity.FULL_REASON`.
  - After a full refusal, or a Lobby "is full" error, `SessionSystem` blocks joins to the same code or room id for 15 s: "That room is full. Try again in N s."
  - Each collision therefore costs the returner at most one retry per 15 s, instead of every retry.
- **Live** (room C, WM9L9T, max 3; Cid's loop called Join once a second, as in the retest):

  | Run | Who | Freeze | Collision | Back after waking |
  | --- | --- | --- | --- | --- |
  | 1 | Ben | 40 s | None. Cid's real attempts came every 15–16 s and all failed as full; the other 70+ calls were held locally. | 6.7 s, first attempt |
  | 2 | Ava | 45 s | One. Cid took the freed seat at about 20:11:47 and was refused at 20:11:53.5. | 13.4 s, attempt 3 (attempts 1–2 failed "session is full") |

  - In the retest, attempts 1–5 failed and the delay was about 20 s.
- **Still open.** A client that ignores the back-off, or many different outsiders, can still collide. A full fix needs a seat that is never given up: a host-side reservation, or an SDK rejoin that keeps the membership.

### R5. A client waking from a long freeze sat on a stale "Connected" screen
- **Root cause.** The host drops a silent client after about 30 s. A client that wakes later still has a valid Relay link, so nothing fails until its own `ProtocolTimeout`, about 30 s later. That happens unless Relay happens to reject it first.
- **Fix.**
  - After a frame stall (over 10 s) on a client, `CheckStallOutcomeAsync` refreshes the session for up to 8 s.
  - If the host's `nptHostDrops` record shows this client was dropped, it shuts NGO down as a transport failure. `HandleDisconnect` then starts the Relay return.
  - A flag makes sure that stop is never read as a host loss.
- **Live.** Every client freeze in this test (6/6) took this path:

  | Who | Drop record seen after waking |
  | --- | --- |
  | Cid, R1 run 1 | 0.9 s |
  | Ben, R1 run 2 | 0.82 s |
  | Ben, R4 run 1 | 0.35 s |
  | Ava, R4 run 2 | 1.24 s |
  | Ben, M1 | 0.35 s |
  | Cid, Low 13 | 0.8 s |

  - The return started at once; the retest waited up to 30 s.
  - Host freezes correctly skip the check: the woken host steps down instead.

### N9. Edits typed during the round intro were dropped
- **Root cause.** The client's clock can open writing a moment before the host's. The host answers "Writing hasn't started yet.", and the draft sat in the Retry state.
- **Fix.** That reply is no longer an error. The draft stays unsaved and is sent again after 0.5 s (`AnswerParser.WRITING_NOT_STARTED`, `DraftSystem.Acknowledge`).
- **Live.** Ava typed during the intro in room A, and all four players did in room D. Every draft saved. The race itself is not observable in the logs.
- **Harness.** 4 new checks:
  - the refusal is not an error;
  - the draft waits 0.5 s;
  - it is resent on its own;
  - it saves.

### R8. "Player removal failed" stayed after the retry succeeded
- **Fix.** `BootstrapSystem.ClearRemovalFailure` clears the status message and the match error when a removal, or an away removal, succeeds.
- **Live** (room C):
  - Kick on Ava under a Lobby flood. The first removal failed at 20:13:33.7 ("Request timeout").
  - The retry completed at 20:13:34.67, and both texts were empty at 20:13:34.74.
- **Note.** One success clears the text even if a different removal failed earlier.

### R9. Joining a full room said "Couldn't find that room"
- **Root cause.** The SDK maps `LobbyFull` to `SessionError.Unknown` and keeps only the text ("session is full").
- **Fix.**
  - `IsRoomFullFailure` matches "is full" and shows "That room is full. Try again later."
  - `ConnectionAttempt.ExceptionDetail` now logs the SDK text for `Unknown` errors.
- **Live.** 20:09:09: `message=session_is_full` → "That room is full. Try again later." An immediate retry said "That room is full. Try again in 6 s."

### R7. A failed kick restores Done and the writing lock (decision, no code change)
- Per the decision, a target whose kick fails is unaffected. `qa-lobby-fixes-2026-12-24.md` now says:
  - the seat comes back with its own Writing Done and writing lock;
  - end and invalid votes are not given back.

## Found during testing

### Fixed in code, not retested live: a kick that fails just before a host crash became a ban
- **Seen live** (room D, 20:21:23–20:22:27):
  - Ben's kick failed after both automatic retries at 20:21:27.0. Hana (host) froze 2.7 s later.
  - On the new host, the restored ban list contained Ben (`xmf02hbv…`).
- **Cause.**
  - The checkpoint carries pending removals as bans (Low 11).
  - The last 5 s checkpoint was taken while the kick was pending, and nothing uploaded a new one after it failed.
  - Ben happened to become the new host, so nothing visible broke. A different successor would have removed him from the room.
- **Fix** (`7786529`): `SessionSystem` requests a checkpoint upload whenever a pending removal starts, succeeds, or finally fails.
- **Not retested live.** The recheck needed a Lobby rate-limit flood plus a host freeze, and Claude Code's auto mode blocked that run. It compiles with 0 errors.

### Open: a real kick can be shown as "The room dropped you after a long connection loss"
- Ben and Ava were kicked about 2 minutes after their own freezes.
- Both saw "The room dropped you after a long connection loss. Join again with code …" instead of the kick message.
- The network fix `88e1253` treats any service removal within 200 s of the client's own connection trouble as a drop. The SDK removal arrives before the host's kick reason.
- The text is misleading: they are banned and their rejoin would be refused. This is pre-existing and was not changed here.

### Open (minor): a former host who transferred voluntarily shows as away for 60 s
- After a voluntary transfer, the new host holds a Low 12 return slot for the former host. With the R2 change, that slot now shows a "Reconnecting… · Tap to remove" row, although the former host left on purpose (room F, 20:35:50).
- Removing them is harmless (a ban), and the row goes when the slot expires or they rejoin.

## Never-live-tested items, now forced

| Item | Result | Evidence |
| --- | --- | --- |
| M11 transfer failure branch | **Pass** | See below. |
| M6 review-handoff retry | **Pass** | See below. |
| M1 Done kept on return | **Pass** | Room D, tick-tick at 60 s. Ben's Done started the countdown (`14dL`), and he froze for 40 s. He returned as client 16 still Done and locked (`16dL`). The countdown kept running, and the round locked at its deadline, 20:16:57. |
| N8 edit after Done (edit-after-Done off) | **Pass** | Cid: Done(true), then Done(false), then an edit right away. He ended not Done, and "Kcidedit" saved. |
| Low 13 review rejoin | **Pass** | Cid froze in category `e7bfcb`. He returned as client 17 during category `fbca27` and was a reviewer there (`0,13,16,17`); his answer showed under client 17. |
| Low 11 pending kick across a migration | **Checked in place** | See below. |

- **M11.** Room F, Hana host, 20:35:25.
  - The successor's verified entry was hidden right after Leave. The checkpoint was stored, and then the confirm step threw.
  - The host logged `busy=False` and "Host transfer failed. The match resumed. Could not confirm a final checkpoint…".
  - Clients went WaitingForHost → Connected in 0.4 s.
  - A normal Leave 15 s later transferred to Ava in 10 s, so nothing stayed stuck.
- **M6.**
  - The host's answer set was cleared by reflection just before an end-vote lock (round 2, room D).
  - The host logged "Writing locked for round 2 but no answers are stored for it. Retrying." at 20:19:32.2 and "Starting review for round 2 without answers." at 20:19:37.2.
  - Review opened.
- **Low 11.**
  - On the host, a removal was marked pending and the recovery state captured. The checkpoint's `KickBans` contained the pending identity, and the mark was then removed.
  - A real pending kick at the instant of a crash was not reached: the Lobby either answered in about 0.2 s or failed fast.
  - The bans themselves survived 3 migrations today: Ava's ban in room B, and Ava's and the stale ban in room D.

## Rooms and setup
- Main editor plus MPPM players P2, P3 and P4. Relay over DTLS, StandaloneWindows64, display kept awake.
- Hana = main, Ava = P2, Ben = P3, Cid = P4. Live session 19:52–20:37 local time.
- Crashes and drops were simulated by freezing an instance's main thread, as in the network report.
- Rooms, in order:
  - **A** (J6MTCB): 4 players; R1, R3, R5, N9.
  - **B** (BWTRRR): host crashes; R2 runs 1–2.
  - **C** (WM9L9T): max 3; R4, R9, R8.
  - **D** (CQ89W6): tick-tick at 60 s, edit-after-Done off; N8, M1, Low 13, M6, Low 11, R2 run 3.
  - **E** (F9HWBJ): the clean 4-player match.
  - **F** (BW6L68): M11.
- Logs are in [`followup-logs-2026-12-24/`](followup-logs-2026-12-24/). Each is the instance's Unity log, with `QA …` lines from the test driver:
  - `QA cmd`: a command sent;
  - `QA status`: a status change;
  - `QA roster`: a host roster change;
  - `QA round`: round participants (`d` = Done, `L` = locked);
  - `QA hostdump`: host state.
- The driver was a temporary editor script and has been deleted. Freezes were scheduled on the next editor update.
- The independent review of `a474002` found the unreachable R3 line, the leave-and-rejoin unlock, the loose "full" match, and the pause gap. All were fixed in `963c699`.
- Environment notes:
  - At the start, the main editor was blocked by three "Player N failed to sync" dialogs. I chose **Continue anyways** for each.
  - PlayerPrefs are shared between instances, so after re-entering Play all four started as "Hana". The clones were renamed in-game.
  - At the end, `Profile.Name` = "Arham", `Profile.Face` = "^_^" and `Profile.Color` = 3 were restored and read back. The main editor is out of Play and on StandaloneWindows64.

## Still open
- **R4 residual.** One collision per 15 s per outsider. A full fix needs a seat that is never released.
- **Not retested live:** the failed-kick-before-crash fix (`7786529`), because auto mode blocked the forcing run.
- **Low 11:** not forced across a real migration; checked in place only.
- **Kick shown as a drop.** A real kick within 200 s of the target's own stall says "The room dropped you…" (pre-existing, from `88e1253`).
- **Voluntary-transfer away row.** The former host shows a 60 s away row after a voluntary transfer (minor).
- **Waiting-room seats.** A waiting-room or scoreboard drop now holds a seat for 60 s (M5). This matches the rule, but a waiting room whose player closed the app refuses newcomers as full until the slot expires or the host removes the row.
- **Not tested:** Android pause (M16) and layouts.

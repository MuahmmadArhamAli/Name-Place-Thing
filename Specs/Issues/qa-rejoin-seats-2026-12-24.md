# Request 14: joinable-only list, held seats, Rejoin, and two follow-up fixes

Branch `fix/rejoin-seats`, cut from `fix/retest-followups` at `e876eaa`. Committed locally; not pushed or merged.

Rules: [request 14](../tasks/multiplayer-game/request-14.md), with [request 13](../tasks/multiplayer-game/request-13.md) for identity and points on return. Follow-ups: [the previous report](qa-followup-fixes-2026-12-24.md) ("Found during testing" and "Still open").

| Commit | What |
| --- | --- |
| `a415023` | Request 14 and the two follow-up fixes. Includes the independent review's fixes. |
| `1bc272e` | A joiner the host has already removed is still counted when it checks its join against held seats (found live). |
| `f440ca0` | The held-seat report timer resets in every room and on every new host (found live). |
| `4d3d2a7` | An outsider gets 3 s to see the room is full and leave before the host removes it (found live). |
| `2a37c55` | A join removed while the SDK is still joining reads as "full". A host that crashes in the waiting room now gets a held seat. Both found live. |

## Summary

| Item | Status | Live evidence |
| --- | --- | --- |
| 1. Joinable-only list | **Done** | 5/5. A room at the cap, counting held seats, was missing from the outsider's list (rooms A, B, C, F, G). It came back once the hold ended (D, F). |
| 2. Held seats (2 min) | **Done** | Holds in the waiting room (A, B, E, F, G, H), mid-match (C, D) and on a new host after a crash (H). Each ended on return or at 120 s. Outsiders were kept out 7/7. The message was right in 4 of the 7. The 3 wrong ones (earlier builds) led to `1bc272e`, `4d3d2a7` and `2a37c55`; on the final build it was right 2/2, first try. |
| 3. Rejoin button | **Done** | 3/3 presses of the on-screen button within 2 minutes restored the player's identity, and 60 points mid-match. After 120 s the button was gone and the room open again (2/2). |
| 4. Kick shown as a drop | **Fixed** | 2/2. Kicks 36 s and 35 s after the target's stall showed "You were removed by the host and cannot rejoin this room." No Rejoin was offered. |
| 5. Voluntary-transfer away row | **Fixed** | 2/2 mid-match transfers. The former host got no away row, no held seat and no Rejoin. It could still join from the list and got back its identity, Done and lock. |
| `7786529` failed kick before a host crash | **Pass** | A kick failed for real (both automatic retries), and then the host froze for 230 s. The new host restored only the earlier real ban. |
| Clean 4-player match | **Pass** | Room I, 00:45–00:53. 3 rounds, epoch 1. Final standings 180 each. No disconnects, errors or warnings on any instance. |

Harnesses:
- `Specs/Issues/lobby-fixes-harness`: **120 passed, 0 failed** (83 before, plus 37 request-14 checks).
- `Specs/tasks/gameplay-fixes-2026-12-24/checks`: **55 passed, 0 failed** (50 before, plus 5 checks that the 2-minute hold keeps the R1 and M1 returns).

Every commit compiles in the editor with 0 errors.

## What was built

### 1. Joinable-only room list
- **Host.**
  - Publishes `nptHeld` (public): the held seats whose players are no longer room-service members.
  - Publishes `nptHeldIds` (members only): who holds those seats.
  - A held player who is still a member already takes a Lobby seat, so it is not counted twice.
  - Republishes whenever the held set or the membership changes: on Lobby `PlayerJoined` and `PlayerHasLeft`, and on a 1 s check.
- **List.** `RefreshPublicRoomsAsync` lists a room only when `players + nptHeld < max`, it is not locked and it is not finished (`RoomCapacity.IsListedJoinable`).
- **The dropped player's own room.** The player who dropped never sees that room in the list while its Rejoin offer lasts.

### 2. Held seats
- **Length.** `RoomCapacity.SEAT_HOLD_SECONDS = 120`. It replaces the 60 s hold and also sets the automatic return window (`CLIENT_RETURN_SECONDS`).
- **Phases.** `MatchSystem` already kept seat-only slots in the waiting room and on the scoreboard. They now last 120 s.
- **Reporting.** `MatchSystem` reports held identities to the session through `IMatchHandler.OnHeldSeatsChanged` (`SeatHolds.HeldIdentities`).
- **When the hold ends.** On return, at 120 s, or when the host removes the away row (`CompleteAwayKick`, unchanged).
- **Outsiders.**
  - On a Lobby `PlayerJoined`, the host counts `members + held outside`.
  - If that is over the cap, it waits 3 s and checks again. The outsider usually sees it is over capacity and leaves by itself.
  - Otherwise the host removes the newest members that are not admitted, not held and not the host. This removal is not a ban.
  - An outsider that is somehow already on NGO is still refused at admission (`CountReservedSeats`, unchanged) with the same text.
- **Outsider side.** Right after the SDK join, the joiner checks the room's `nptHeld` and `nptHeldIds` (`IsJoinOverCapacity`):
  - If it is over capacity, it leaves and shows "That room is full. Try again later."
  - A joiner whose own id is held is a returning player and is never refused.
  - If the host's removal lands first, the join fails with `SessionError.NotInLobby`. That reads as the same message.
- **Back-off removed.** The 15 s full-room back-off from `a474002`/`7786529` (`IsWaitingForFullRoom`, `RememberFullRoom`) is gone. The full-room message stays.

### 3. Rejoin button
- **Record.**
  - `RejoinRecord` holds the room id, the room name and when the player was last connected. It is stored per player in PlayerPrefs (`RejoinStore`, key `Rejoin.<player id>`).
  - The time is refreshed every 5 s while the player is seated. It is written to disk every 30 s, on a room change, and on pause or quit.
- **Offer.**
  - The offer lasts until 120 s after the player was last connected.
  - The host starts its hold when it notices the drop, which is never earlier. So the offer can end slightly before the hold, never after it.
- **Button.** `BootstrapUiSystem` copies the Join menu button at runtime, because the scene is generated. The copy sits above "Host a Room" and shows "Rejoin \<room\> (m:ss)". It calls `IBootstrapHandler.Rejoin` → `SessionSystem.RejoinAsync`, which joins by room id.
- **Identity and points** come back at admission (request 13, unchanged).
- **When the offer is cleared:**
  - a voluntary leave, a voluntary host transfer, a kick notice, or a kick or ban message;
  - a room that no longer exists, or a room that ended during a host wait;
  - the match reaching its final standings, where nothing is held.
- **Automatic return.** It still runs while the app is open, now for 120 s.

### 4. Fix: a kick shown as a drop
- **Root cause.**
  - The host removed the player from the room service first, and only then sent the kick reason over NGO.
  - The SDK stops NGO as soon as the service removal arrives, so the reason never reached the client.
  - Within 200 s of its own stall, the client read the removal as "The room dropped you after a long connection loss" (`88e1253`).
- **Fix.**
  - The host now sends a kick notice before the service removal (`MatchSystem.SendKickNotice` from `BootstrapSystem.OnKickRequested`).
  - If the kick finally fails, the host withdraws the notice.
  - For 60 s after a notice, the client shows `RemovalMessage.KICKED` and clears its Rejoin offer when either of these comes first:
    - the service removal;
    - a network stop that is not a transport failure, a timeout or an invalid Relay allocation.
  - A real drop or a host crash in that window keeps its normal handling (from the independent review). A later rejoin to a room that did ban the player gets `RemovalMessage.BANNED` anyway.

### 5. Fix: voluntary-transfer away row
- **Root cause.** After a voluntary transfer, the successor's `ResumeRecovery` gave every missing player a held slot, the former host included (Low 12 / R2). That slot showed an away row.
- **Fix.**
  - While a host pauses to hand over, the checkpoint carries `SourceHostLeaving`.
  - The successor gives that former host a slot with no hold (`SeatHolds.HoldsAfterResume`), so there is no away row and no held seat.
  - The slot still exists, so a same-round rejoin gets its Done and lock back, like any voluntary leaver (`963c699`).
  - Voluntary leavers already got no hold.

## Found and fixed during this work

| Where | Found by | Root cause | Fix |
| --- | --- | --- | --- |
| `LocalPlayerIdentity` threw before Unity Services finished initializing | Live, first run | The new per-frame Rejoin check read `AuthenticationService.Instance` too early. The throw in `BootstrapSystem.Awake` left the component disabled, so profiles were never submitted ("Player" names). | The getter returns empty until the services are initialized (`a415023`). |
| An outsider saw "That room is changing hosts" | Review #1 and live | The host removed the outsider before NGO connected, so the join failed at the `ngo_connection` stage and was retried as a host handover. | The joiner checks for over-capacity, counting itself back in if already removed (`a415023`, `1bc272e`). It gets a 3 s grace (`4d3d2a7`), and `NotInLobby` is mapped to "full" (`2a37c55`). |
| Any removal before admission read as "full" | Review #2 | — | "Full" only when the room is over capacity; otherwise the neutral text. |
| A kick notice overrode any disconnect in its window | Review #3 | — | Applies only to a service removal or a clean network stop (see 4). |
| A room ended during a host wait kept its Rejoin offer | Review #4 | — | Cleared. |
| Rejoin offered after the final standings | Review #5 | — | Cleared when the match reaches final standings. |
| PlayerPrefs saved every 5 s | Review #6 | — | Saved every 30 s, plus on a room change and on pause (`RejoinStore`). |
| No held seats reported in a second room | Live, room E | `_nextHeldSeatsReport` runs on NGO server time, which restarts at 0 in every room and on every new host. It was never reset, so reports stopped until the clock caught up. | Reset on spawn and on import (`f440ca0`). Verified in room F, the second room of a session. |
| A crashed host in the waiting room got no held seat | Live, room G | `ResumeRecovery` only created slots for missing players that had a placeholder id, and those came only from round participants. Pre-existing, but request 14 requires waiting-room holds. | Every missing player gets a placeholder (`2a37c55`). Verified in room H. |

## Live evidence

Setup:
- Main editor plus MPPM players P2, P3 and P4, over Relay DTLS. Hana = main, Ava = P2, Ben = P3, Cid = P4.
- The main editor stayed on StandaloneWindows64, and the display was kept awake with `keep_display_on.ps1`.
- The game was driven with `execute_code` calls into `BootstrapSystem`, as in earlier reports.

How each case was produced:
- **App close.** A closed app was simulated on the clone: it released the room with no leave intent (`SessionSystem.ReleaseSessionAsync`) and showed the menu.
  - The host sees exactly what it sees for a closed app: a dropped NGO connection with no leave message, and later the player leaving the Lobby.
  - Killing a clone process was not used, because earlier sessions found it freezes the main editor for minutes.
- **Stall or crash.** The instance's main thread was frozen with `EditorApplication.delayCall` + `Thread.Sleep`.
- **Rejoin.** Pressed through the real on-screen button (`onClick`), after reading its label.

Logs are in [`rejoin-seats-logs-2026-12-24/`](rejoin-seats-logs-2026-12-24/). Each file is that instance's Unity log, filtered to the test driver's `QA …` lines, `ConnectionDiagnostics` lines, warnings and exceptions:
- `QA cmd`: a command sent;
- `QA state`: a status probe;
- `QA kick`, `QA newhost`, `QA rejoin`: specific checks.

The four `ServicesInitializationException` lines at the top are the first-run bug above. Times in `QA` lines are local time (UTC+5); `ConnectionDiagnostics` times are UTC.

### Held seat blocks an outsider (list and code)

| Run | Room | Build | Held seat | Outsider list | Outsider code join |
| --- | --- | --- | --- | --- | --- |
| 1 | A (JKWTHH), waiting, max 3 | first | Ben, `nptHeld=1` at 22:21:08 | Empty, R14 A hidden | Removed 3 times by the host; showed "changing hosts" (the review #1 bug) |
| 2 | B (T9QBJ6), waiting | `a415023` | Ben, `nptHeld=1` | Empty | Removed; wrong text (fixed in `1bc272e`) |
| 3 | C (DMBBQG), round 2 | `1bc272e` | Ben | Empty | Attempt 1 hit the SDK's events error; attempt 2 `join_checked members=3 held=1 max=3 member=False overCapacity=True`, then "That room is full. Try again later." |
| 4 | F (RNHJ69), waiting | `f440ca0` | Cid | Empty | Attempts 1–2 hit the events error; attempt 3 showed "full" |
| 5 | G (HMMHWL), waiting | `4d3d2a7` | Ben | — | A 6.9 s join outlasted the grace and failed with `NotInLobby`, showing "Couldn't find that room" (fixed in `2a37c55`) |
| 6 | H (RTDNFJ), waiting | `2a37c55` | Ben | — | **Attempt 1**: `NotInLobby` after 7.5 s → "That room is full. Try again later." |
| 7 | H (RTDNFJ), waiting | `2a37c55` | Ben | — | **Attempt 1**: `NotInLobby` after 4.2 s → "That room is full. Try again later." |

In every run the host logged `held_seats outsider_removed excess=1`, and the outsider never got into the room.

### Rejoin button within 2 minutes

| Run | Room | When | Label pressed | Result |
| --- | --- | --- | --- | --- |
| 1 | B, waiting room | 22:31:39 | "Rejoin R14 B (1:00)" | Ben back as **scorer-3**, client 3, away row cleared. |
| 2 | C, round 2 | 23:26:40 | "Rejoin R14 C (1:16)" | Ben back as **scorer-3 with 60 points** in round 2's review. Final standings: Hana 120, Ava 60, Ben 60; each identity once. |
| 3 | G, waiting room | 00:18:25 | "Rejoin R14 G (1:12)" | Ben back as **scorer-3**. |

### Button gone after 2 minutes; the seat opens

| Run | Room | Dropped | Hold ended (host) | Button | Room listed again | Joined |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | D, round 1 (Ava host after a transfer) | Cid 23:31:36 | Away row and held set empty at 23:33:39 | Inactive at 23:33:41 (`offer=False`) | 23:34:04: "R14 D (3/4 R1)" in Cid's list | Cid from the list as **scorer-4** (request 13 restore) |
| 2 | F, waiting room | Cid 00:01:53 | `nptHeld=0` at 00:04:12 | Inactive at 00:04:07 | 00:04:17: "R14 F (2/3)" in Ben's list | Ben, an outsider, joined at 00:04:35 |

### Kick message after a stall

| Run | Room | Stall | Back | Kick | Sequence on the target | Shown |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | C, final standings | Ben frozen 40 s, 23:27:03–23:27:43 | 23:27:50.9 | 23:28:26.8 (36 s after return) | Notice 18:28:26.943; service removal 18:28:27.212; `kick_notice applied source=session_removed` | "You were removed by the host and cannot rejoin this room." No Rejoin. |
| 2 | D, round 2 (host Ava) | Ben frozen 40 s, 23:34:44–23:35:24 | 23:35:31.7 | 23:35:58.8 (27 s after return) | Notice 18:35:58.936; removal 18:35:59.201 | Same message. No Rejoin. |

This is the ordering from the follow-up report: the service removal arrives before anything else from the host. Before this fix, the same timing showed "The room dropped you…".

### No away row after a voluntary transfer

| Run | Room | Leaver | Successor | Successor's view | Leaver |
| --- | --- | --- | --- | --- | --- |
| 1 | D, round 1, Hana Done and locked | Hana (host) 23:30:27 | Ava, epoch 2, 23:30:51 | Players Ava, Ben, Cid; **away empty, heldSet empty, `nptHeld=0`** | "You left the room. Someone else is now the host."; **no Rejoin**. Her list showed "R14 D (3/4 R1)". She joined and came back as **scorer-1** with `4dL` (her Done and lock). |
| 2 | D, round 3 | Ava (host) 23:36:21 | Hana, epoch 3, 23:36:46 | **Away empty, heldSet empty, `nptHeld=0`** | No Rejoin. |

Cid's ordinary voluntary leave from room D (23:36:58) also left no away row.

### `7786529`: a kick that fails just before a host crash
- **Forcing the failure.** A real kick failure was forced without flooding the Lobby. In room G, the host ran the real kick path (`Session.RemovePlayerAsync`, then `RetryPendingRemovalAsync`) on a malformed identity, which the room service refuses.
  - The first try was against Cid's real id. The service returned success for a non-member, so that became a real ban. It is the "earlier real ban" below.
- **Sequence (local time):**
  - 00:19:20.9: pending, and exported as a ban (`bans=…,qa/invalid id`).
  - Retries failed at 00:19:22.18 and 00:19:24.41.
  - 00:19:24.4: the pending entry was removed, and the checkpoint upload was requested (the `7786529` change).
  - 00:19:37: checkpoint revision 23 was confirmed, with bans = Cid only.
  - 00:19:45: the host froze for 230 s.
  - 19:20:19 UTC: Ava was elected and restored.
- **Result.** Ava's restored bans = **Cid only**; `failedTargetBanned=False`.
- **Limit.** Upload timing (rate limits) meant I could not show that a checkpoint containing the pending ban was stored before the failure. What was verified: the final failure refreshed the checkpoint, and a real migration restored no ban for the failed target.

### Crashed host in the waiting room
- Room H: Hana (host) froze for 200 s at 00:41:21. Ava took over at 19:41:50 UTC.
- Ava showed `held_seats updated held=2`: Hana, plus Ben's earlier hold. She showed `away=Hana:scorer-1` and `heldSet=CVGWL` (Hana).
- Ben's hold ended at 19:42:43. Hana woke at 00:44:41 and stepped down.
- Before `2a37c55`, the same case in room G gave `held=0` after the restore.

### Clean 4-player match
- Room I (6JMGCF), private, max 4: Hana host; Ava, Ben and Cid. Default settings (3 rounds × 6 categories; my settings change did not apply, a driver slip).
- Round 1 was written by hand. Rounds 2 and 3 used a small in-editor auto-player that wrote answers, pressed Done and marked Review Done.
- 00:46:03 start → 00:53:04 final standings: **Hana, Ava, Ben, Cid all 180**, epoch 1, no away rows, `nptHeld=0`.
- From the room's creation to the end, none of the four logs has a disconnect, transport failure, host-loss or recovery entry, an exception, or a warning.

## Still open
- **The outsider can still briefly take a Lobby seat.**
  - Joiner side: the self-check plus the `NotInLobby` mapping now always shows "full" on the first attempt.
  - Host side: an outsider holds a Lobby seat for up to about 3 s (the grace) plus its own join time.
  - A held player who presses Rejoin in that window gets the service's "is full" and must press again. The automatic return retries by itself.
  - A seat that is never released would need an SDK rejoin that keeps membership.
- **Held seats under a Lobby outage.** If the host cannot publish `nptHeld`, the list can show a room as joinable. The join-time checks still refuse the outsider. Not forced live.
- **A kick while the target is away (offline).** The target's return is refused with "The host removed you from this room.", which also clears its offer. It sees the generic drop text until it tries to return. Not changed; not forced live.
- **Not forced live:**
  - a Rejoin record surviving a real app restart (the format and expiry are covered by the harness);
  - Android pause;
  - layouts.

  The Rejoin button was checked by its state (active, interactable, label), not by a screenshot, because `manage_camera` screenshots pause Play and kill Relay.
- **The kick-notice window is 60 s.** A kick whose service removal takes longer than that (retries over a very slow network) falls back to the old reading.
- **Conventions.** `SessionSystem` gained a "Held seats" region (~150 lines). The review suggested moving it into its own owned class, as was done for `RejoinStore`. Left in place to keep this change contained.

## Environment notes
- **MPPM clones and a deleted test driver.**
  - The clones' build lists still referenced `Assets/QaDriver/Editor/QaDriver.cs`, a temporary driver from an earlier session that was deleted outside Unity.
  - Their own recompiles failed with CS2001. This is what the "Player N failed to sync" dialogs were.
  - Workaround during the test: put a placeholder at that path, then delete it through the main editor's AssetDatabase at the end. Unity's asset system did the deletion; nothing else changed.
  - The clones may fail the same way on their next own recompile. A permanent fix is to restart the three players once: Window → Multiplayer Play Mode, untick and re-tick Players 2–4. I asked for full-screen control to do that and got no answer, so it is not done.
- **Final state.**
  - Main editor out of Play, on StandaloneWindows64.
  - `Profile.Name` = "Arham", `Profile.Face` = "^_^", `Profile.Color` = 3 restored and read back.
  - No `Rejoin.*` PlayerPrefs keys are left from the test players.
  - The untracked files (`.mcp.json`, `.vscode/`, `push_exclude_mcp.*`, `Specs/Issues/network-logs-2026-12-24/`) were not touched.

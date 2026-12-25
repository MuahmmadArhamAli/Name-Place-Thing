# Network, reconnect and host-recovery fixes (2026-12-24)

Branch `fix/network-remaining`, made from `fix/host-recovery-rejoin` (`a802c0b`). Seven commits, not pushed or merged:

| Commit | What |
| --- | --- |
| `f7b4011` | Main fix set (game-owned checkpoints, host-drop record, handover join retry, transfer catch, single rejoin identity, return slots, kick bans, chat, Leave/cancel, Low 18/19, M16, TransportProbe). Labelled WIP because it was committed before the restart; it compiled clean afterwards. |
| `e87453e` | No host-drop records while the host's own server is stopping. |
| `88ccd68`, `88e1253` | A player the room service drops is told so, with the join code, instead of "The host removed you". |
| `0f32663` | Join retry for the Lobby events failure (code 23000); no host-drop records right after the host's own stall. |
| `73e9586` | Narrow that retry to the events failure only (a malformed code is also `SessionError.Unknown`). |
| `1e41d58` | Keep a lost chat message through Reconnecting **and** Connecting (M20). |

Files: `SessionSystem.cs`, `BootstrapSystem.cs`, `MatchSystem.cs`, `RoundRules.cs`, `RoundReturnSlot.cs`, `ReviewSystem.cs`, `TransportProbe.cs`, `ISessionHandler.cs`, `ProjectSettings.asset` (Run In Background). Every commit compiles with 0 errors; the only warning is the pre-existing CS0414 `_transferAnnounced`.

Live testing: main editor + three MPPM clones (P2, P3, P4), Relay over DTLS, display kept awake. A host crash is a 120 s or 230 s `Thread.Sleep` on the host's main thread; times below are measured from the freeze. The Lobby elected a new host 25–43 s after every crash today (8 crashes).

**Final normal match on the last build (`1e41d58`):**
- 4 players, 3 rounds, default settings, 10:27:12–10:32:45.
- No disconnects, errors or upload failures.
- Final standings: `scorer-4:45 scorer-2:15 scorer-3:15 scorer-1:0`, epoch 1 throughout.

## Summary

| Issue | Status | Live evidence |
| --- | --- | --- |
| T1 early-crash gap | **Fixed** | 3/3 crashes 8–27 s after the last join kept the room (new host at +25/+43/+33 s, everyone back at +34/+52/+41 s). |
| Two-player rooms | **Fixed** | Host crash mid-round in a 2-player room: the other player took over at +41 s with the round intact. |
| Joining during a handover | **Fixed** (retry path not hit live) | A join 5 s after the election connected first try. The retry loop ran live (3 attempts, 3 s apart) on another failure. |
| `TransferHostAsync` catch | **Fixed** (code) | 2/2 voluntary transfers clean; the failure branch was not forced live. |
| Step-down leave retries on `SessionNotFound` | **Fixed** | 0 such retries in 7 woken-host step-downs. |
| N6 "Upload migration data failed" uncaught | **Fixed** | 0 in all logs; every upload failure is caught, logged and retried. |
| Former host rejoin (N5) | **Fixed** | 3/3 crashed hosts rejoined with their own identity and points (scorer-1 with 30 pts; one row each). |
| Rejoin identity (request 13) | **Fixed** | Voluntary rejoin 3/3, long rejoin and former-host rejoin all kept the identity; one standings row per player. |
| Kicked players stay banned | **Fixed** | Rejoin refused after the kick, after a voluntary transfer, and after a host crash. |
| M1 Done lost on return | **Fixed** | Returned after a 40 s drop as a new client id: `done=True`, tick-tick running, trigger remapped. |
| M5 seat taken while away | **Fixed** (code) | Not reproducible with four instances; see M5. |
| M8 host leave deletes room | **Already fixed** | H3 code: delete only when alone. |
| M11 transfer leaves `_busy` | **Fixed** (code) | See `TransferHostAsync`. |
| M14 storage limit failure | **Fixed** | Storage info refetched on every room/host change; no failure seen. |
| M16 background pause | **Fixed** (config + code) | `Application.runInBackground=True` live; Android pause not tested. |
| M20 chat lost in a drop | **Fixed** | First test lost the message silently; after `1e41d58` it is kept with "Your message wasn't sent…". |
| Low 11 pending kick lost on host change | **Fixed** | Bans survived a transfer and a crash. |
| Low 12 missing players at resume | **Fixed** | The new host held a return slot for the crashed host's identity. |
| Low 13 review rejoin | **Fixed** | Returned mid-Review into the category open then. |
| Low 17 busy/cancel states | **Fixed** (code) | Not driven live. |
| Low 18 server reason shown | **Fixed** (code) | Partly: refused rejoins show the host's reason. |
| Low 19 forbidden storage → host role check | **Fixed** | Woken hosts got `Forbidden (16403)`, checked their role and stepped down. |
| `TransportProbe` only in dev/Editor | **Fixed** (code) | Runs in the Editor; no release build was made. |
| New: dropped player told "host removed you" | **Fixed**, not re-verified live | See "New issues". |
| New: Lobby events error 23000 on join | **Fixed** | Seen twice; both passed on the next try. |

## Issues

### T1 early-crash gap — fixed
- **Root cause.** The SDK uploaded the first checkpoint only on its own timer, 30–40 s after the room filled. A crash before that lost the room.
- **Fix.** The game owns all checkpoint storage (`SessionSystem` region "Checkpoint storage"):
  - It uploads right after the recovery key is stored and after every peer admission (`RequestCheckpointUpload`), then every 5 s.
  - The SDK upload interval is set to one day, so its own loop never runs.
- **Live (3/3).**

| Run | Host | Freeze after last join | Checkpoint at freeze | Election | Everyone back |
| --- | --- | --- | --- | --- | --- |
| 1 | P2 | 27 s | rev 8 | +25 s | +34 s |
| 2 | P3 | 13 s | rev 7, 2.4 s old | +43 s | +52 s |
| 3 | P3 | 8 s | rev 4, 2.6 s old | +33 s | +41 s |

- **Note.** The new host's first upload is rate-limited (16429) almost every time, and the retry stores it.

### Two-player rooms — fixed
- **Root cause.** With no other member to confirm a host loss, the remaining player always treated it as its own outage and rejoined a dead host.
- **Fix.** The host records the players it drops in a member-visible room property, `nptHostDrops`. A client that times out checks it:
  - If the host recorded dropping this client, the outage was the client's own.
  - If the room service answers and there is no such record within 12 s, the host is gone.
  - Records are skipped for drops caused by the host's own shutdown or stall (`e87453e`, `0f32663`).
- **Live.**
  - P4 hosted P3 with round 1 running and was frozen at 09:42:01.
  - P3 timed out at +28 s and started the host-loss check.
  - The election came at +36 s, and P3 restored at epoch 2 in round 1 at +41 s.
  - P4 woke, stepped down and saw "You lost connection… Join again with code J8L9TT".

### Joining during a handover — fixed (retry not exercised live)
- **Root cause.** A join that reached the room while its host was changing found no NGO host. That failed at `ngo_connection` and showed "Couldn't find that room".
- **Fix.** `JoinWithHandoverRetryAsync` retries up to 3 times, 3 s apart, with "Couldn't reach the room yet. Joining again…". Leave stops it. A final failure says "That room is changing hosts right now…".
- **Live.**
  - The main editor joined 5 s after the election (10:21:34) and was admitted on the first attempt at 10:21:42, because the new host's NGO server was already up.
  - The retry loop itself ran live: three attempts, 3 s apart, at 09:49:46–55.

### `TransferHostAsync` catch (M11) — fixed
- **Root cause.** An exception after host status had already moved left `_busy` set and returned `true`.
- **Fix.**
  - If the room is gone, it returns false.
  - If host status moved but the paused checkpoint was confirmed, it finishes the transfer.
  - Otherwise it fails the wait with "The host changed before the match was saved."
- **Live.** Two clean transfers: 09:24:30 (checkpoint stored in 0.5 s, clients back in 13 s) and 09:52:55 (0.4 s, 9 s). The exception branch was not forced.

### Noise: step-down leave retries and N6 — fixed
- **Step-down.** `SessionNotFound` now completes the step-down. In 7 woken-host step-downs there were 0 retries, each finished in about 1 s.
- **N6.**
  - **Root cause.** The SDK's upload loop is `async void` and throws "Upload migration data failed" uncaught.
  - **Fix.** That loop never runs now. Game uploads catch every error: rate limits back off 30/60/120 s, other errors retry after 3 s, and Forbidden triggers a host-role check.
  - **Live.** All four logs contain no uncaught upload error. They contain 8 caught `RateLimited` and 3 caught `Forbidden` failures.

### Former host rejoin (N5) and rejoin identity (request 13) — fixed
- **Root cause.** A returning former host got a second identity, `…:after-host`, with zero points, so it had two standings rows.
- **Fix.** The former-host identity mapping is removed from `MatchSystem`, so every player keeps one identity and scorer key.
- **Live.**
  - Former host after a crash (3/3):

    | Rejoined | Who | Kept |
    | --- | --- | --- |
    | 09:21:13 | P3 | `scorer-1` (its original key) |
    | 09:29:37 | P3 | `scorer-1` with 30 pts in round 3 |
    | 10:01:29 | P3 | `scorer-3`, in FinalStandings |

    P4 also rejoined the two-player room as itself.
  - Voluntary rejoin (3/3):

    | Rejoined | Who | Kept |
    | --- | --- | --- |
    | 09:25:05 | main | `scorer-2` with 60 pts |
    | 09:53:28 | main | identity `confirmed_by_admission` |
    | 10:20:19 | P3 | `scorer-2` mid-round |

  - Every standings check showed one row per player.

### Kicked players stay banned (Low 11) — fixed
- **Root cause.** A kick still waiting for its Lobby removal was not carried into the checkpoint, so a new host forgot it.
- **Fix.** `CopyKickBans` includes pending removals. After a resume, the new host removes banned members, and banned identities get no return slot.
- **Live.**
  - The main editor kicked P2 at 09:52:15, and P2 saw "The host removed you from the room."
  - P2's rejoin was refused three times:
    - right after the kick (09:52:34);
    - after a voluntary transfer to P3 (09:53:31);
    - after P3 crashed and main took over (09:58:19).

### M1 Done kept on return — fixed
- **Root cause.** A returning player's slot restored the answers but not Writing Done or its time.
- **Fix.** `RoundReturnSlot` carries `WritingDone`/`DoneAt`, and `RoundRules.RestoreParticipant` restores them. The trigger is remapped to the returning client id.
- **Live.** The match used tick-tick at 120 s:
  - P3 marked Done at 10:18:26, starting tick-tick, and was frozen for 40 s.
  - It returned as client 2, and the host showed `done=True lock=True`, stage TickTick, `trigger=2`.
- **Note.** Done can only be set after the normal deadline with tick-tick on; the `Protected` stage covers the whole writing window.

### M5 seat held for a returning player — fixed (code only)
- **Fix.** `MatchSystem.AddPlayer` refuses when players plus reserved return slots reach the maximum.
- **Live.** Not reproduced. With four instances the room can't be full with a fifth player waiting. While a player is away, its Lobby membership still holds the seat. The guard matters in the few seconds a returning client has left the Lobby during Relay recovery.

### M8 — already fixed
`LeaveOrDeleteRoomAsync` (H3) deletes the room only when the host is alone. A host that leaves while not Connected leaves instead.

### M14 storage limit failure — fixed
- **Fix.** Storage info (`MaxSize`, signed URLs) is fetched lazily per room generation and refreshed every 60 s or near expiry. A failure is retried, not fatal.
- **Live.** No storage-info failure in any run.

### M16 background pause — fixed (Editor/desktop)
- **Fix.**
  - `runInBackground: 1` in ProjectSettings.
  - A host stores a fresh checkpoint on `OnApplicationPause(true)`.
  - The pause is recorded as connection trouble.
- **Live.** `Application.runInBackground=True`. Android was not tested.

### M20 chat lost in a drop — fixed
- **Live, first run.** P3 sent a message and froze for 50 s at 10:10:33. It came back with no error, no kept text, and the message never reached the host.
- **Root cause.** Relay recovery publishes Reconnecting and then Connecting, and the Connecting reset cleared the kept message.
- **Fix (`1e41d58`).** The message is kept through both.
- **Live retest.** 10:20:05 after a 40 s drop: `_rejectedChatText="QA M20 retest message"`, error "Your message wasn't sent because the connection dropped. Send it again."
- **Open.** A message whose reply was lost after delivery would be offered again and could be sent twice.

### Low 12 missing players at resume — fixed
- **Fix.** `ResumeRecovery` gives every non-banned missing player a return slot, with the deadline counted from the pause and the historical placeholder id.
- **Live.** After crash A (09:25:49), the new host P2 held a return slot for P3's identity (`xmf02…`), and P3 rejoined with its points.

### Low 13 review rejoin — fixed
- **Fix.** `ReviewSystem.RestoreParticipant` no longer requires the same category or an open state; it only requires the same round and an unlocked review.
- **Live.**
  - P3 was frozen 45 s at 10:13:14 during category `d0eb47`.
  - It came back as client 5 at 10:14:11 while category `1a553a` was open.
  - It is a participant there, and its answer shows as client 5.

### Low 17, 18, 19 — fixed
- **Low 17 (code).**
  - Leave cancels a join or return in progress and the retry wait.
  - Room refresh has its own flag and a 15 s timeout.
  - A connect waits for NGO shutdown.
  - A lobby created after cancel is left.
  - None of this was driven live.
- **Low 18 (code).** Host wait only without a server reason. Live, the refused rejoins showed the host's reason ("The host removed you from this room.").
- **Low 19.** On Forbidden from storage, the host refreshes and steps down if it is no longer host. Live: woken hosts logged `Forbidden (16403)` → `host_role` check → step-down (09:27:50, 10:00:55).

### `TransportProbe` — fixed (code)
`_enabled = Debug.isDebugBuild`, so it runs in the Editor and dev builds only. No release build was made to confirm it is silent there.

## New issues found and fixed during testing

1. **"The host removed you" after a long freeze.**
   - A former host frozen for 120 s woke, rejoined automatically, and about 140 s after the freeze the room service removed its stale membership. The game called that a kick.
   - The SDK stops NGO as part of the removal, so a kick's reason never reaches the client either.
   - Fix (`88e1253`): a removal within 200 s of this client's own connection trouble (frame stall over 10 s, app pause, any disconnect) says "The room dropped you after a long connection loss. Join again with code X". Other removals keep the kick message. Kicks still show the kick message (09:52:16).
   - **The final version was not re-verified on a woken host.** The run that exercised it (09:37:41) used the intermediate build and showed the raw transport text.
2. **Lobby events error 23000.**
   - A join can fail once in the SDK's Lobby events connection: `SessionError.Unknown`, "error when trying to connect to the … service for events".
   - It was reported as "Couldn't find that room". Seen twice (09:44:49 rejoin, 10:14:03 Relay recovery), and both passed on the next try.
   - Now retried like a handover. A malformed code (also `Unknown`, from the SDK's format check) still fails at once (`73e9586`).
3. **Host-drop noise.** A woken host logged `host_drops save_failed` (fixed in `e87453e`, `0f32663`; 0 since).

## Still open
- Live checks not done: M5 full-room case, Low 17, the `TransferHostAsync` exception branch, a join that hits the handover retry, Android pause, and the final service-removal message on a woken host.
- **Gameplay area (not changed here).** `RoundRules.ImportRecovery` sets `IsWritingLocked` from the snapshot, which includes the lock derived from Done. A migrated round can therefore keep Done players locked when "edit after Done" is on.
- **Merge.** `MatchSystem.cs`, `RoundRules.cs`, `ReviewSystem.cs`, `BootstrapSystem.cs` and `SessionSystem.cs` overlap with the gameplay and lobby branches.

## Test environment notes
- Clone P2, and later P4, lost their BootstrapSystem and NetworkManager in Play mode after a recompile. Their read-only asset database reported "out-of-date assets". Deactivating and reactivating the clone in Multiplayer Play Mode fixed it.
- Once, a compile landed during Play: the editor preference is "Recompile And Continue Playing". The main editor's BootstrapSystem then ignored all commands until Play was restarted. Leave a gap between compiling and entering Play.
- Launching Unity.exe directly (not through the Hub) showed "License revoked" dialogs. Reopening from the Hub fixed it.
- Per-instance logs for this report are in `Specs/Issues/network-logs-2026-12-24/` (untracked).

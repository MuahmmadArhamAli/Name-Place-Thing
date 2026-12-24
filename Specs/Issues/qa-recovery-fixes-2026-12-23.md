# Recovery fixes: host crash, long-offline rejoin, host transfer (2026-12-23)

Branch `fix/host-recovery-rejoin` (from `qa-fixes-merge` at `43d5942`), local commits only; final build `5153b3b`. Not pushed, not merged.
Main editor plus three MPPM virtual players, Unity 6000.0.68f1, NGO 2.14.0, Multiplayer Services 2.5.1, Relay over DTLS. All times UTC: Dec 23 18:28–20:00, and Dec 24 02:28–03:10 for the retest after the dashboard change ([below](#retest-after-the-dashboard-change-2026-12-24)).

Players: **Hana** = main editor, **Ava** = Player 2 (`mppm02b68f35`), **Ben** = Player 3 (`mppma5518436`), **Cid** = Player 4 (`mppmc32955e8`).

## Summary

| Problem | Result | Live runs |
| --- | --- | --- |
| **N1** host crash loses the room | **The room survives and the match carries on**, with roster, standings, phase and round intact. With the Lobby's "Disconnect Host Migration Time" now **10 s** on the dashboard, the election comes **26–37 s** after the crash, and everyone is playing again **35–46 s** after it. With the old 120 s value it took about 2½ minutes. The client wait is now 40 s (`5153b3b`). | Dec 24, 10 s setting: **3 of 3 pass** on `5153b3b` (three chained crashes in one match), plus 2 timing runs on `b26d5d5` (1 pass, 1 room lost to the early-crash edge case in [Still open](#still-open)). Dec 23, 120 s setting: 3 of 3 pass on `b26d5d5`; earlier builds 3 pass, 2 lost to bugs since fixed. |
| **N2** offline 15–60 s can't rejoin | **Fixed.** The player rejoins the same match, with the same scorer key, 6.5–7.3 s after coming back. | 15 s, 30 s, 45 s, 60 s: **4 of 4 pass** on the final rejoin path. One earlier 30 s run failed on an intermediate build (fixed in `dae4f27`). |
| **N3** voluntary transfer fails | **Fixed.** The transfer path no longer does a readback. | **8 of 8 pass**: lobby ×2, writing, review ×5. |
| **N4** the Lobby picks the successor | **Not changed.** After a crash the Lobby elects the successor and the game can't influence it. Voluntary transfers already pick the longest-present player. | — |
| Normal 4-player match | **Pass.** 3 rounds to `FinalStandings` (19:53:22–19:58:27). Standings identical on all four (60/55/40/25). 0 disconnects, 0 recoveries. | 1 |

## Root causes

### N1: host crash loses the room

1. **Clients left the room themselves.** When the host goes silent, each client's NGO reports `ProtocolTimeout` 30 s later (`DisconnectTimeoutMS` 30000 in `Bootstrap.unity`). `SessionSystem.HandleDisconnect` sent this to `RecoverRelayAsync`, whose first step (`ReturnToRoomAsync` → `ReleaseSessionAsync`) leaves the Lobby. All clients left, so the room emptied before any election.
2. **The Lobby elects only after its own timer.** According to Unity's docs ("Session configuration options"), *Disconnect Host Migration Time* and *Disconnect Removal Time* both default to 120 s. They're set per environment in the Unity Dashboard. Measured live, with clients kept waiting:

   | Run | Host frozen | `service_host_changed` | Delay |
   | --- | --- | --- | --- |
   | 0 | 18:33:30 (last packet 18:33:28) | 18:36:15 | **165 s** |
   | 1 | 19:01:29 | 19:03:53 | 144 s |
   | 2 | 19:13:18 | 19:15:52 | 154 s |
   | 3 | 19:25:22 | 19:27:52 | 150 s |
   | 4 | 19:30:02 | 19:32:25 | 143 s |
   | A | 19:39:27 | 19:41:53 | 146 s |
   | B | 19:44:05 | 19:46:23 | 138 s |
   | C | 19:47:53 | 19:50:13 | 140 s |

   - A client that stops its own NGO is itself removed about 140 s later (seen at 18:45:05). In a crash, clients stop 30 s after the host, so the election wins that race by about 30 s.
   - When NGO is stopped outside the session, the SDK leaves the client's `NetworkModule` in `Started`. A later host change therefore still runs `MigrateClientNetworkAsync` → `SessionMigrated`, which is why staying in the room works.
3. **"Is the host gone, or am I?"** My first version treated "the room service answers" as proof that the host had crashed. That was wrong. A client frozen for 30 s was dropped by a healthy host, timed out on it 30 s later, found the room reachable, and waited for an election that never came (18:43:33). The Lobby player model carries no connection state.
4. **Concurrent property saves put old recovery keys back (crash runs 1 and 4: room lost).** `IHostSession.SavePropertiesAsync` sends **every** cached property, not only the changed ones (`SessionHandler.SavePropertiesAsync`). Right after a takeover, the new host saves its new `nptRecoveryKey` (`PersistRecoveryKeyAsync`) and publishes the room status (`BootstrapSystem.cs:514` → `PublishRoomStatusAsync`) in the same moment.
   - If the status save carries the pre-takeover keys and lands second, the room keeps the old keys while the host seals checkpoints with its new one.
   - The next successor can't open any checkpoint. Run 4 evidence (Ava as successor): *"checkpoint epoch 3 revision 14 key 69027a48e26369b3; candidate keys efabf4d66d7d98c2, 0e98b504…"*, repeated after every refresh.
   - The failed successor then left. Each departure started another election, and the SDK's network migration failed in quick succession: `AllocationAlreadyExists` on Ben in run 1, and "NetworkManager is already connected" on Hana. The room was deleted.
5. **Returning former hosts weren't waited for (run 2).** `MatchSystem.ResumeRecovery` compared *gameplay* identities with Lobby ids; a former host's gameplay identity ends in `:after-host`. The new host resumed without the returning player, Cid. He stayed in the roster but lost his writing slot for the round; his saved answers were kept. A crashed former host would also not have been skipped as the previous host. This predates this branch.

### N2: offline for more than ~10 s can't rejoin

- After about 10 s offline, Relay drops the player's allocation. On return the client gets `allocation ID not found` → transport failure → `RecoverRelayAsync`.
- The retest showed a ghost membership:
  - The first rejoin's `JoinSessionByIdAsync` joined the Lobby, then failed to connect lobby events (`Error Code[23000]`).
  - The SDK does not roll back that Lobby join, and `ConnectAsync`'s recovery branch does no cleanup either, because `_session` was never assigned.
  - Every later join as a listed member goes through the SDK conflict resolver. That dereferences `player.Data.Keys` while `Data` is null (`WrappedLobbyService.cs:786`, `IsPlayerDataEqual`), giving an NRE → `SessionException [Unknown]`, then `SessionConflict` ("Couldn't find that room").
- Live on the fixed build, every long-offline rejoin found and removed a leftover membership (`stage=stale_membership event=removed`), even though `ReleaseSessionAsync` had "left" just before. So the leave alone does not clear the membership after an outage.

### N3: voluntary transfer fails about half the time

- `TransferHostAsync` waited until `ConfirmedRecoveryRevision` passed the pause revision, and only a readback (`GetHostMigrationDataAsync`) could set that. When a readback was rate-limited, it set a 30 s backoff (`RATE_LIMIT_BACKOFF_SECONDS`), longer than the 20 s window, so the transfer always failed. Readback is rate-limited in normal play too: it was rate-limited again in this session at 18:37:22 and 18:47:14.
- M10: clients waited the same 20 s as the host's budget, so a failed transfer's cancel could arrive after a client had already given up.

## What changed

| Commit | Change |
| --- | --- |
| `fc13f7b` | **N1:** a client whose host goes silent stays in the room and waits for the election (`BeginHostWait`) instead of leaving. A host change during any wait always leaves the full 20 s restore window. **N2:** before every join, remove this player's leftover Lobby membership: `LobbyService.RemovePlayerAsync` by room id, or on every `GetJoinedLobbiesAsync` room for join-by-code; not-found is ignored. `SessionConflict` gets its own message. The client's own return window goes from 20 to 60 s, and retries from every 0.65 s to every 2 s. **N3:** after pausing, the host uploads the match itself (`SetHostMigrationDataAsync`) and takes the service's success as the receipt, feeding the same bytes into `ConfirmStored`. Rate limits are retried after 1/2/4 s inside a 15 s budget. Readback is skipped during a transfer. Clients wait 25 s. |
| `17cd0f8` | Changes from an independent review. If a host-loss wait ends with no election, the client tries the normal rejoin. Generation and removal checks after the async check. `HOST_LOSS_WAIT_SECONDS` is set to 170 from the measurement. A transfer gives the SDK's post-pause upload a 1.5 s head start, and manual watchdog uploads pause during a transfer. Each room in the membership cleanup is caught separately. |
| `dae4f27` | **N1 discriminator.** A client that times out on its host writes `nptHostLost = <hostId>\|<unix s>` (Member visibility) into its own player data. It then waits up to 12 s for another member to report the same host (no older than 60 s), or for the Lobby to elect. If confirmed, it waits for the election. If not confirmed, or if the write fails, the outage was its own and it rejoins normally. |
| `d88aced` | A successor whose keys don't match refreshes and retries once a second until its wait ends, instead of failing at once and triggering a re-election. The rejection message names the key ids (this is what exposed cause 4). |
| `192718b` | `MatchSystem.ResumeRecovery` strips `:after-host` before comparing with `previousHost` and with Lobby membership. |
| `b26d5d5` | Every game-side property save (room status, recovery key, host transfer) goes through `SaveHostPropertiesAsync`. Saves run one at a time, and each one re-asserts the key pair this host chose. |
| `5153b3b` | `HOST_LOSS_WAIT_SECONDS` 170 → 40, for the dashboard's 10 s *Disconnect Host Migration Time* (see the Dec 24 retest). |

Files changed (all in `Assets/Game/`):
- `Session/Core/SessionSystem.cs`
- `Session/Interfaces/ISessionHandler.cs`: adds `RecoveryKeyUnavailable`.
- `Recovery/Core/RecoverySystem.cs`: adds `SealingKeyUnavailable` and key-id diagnostics.
- `Bootstrap/Core/BootstrapSystem.cs`: one property.
- `Match/Core/MatchSystem.cs`: adds `ServiceIdentity`.

`TransportProbe` is unchanged. Each commit compiled with no errors in the main editor and in all three clones.

## Retest results

How it was run:
- **Crash:** the host's main thread was frozen with `Thread.Sleep(230 s)` from `EditorApplication.delayCall`. From the outside this looks like a killed process: no packets, Relay drops the host after its TTL. It also spares the main editor the 7-minute MPPM relaunch block the retest hit when it killed a clone.
- **Offline:** the client's main thread was frozen for 15–60 s.
- **Logs:** each instance's log was captured to a file (MCP-bridge noise and the Relay "not connected" spam dropped). They're in `Specs/Issues/recovery-logs-2026-12-23/` (untracked, one folder per build; see its README). The key lines are quoted below.

### N1: host crash

| # | Build | Phase | Host → successor | Clients confirmed loss | Election | Restored + re-admitted | Result |
| --- | --- | --- | --- | --- | --- | --- | --- |
Times are measured from the freeze.

| # | Build | Phase | Host → successor | Clients confirmed loss (after their timeout) | Election | All re-admitted | Result |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 0 | `fc13f7b` (client wait raised to 240 s to measure) | lobby | Ava → Ben | n/a | +165 s | +177 s | room kept (measurement) |
| 1 | `dae4f27` | writing R2 | Ava → Cid → Ben → Hana | 0.4–2.7 s | +144 s | — | **room lost**: key mismatch (cause 4), then a re-election cascade |
| 2 | `d88aced` | writing R1 | Ava → Ben | 0.8–3.1 s | +154 s | +166 s | room kept; Cid lost his round slot (cause 5) |
| 3 | `192718b` | review R2 | Ava → Cid (former host) | 0.8–3.2 s | +150 s | +163 s | **pass**: standings 60/55/40/25 unchanged, epoch 2 → 3 |
| 4 | `192718b` | review R2 | Cid → Ava | 0.4–2.8 s | +143 s | — | **room lost**: key mismatch again (cause 4, now with key ids) |
| A | **`b26d5d5`** | writing R2 | Cid → Hana | 1.0–3.2 s | +146 s | +158 s | **pass**: room key = sealing key (`d4e361de…`), standings unchanged, epoch 1 → 2 |
| B | **`b26d5d5`** | review R2 | Ava (host after transfer 7) → Cid | 0.4–2.7 s | +138 s | +149 s | **pass**: opened Ava's post-transfer key, epoch 3 → 4 |
| C | **`b26d5d5`** | review R3 | Cid → Hana | 0.5–2.7 s | +140 s | +150 s | **pass**: epoch 4 → 5, standings unchanged through 5 epochs |

Evidence, run C:
```
CID  19:47:53.599 QA freeze start 230s (host crash sim C)
HANA 19:48:21.065 stage=host_loss event=check_started
HANA 19:48:21.541 stage=host_loss event=confirmed_by_peer
BEN  19:48:23.769 stage=host_loss event=confirmed_by_peer
HANA 19:50:13.651 stage=host_migration event=service_host_changed
HANA 19:50:19.133 stage=host_migration event=network_rebound
BEN  19:50:23.462 stage=host_migration event=snapshot_admitted
HANA 19:50:24.229 stage=recovery_key event=stored
```
Final state on Hana: `Connected host=True epoch=5 phase=Review round=3 standings=scorer-2:60 scorer-1:55 scorer-3:40 scorer-4:25`, which is the same as before crash A.

Every frozen former host behaved correctly when it woke:
- Its upload was refused because it was no longer the Lobby host.
- It stepped down with "You lost connection, so another player is now the host. Join again with code …".
- It rejoined with a new identity.

### N2: offline then rejoin

| # | Build | Offline | Phase | What happened | Back in | Result |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | `17cd0f8` | 15 s | lobby | no disconnect at all: the allocation and NGO's 30 s timeout both held | — | pass (nothing to recover) |
| 2a | `17cd0f8` | 30 s | lobby | the allocation survived, the host dropped Cid, and Cid timed out 30 s later → host-loss wait (cause 3) → removed by the Lobby at 18:45:05 | — | **fail** → fixed in `dae4f27` |
| 2 | `dae4f27` | 30 s | lobby | `allocation ID not found` → rejoin → `stale_membership event=removed` | 6.5 s | **pass** |
| 3 | `dae4f27` | 45 s | lobby | same | 7.3 s | **pass** |
| 4 | `dae4f27` | 60 s (+3) | writing R1 | same; back as `scorer-3` in round 1 | 7.0 s | **pass** |

The rejoin path didn't change after `dae4f27`. The final build's own changes touch the host-loss check, restore and property saves, not the client rejoin.

Evidence, run 4:
```
CID 18:56:56.293 QA freeze end
CID 18:56:57.980 stage=relay_recovery event=started source=ngo_transport_failure graceSeconds=60
CID 18:56:58.990 stage=stale_membership event=removed
CID 18:57:04.980 stage=attempt event=connected
CID 18:57:04.995 stage=relay_recovery event=admitted sinceDetectionMs=7015.3
```
- Cid came back 43 s after the host dropped him. That's past the host's 20 s round-return slot (`ROUND_RETURN_SECONDS`), so he sat out the rest of that round's writing. His saved answers were kept.
- This is the existing return-slot rule, not N2. The retest calls it M5.

### N3: voluntary transfer

| # | Build | Phase | From → to | Checkpoint stored | Host changed | Clients re-admitted | Result |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | `dae4f27` | writing R1 | Ava → Ben | +3.0 s (1 upload, rev 75 > paused 73) | +3.3 s | +13.5 s | pass |
| 2 | `dae4f27` | review R1 | Ben → Cid | +0.5 s | +1.0 s | +9.6 s | pass |
| 3 | `dae4f27` | review R1 | Cid → Hana | +2.0 s | +2.3 s | +12.1 s | pass |
| 4 | `dae4f27` | review R1 | Hana → Ava | +4.7 s | +5.1 s | +13.4 s | pass |
| 5 | `d88aced` | lobby | Cid → Ava | +3.9 s | +4.3 s | +13.2 s | pass |
| 6 | `192718b` | lobby | Cid → Ava | +1.9 s | +2.2 s | +12.4 s | pass |
| 7 | **`b26d5d5`** | review R2 | Hana → Ava | +6.5 s | +6.8 s | +15.7 s | pass |
| 8 | **`b26d5d5`** | review R3 (manual-upload mode) | Hana → Ben | +0.6 s | +0.9 s | +7.3 s | pass |

- Every transfer needed exactly one upload, and no client hit its 25 s wait.
- During the session, readback was still rate-limited (18:37:22, 18:47:14), but it no longer affects transfers.

## Retest after the dashboard change (2026-12-24)

The Lobby Config page now shows *Disconnect Host Migration Time* **10 s**, *Disconnect Removal Time* 2 m and *Active Lifespan* 30 s, last updated Dec 24 07:26 (local, UTC+5) = 02:26 UTC. That is after all the Dec 23 runs. I didn't change the dashboard.

- **Which environment:** the game sets no services environment (no `SetEnvironmentName`), so it uses the project's default, `production`. The measured elections below match a 10 s setting, so that's the environment that was changed.
- **Cid's editor (Player 4) was unusable.** From 02:33 it was blocked by the known modal "Opening file failed … `Preferences/Overlays/CanvasesSaveData.asset`" (in its `Editor.log`), which needs a click on Try Again. Computer-use access to clear it timed out, so these runs use three players: Ava, Ben, Hana. Two clients are enough for the host-loss confirmation.
- **Method:** the same as before: host frozen with `Thread.Sleep`, times measured from the freeze.

Election timing with the 10 s setting:

| Run | Build | Host frozen | `service_host_changed` | Election after | Everyone back after | Result |
| --- | --- | --- | --- | --- | --- | --- |
| T1 | `b26d5d5` (wait 170 s) | 02:44:35 (Ava) | 02:45:04.8 | **29.5 s** | — | **room lost**: crash 15 s after the joins, before any checkpoint existed (see Still open) |
| T2 | `b26d5d5` (wait 170 s) | 02:49:56 (Ben) | 02:50:25.9 | **30.0 s** | 38.8 s | pass |
| F1 | **`5153b3b`** (wait 40 s) | 03:00:54 (Ava), round-1 scoreboard | 03:01:25.8 | **31.0 s** | 41.1 s | **pass**: standings 60/35/25 unchanged, epoch 1 → 2 |
| F2 | **`5153b3b`** | 03:04:31 (Ben), round 3 writing | 03:05:08.0 | **36.8 s** | 45.6 s | **pass**: epoch 2 → 3, standings unchanged |
| F3 | **`5153b3b`** | 03:08:06 (Ava), round 4 review | 03:08:31.9 | **25.6 s** | 35.0 s | **pass**: epoch 3 → 4, play continued into round 5, standings unchanged |

- **Timing:** the election lands within a few seconds of the clients' own 30 s transport timeout. Twice it came before it (T1 at 29.5 s, F3 at 25.6 s), and then the clients skip the confirmation and go straight to the takeover. At most it came 6.8 s after (F2). The 40 s wait starts at that timeout, so it has at least 30 s of margin over anything measured.
- **It follows the 10 s setting,** not *Active Lifespan* (30 s, which concerns heartbeats and doesn't move the host) or *Disconnect Removal Time* (2 m). With 120 s, elections took 138–165 s; with 10 s they take 26–37 s. Both are about the setting plus 16–45 s of Relay disconnect detection.
- **"Takes over within the grace window" is now met in practice:** the new host restores and re-admits everyone 35–46 s after the crash. That's 5–16 s after the clients notice the loss, and the restore always had at least 20 s left on the clock.

Evidence, F2:
```
BEN  03:04:31.280 QA freeze start 120s (fast crash 2)
AVA  03:04:59.575 stage=host_loss event=check_started
HANA 03:05:00.620 stage=host_loss event=confirmed_by_peer
AVA  03:05:02.297 stage=host_loss event=confirmed_by_peer
HANA 03:05:08.039 stage=host_migration event=service_host_changed
AVA  03:05:12.609 stage=host_migration event=network_rebound
HANA 03:05:16.866 stage=host_migration event=snapshot_admitted
AVA  03:05:17.450 stage=recovery_key event=stored
```
Logs: `Specs/Issues/recovery-logs-2026-12-23/run7-timing/` and `run8-fast/`.

## Still open

1. **The election time depends on the dashboard.** `HOST_LOSS_WAIT_SECONDS = 40` fits a 10 s *Disconnect Host Migration Time*. If that setting goes back up (or another environment keeps 120 s), clients give up before the election, so the wait must be raised with it (about the setting + 60 s). Consider making it configurable instead of a constant.
1b. **A crash before the first checkpoint exists loses the room (T1).**
   - The SDK's first upload in a room fails as soon as a second player joins (`Upload migration data failed` at 02:44:13, and again at 02:48:31 on the next join). The watchdog only switches to manual uploads after 25 s.
   - A host that dies within roughly 30–40 s of the first join therefore leaves nothing to restore. The successor logs "No complete recovery checkpoint was downloaded", gives up, and the room ends.
   - With fast elections this window now matters. A fix would be to upload a checkpoint right after each admission instead of waiting for the SDK loop, or to let a successor start a fresh lobby from its own roster when no checkpoint exists and the match hadn't started.
2. **Two-player rooms:** with no other member to confirm a host crash, the remaining player treats it as their own outage and rejoins, which fails because the host is dead. A two-player room is still lost on a host crash.
3. **The client's own outage that looks like a crash:** if two clients lose their own links at the same time and both come back reachable, they confirm each other and wait up to 40 s before falling back to a rejoin. This is unlikely, and it recovers.
4. **N4 is unchanged.** The Lobby elects after a crash: across 13 crashes it picked Ben, Cid, Ben, Cid, Ava, Hana, Cid, Hana (Dec 23) and Ben, Hana, Ben, Ava, Ben (Dec 24), with no consistent "longest present" or "newest" pattern. Step-down and crash successors can't be chosen by the game.
5. **Cause 4 (key race) is fixed for the game's own saves.** The SDK's internal `SavePropertiesAsync` during network migration runs before the new key exists, so it can't overwrite it. I found no other writer.
6. **Noise and smaller items** (not fixed):
   - An old host that wakes after its room was deleted retries its step-down leave on `SessionNotFound` every 2 s until its 20 s deadline.
   - A user join that hits a host mid-handover shows "Couldn't find that room" (seen at 18:58:42); the room exists.
   - Every new host still logs the uncaught `SessionException: Upload migration data failed` from the SDK loop (N6); the H2 watchdog takes over 25 s later.
   - A pre-existing `TransferHostAsync` catch returns `true` and leaves `_busy` set if host status is lost mid-transfer.

## State left behind

- Play mode exited. The main editor stays on StandaloneWindows64.
- The profile (`Arham` / `^_^` / 3) was never changed.
- `keep_display_on.ps1` was stopped.
- Cid's editor (Player 4) is still blocked by the "Opening file failed … CanvasesSaveData.asset" dialog. Click Try Again (or restart that virtual player) before the next multi-player test.
- This report is committed. Its logs folder is left untracked, like the retest's.
- Untracked files (`.mcp.json`, `.vscode/`, `push_exclude_mcp.*`, the retest report, logs and screenshots) were left alone and not committed.

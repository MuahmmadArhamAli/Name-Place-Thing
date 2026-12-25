# QA test report: Name Place Thing (2026-12-23)

## Summary

This pass tested the game end to end with the main editor as host plus the three Multiplayer Play Mode (MPPM) virtual players. Each instance was driven through Unity MCP. The same pass included a code review of every gameplay system.

- **Live multiplayer was too unstable to finish a clean 4-player match.** Clients dropped every 1–3 minutes, several times at the moment the match started. I restarted Play mode and the instances twice. As you asked, the rule systems were then tested on one instance with mock players, and every screen was rendered with mock data.
- **Two Critical scoring bugs were reproduced in the real project code.** Scoring can freeze the host forever, and it can award fewer points than the best possible total.
- **The "read-only assets" messages on the virtual players are fixed.** See [Setup changes made during testing](#setup-changes-made-during-testing). You need to switch the build target back to Android before the next APK build.
- **No game code was changed.**

Evidence labels used below:

| Label | Meaning |
| --- | --- |
| **Live** | Seen while playing on the four editor instances |
| **Mock** | Reproduced on one instance by calling the game's own C# systems with mock players |
| **Code** | Found by reading the code; not reproduced at runtime |
| **Suspected** | Depends on service behaviour that could not be observed here |

Counts: 3 Critical, 7 High, 21 Medium, 20 Low.

---

## Setup changes made during testing

1. **Build target switched from Android to Windows (StandaloneWindows64) in the main editor.**
   - This was the cause of the "Asset Database is set to Read Only, but it has found out-of-date assets" messages. The main editor was on Android (left over from the APK milestone) while the virtual players run as Windows. The clones are read-only, so they cannot import the Windows versions of textures.
   - As a result, every virtual player rendered the UI with **no sprites**: no backgrounds, cards or buttons, and avatar heads drawn as dark boxes (see `screenshots/live-clone-missing-art.png`). After the switch, all three clones load the art.
   - **Switch back to Android (File → Build Profiles) before building the APK.** For future MPPM sessions, keep the main editor on the Windows target.
2. **Your saved profile was restored** to `Arham` / `^_^` / colour 3. MPPM instances share PlayerPrefs, so the test profiles overwrote it during testing.
3. Screenshots are in `Specs/Issues/screenshots/`.

---

## Critical

### C1. Scoring can loop forever and freeze the host
- **Evidence:** Mock. The real `ScoringSystem` never returned for this input, and 2 of 300 random small rounds also hung.
- **Where:** `Assets/Game/Scoring/Core/ScoringSystem.cs:180-214` (`FlowSolver.Solve`).
- **Repro:** One category, letter B, five players:
  - p0 {Bc}
  - p1 {Ba, Bd}
  - p2 {Bb, Bc, Bd}
  - p3 {Ba, Bb, Bc}
  - p4 {Bc, Bd}

  `AwardLockedCategory` never returns.
- **Cause:**
  - Dijkstra breaks as soon as it reaches the sink (line 193).
  - It then adds `distance` to the potential of every *reached* node, including nodes that were never settled (line 208).
  - That produces negative reduced costs, so already-settled nodes get re-relaxed and their parent pointers form a cycle.
  - The augment walk at line 209 then loops forever.
- **Impact:** This runs on the host's main thread when a review category locks. The host freezes and the match hangs for everyone. Realistic overlapping answer lists are enough to trigger it.

### C2. Scoring does not maximise the group total
- **Evidence:** Mock. The real code scored 20 where 25 was possible. Against brute force, 11 of 300 random small rounds came out below the best total.
- **Where:** `ScoringSystem.cs:150-157`.
- **Repro:** Letter B, players a{Ball, Bat}, b{Ball}, c{Bat}, d{Bat}.
  - The game picks a→Ball, b→Ball, c→Bat, d→Bat, which gives **20**.
  - The best assignment is a→Bat, b→Ball (unique), c→Bat, d→Bat, which gives **25**.
- **Cause:** Each word's sink edges are worth 10 for the first picker and 5 for each extra picker. So a word chosen by k ≥ 2 players is valued at 5k+5, but it really scores 5k. The real value per word (10, 10, 15, 20, …) is not concave, so a min-cost-flow on this graph can't model it. Changing the edge costs won't fix it; it needs a different exact method.
- **Spec:** Rule 5: select at most one answer per player per category "to maximize total group points".
- **Performance note:** 20 players with 400 answers scored in 9 ms, so speed is fine.

### C3. Clients keep disconnecting during live play, including at match start
- **Evidence:** Live, across three separate Play sessions.
- **What happened:**
  - Virtual players dropped with `ProtocolTimeout` or `ngo_transport_failure`, then auto-reconnected, every 1–3 minutes.
  - When nobody touched any instance for 2 minutes, NGO client ids still changed from `0,5,6,7,8` to `0,7,8,9`.
  - Several drops happened exactly when the host pressed Start: Ava and Cid both failed within a second of each other in run 2, and Ava again in run 3.
  - On the host, reconnecting players show `replacedPreviousConnection=true`. So the clients stopped hearing from the host while the host still considered them connected. That points to traffic from host to client stalling.
- **Consequences seen:**
  - In run 2, round 1 was played by the host alone. The other three had dropped at start and came back as spectators, so their answers were never received.
  - Answers typed shortly before a drop or near the deadline were missing from review. Ava's answers, sent about 3 s before the lock, were missing.
- **Ruled out:**
  - **Editor stalls:** a frame-gap monitor recorded a worst gap of 0.04 s on the host and 0.11 s on a clone while drops kept happening.
  - **Message size:** a 15 KB snapshot (20 categories with maximum-length text) reached the client intact, so NGO fragments large messages correctly.
  - **My tooling:** drops also happened while no MCP commands were being sent.
- **Next steps:**
  - Reproduce with two standalone Windows builds, and on Android devices, to see whether this is limited to MPPM or the Editor.
  - Log `UnityTransport` send-queue and reliable-window errors on the host.
  - Try UDP instead of WSS for Relay on PC.

---

## High

### H1. Players are kicked out with "Room identity verification failed: request_rate_limited"
- **Evidence:** Live, three times.
- **What happens:** When three players joined within about 10 s, or several reconnected at once, a Lobby call during identity verification was rate-limited. The game then disconnected the player with that message and did not retry.
  - Seen twice on a first join (Ben in run 2; Ava's reconnect in run 2).
  - Seen once while auto-reconnecting.
- **Where:** `SessionSystem.cs:~500` (a `session.RefreshAsync()` call for every identity proof) and `BootstrapSystem.cs:636-639` (rejects the peer on failure).
- **Fix direction:** Retry with backoff before rejecting. The same thing will happen when all peers re-verify at once after a host migration.

### H2. Recovery checkpoint upload throws, and may stop for the rest of the room
- **Evidence:** Live, plus Code.
  - The original host logged `SessionException: Upload migration data failed` from `HostMigrationHandler.UploadHostData`.
  - In the code, `RecoverySystem.Generate()` (`RecoverySystem.cs:56,86`) returns an **empty** byte array whenever it can't capture yet: no earlier checkpoint, or the storage limit hasn't been read. The SDK rejects empty data with an exception.
  - According to the session reviewer, the SDK's upload loop never reschedules after that exception. That part comes from reading the SDK; I did not confirm it at runtime.
- **Impact:** If uploads stop, no fresh checkpoint exists. Host migration after a crash, and any later voluntary host transfer, cannot restore the match. This is worse on a successor host, which always starts with no checkpoint.
- **Fix direction:** Never hand an empty array to the SDK. Skip that upload, or always have a valid checkpoint ready.

### H3. A host whose network drops (app still open) deletes the room for everyone
- **Evidence:** Code.
- **Where:** `SessionSystem.cs:984-988, 915-923, 762`.
- **What happens:**
  - The host goes into a 20 s wait, but nothing restarts its network or lets the service elect someone else.
  - After 20 s, `FailHostWait` → `ReleaseRoomAsync` calls `DeleteAsync()`, which deletes the lobby.
- **Spec:** "If the host doesn't return in 20 s, the longest-present connected player becomes host."
- **Not verified live** because the connection instability (C3) prevented a migration test.

### H4. Crash takeover compares clocks from two devices and depends on how fast the service elects a host (Suspected)
- **Where:** `RecoverySystem.cs:126-142` (freshness gate at line 135).
- **What happens:** The old host's capture time is compared with the new host's own `UtcNow`. A 1–3 s clock difference between phones, or a Lobby election slower than about 10 s, makes a good checkpoint look stale. Takeover then fails and the room is deleted.
- **Testing note:** Testing on one machine hides both problems.

### H5. Every player's unrevealed answers are stored as plain JSON in Lobby migration storage (Suspected)
- **Where:** `RecoverySystem.cs:57-75`, `BootstrapSystem.cs:736-743`.
- **Risk:** Any lobby member can call `GetMigrationDataInfoAsync`. If the service doesn't restrict the read URL to the host, a modified client could read everyone's drafts during Writing.
- **To settle it:** Download the migration data from a non-host member. If it works, encrypt the answer part of the checkpoint.

### H6. A tick-tick round hangs forever when no round participant is left
- **Evidence:** Mock. `RoundRules` with every participant removed stays in `WaitingForDone` with no deadline, no matter how much time passes.
- **Where:** `RoundRules.Advance` (`RoundRules.cs:64-80`) and `MatchSystem.AdvanceMatch` (around lines 878-893).
- **How it happens in play:**
  - The original participants leave, but late joiners remain. For example, host migration hands the match to a spectator.
  - Nobody can press Done or vote, so the round never ends.

### H7. Scores are committed before the category result is published (Suspected)
- **Where:** `ScoringSystem.cs:80-89`, called from `BootstrapSystem.cs:378`.
- **What happens:** If publishing then fails, the points still count but the category result is never shown.
- **Related (Suspected):** A publish failure also leaves the match stuck in ReviewComplete, because there is no retry path. See the match reviewer's L10.

---

## Medium

### Gameplay rules

**M1. A player who reconnects loses Writing Done.**
- **Evidence:** Mock.
- **Where:** The return slot stores only the writing lock (`MatchSystem.cs:204-205`). `RoundRules.RestoreParticipant` creates the player with `Done = false`.
- **Effect:** With tick-tick on, if that player was the only one Done, tick-tick never starts when normal time ends; the round waits indefinitely. If the player is locked, pressing Done again reports success and changes nothing (`RoundRules.cs:147`).

**M2. Answers are not limited to A–Z.**
- **Evidence:** Live and Mock.
- **What happens:** `G123`, `A😀` and `Aß` are all accepted. Live, Ben's `G123` scored **10 points**.
- **Where:** `AnswerParser.cs:22-28` checks only the first letter.
- **Also:** `Trim()` removes tabs and non-breaking spaces, while the spec says to trim only spaces.
- **Ruled out:** The reviewer's dotless-ı concern. `ıstanbul` is correctly rejected for I.

**M3. One invalid line discards the whole category, and the player can't press Done.**
- **Evidence:** Mock and Code.
- **What happens:**
  - `AnswerParser.TryParse("Greg\nfuck", "G")` rejects the entire category.
  - `DraftSystem` then stops sending it, so the server keeps the last valid version or nothing.
  - `_doneRequested` is cleared, so Done is blocked until the player fixes it.
- **Effect:** If the round locks first, every answer in that category is lost; live, Cid's whole "Name" category was missing.
- **Fix direction:** Consider ignoring or flagging only the bad line.

**M4. Rejoining after the 20 s grace, or after leaving voluntarily, restores the old identity and points.**
- **Evidence:** Code.
- **Where:** `MatchSystem.AddPlayer` 242-253. Only a former host gets a new identity.
- **Spec:** Request 10 says such a player comes back with a new identity and no points.

**M5. A returning player can be refused as "room full" during their 20 s window.**
- **Evidence:** Code.
- **Where:** The seat is freed as soon as the player disconnects (`RemovePlayer` 189-191), and nothing reserves it.

**M6. The handoff from writing lock to review runs once, with no retry (Suspected).**
- **Where:** `MatchSystem.SynchronizeRound` 1100-1103.
- **Effect:** If `OnWritingLocked` returns early, the match stays in WritingLocked for good.

### Session and host migration

**M7. The public room list shows "Round 1" for the whole match and never returns to Waiting.**
- **Evidence:** Code, verified.
- **Where:** `BootstrapSystem.PublishOngoing` runs only while `!_publishedOngoing` (lines 318 and 478), and `PublishRoomStatusAsync(false, …)` is never called.

**M8. A host who taps Leave while not Connected deletes the room instead of transferring it.**
- **Evidence:** Code.
- **Where:** `BootstrapSystem.cs:116-129`.
- **Example:** The host is in its own "waiting" state after a network blip and taps Leave.

**M9. Host Leave can silently do nothing, or fail repeatedly and pause everyone for 20 s each time.**
- **Evidence:** Code.
- **What happens:** If `TransferHostAsync` returns false immediately, there's no message and no fallback to a plain leave.

**M10. Clients' 20 s wait during a voluntary host transfer can run out before the host hands over.**
- **Evidence:** Code.
- **Where:** `SessionSystem.cs:623, 674, 871`.

**M11. The old host can stay stuck on "transferring" if the host-change save throws after the service applied it (Suspected).**
- **Where:** `SessionSystem.cs:639-667`.

**M12. A client doing its own reconnect leaves the lobby first.**
- **Evidence:** Code.
- **What happens:** It can lose its seat. If the host changed in the meantime, it is told "The host left the game."

**M13. A host crash that clients see as a ProtocolTimeout starts client reconnect instead of "waiting for host" (Suspected).**
- **Where:** `SessionSystem.cs:990-1001`.

**M14. A new host whose single storage-limit read fails never produces another checkpoint.**
- **Evidence:** Code.
- **Where:** `SessionSystem.cs:942-961`.

**M15. After a crash, the new host is whoever the Lobby service elects, not the longest-present connected player.**
- **Evidence:** Code.
- **Where:** `SessionSystem.cs:829-841`.

### Platform

**M16. Run In Background is off, and the game has no pause or focus handling.**
- **Evidence:** Code and settings.
- **Where:** `PlayerSettings.runInBackground = false`.
- **Effect on PC:** If the host alt-tabs or minimises, the game loop stops, every client hits the 30 s transport timeout, and the room goes into recovery.
- **Effect on Android:** A host taking a phone call has the same effect. The recovery path is the H2/H3/H4 path above.

### UI (rendered with mock data on the host)

**M17. Totals with 4 digits wrap onto two lines on the scoreboard and final results.**
- **Evidence:** Mock.
- **Detail:** `9999` is drawn as `999` over `9`. Totals can exceed 999 in long matches (26 rounds × up to 20 categories × 10). See `screenshots/mock-scores.png` and `mock-final.png`.

**M18. A 10-character name such as "WWWWWWWWWW" shows as only "…" in score rows.**
- **Evidence:** Mock.
- **Detail:** The name column is too narrow for the widest allowed names. See `screenshots/mock-scores.png`.

**M19. Long answers overflow their review row and draw over the next row.**
- **Evidence:** Mock.
- **Detail:** Answers can be up to 256 characters. See the "Quuuu…" text over the "Quiz 1" row in `screenshots/mock-review.png`.

### Live observations

**M20. A chat message sent during a reconnect is silently lost.**
- **Evidence:** Live.
- **What happened:** Cid sent chat while his connection was dropping. The host never received it, and Cid's `_sendingChatText` was cleared with no error shown.

**M21. Ready is cleared for every player whenever anyone joins or reconnects.**
- **Evidence:** Live and Code.
- **What happened:** All players, including the host, were un-readied several times by reconnects. With the unstable connection (C3), getting all four Ready at once took several attempts.
- **Where:** `MatchSystem.AddPlayer` 263-264. `UpdateSettings` also clears Ready even when nothing changed.

---

## Low

1. **The swear filter misses plurals and suffixes.**
   - Evidence: Live and Mock.
   - `shits` was not masked in live chat, and `fucked` was not masked either.
   - Where: `VulgarWordMask.cs:76-77`.
2. **Display name not applied on first join (seen once).**
   - Evidence: Live.
   - Cid was shown as "Player" until he reconnected, even though his profile had been saved before joining.
3. **A category with no answers still waits for the full review timer.**
   - Evidence: Mock.
   - "Nobody answered this one" is shown for the whole review time unless every reviewer marks Done.
4. **The match continues with a single player, and that player's answers can never be ruled invalid.**
   - Evidence: Mock and Code.
   - `EligibleOthers = 0` means the answer is always valid. This needs a product decision: end the match, or pause until there are 2 players.
5. **Category names keep raw rich-text tags.**
   - Evidence: Live.
   - The UI escapes `<`, so a name like `<b>Colour</b>` is shown as `‹b›Colour‹/b›`. Strip tags at validation, as player names already do (`LobbyRules`).
6. **The waiting room shows only one player row above the fold.**
   - Evidence: Mock.
   - On a 1140 px tall portrait screen, the other 19 players need scrolling past the room-code card. See `screenshots/mock-lobby.png`.
7. **The "Waiting for the host" overlay sits on top of the main menu, not the game screen.**
   - Evidence: Mock.
   - Players lose sight of the round while waiting. See `screenshots/mock-waiting-host.png`.
8. **A shared answer is shown in another player's capitalisation.**
   - Evidence: Code.
   - Where: `ScoringSystem.cs:38-48`.
9. **The host can't kick a player who is inside their 20 s reconnect window.**
   - Evidence: Code.
   - Where: `MatchSystem.KickRpc` needs the player in the roster.
10. **A pending kick has side effects.**
    - Evidence: Code.
    - The target's votes and Done flag are frozen and still counted.
    - Ready is blocked for everyone, with the wrong error message.
    - The target can be left out of the next round.
    - Where: `MatchSystem.cs:556, 611-616`.
11. **Pending kicks are lost on host migration.**
    - Evidence: Code.
    - Where: `ExportRecovery` does not export `_pendingKicks`.
12. **Players missing when host recovery resumes get no return slot.**
    - Evidence: Code.
    - Where: `MatchSystem.ResumeRecovery` 1495-1531.
13. **A player who drops during Review almost never gets their slot back.**
    - Evidence: Code.
    - Their departure usually completes "all Done", so the category locks before they return.
14. **Successor order uses first-ever join order, not continuous presence.**
    - Evidence: Code.
    - Where: `MatchSystem.FindTransferSuccessor`.
15. **Profile changes have no rate limit and each one broadcasts a full snapshot.**
    - Evidence: Code.
    - Players can also rename during review.
16. **Null checks on `Review` and `Round` never fire after a JsonUtility round-trip.**
    - Evidence: Code.
    - The fields become default objects, not null. This is harmless today but a trap for future code.
17. **Shutdown and cleanup gaps.**
    - Evidence: Code.
    - Leave or Back taps are silently ignored while `_busy` (`SessionSystem.cs:699, 1047`).
    - Host, Join and Refresh share one busy flag, so Host or Join during a room-list refresh is ignored.
    - There is no timeout on service init or queries.
    - `ConnectAsync` does not wait for NGO shutdown.
    - A lobby can be orphaned if a release races a create.
18. **A server-provided disconnect reason is shown as "Waiting for host".**
    - Evidence: Code.
    - Where: `SessionSystem.cs:990-997`. Also, the `session_host_changed` branch is unreachable.
19. **Possible split-brain (Suspected).**
    - If the old host loses Lobby connectivity while its Relay stays up, it keeps running the match. Epoch checks limit the damage.
20. **Editor housekeeping.**
    - URP logs "Property … exceeds previous array size … Restart Unity" warnings after the build-target switch. These are harmless; restarting the editor clears them.

---

## Checked and working

### Live (four instances)
- Host a public room, and a private room.
- Join by code (upper and lower case), and join from the public list (name, count and joinable shown correctly).
- Host-only commands are refused for clients: settings, start and kick.
- Settings validation rejects:
  - 0 or 27 rounds
  - writing time of 0 or 100000 s
  - review time of -5 s
  - 2 categories
  - empty, whitespace-only, duplicate or 200-character category names
  - changing room capacity after creation
- Start is refused until everyone, including the host, is Ready.
- Swear words in category text are masked (`shit` → `****`).
- During writing, other players' answers stay private. Review reveals one category at a time.
- Duplicate lines are collapsed (`Alice / Alice / alice` → one answer). Internal spaces are kept (`Apple  Pie`).
- Review voting:
  - 1 invalid vote of 2 eligible players rejects an answer.
  - Voting on your own answer is refused with a clear message.
- A late joiner sees revealed review and standings but cannot vote.
- Answers of players who left during the round are kept in review and scoring.
- Kick removes the player with "The host removed you from the room", and their rejoin is refused (ban works).
- Chat delivers messages, masks vulgar words, and rich-text tags are escaped.
- Reconnecting within the grace period restores the same player key and points.

### Mock (rule systems on one instance)
- Basic mode locks exactly at the deadline.
- Done before writing starts is refused.
- With edit-after-Done off, Done is permanent and editing is blocked. With it on, Done can be cleared.
- Tick-tick:
  - It starts at the normal deadline, triggered by the earliest Done player.
  - The trigger player can't unmark Done.
  - The countdown continues when others unmark.
  - It locks at the tick deadline.
  - With nobody Done, writing waits; a later Done starts the countdown.
- End vote:
  - It is refused during protected time.
  - 2 of 4 votes does not end the round; 3 of 4 does.
  - `Threshold(n) = ceil(0.7n)` for every n from 1 to 20.
  - Removing a player recomputes the vote and can end the round.
- 26 rounds give 26 distinct letters, and a 27th round is refused.
- Review:
  - The invalid threshold is `ceil(0.5 × eligible others)`.
  - Late-joiner votes are refused.
  - A removed voter's votes are dropped and the decision is recomputed.
  - Votes can be withdrawn.
  - All reviewers Done locks the category early.
  - A locked category can't be changed.

### Ruled out
- **The snapshot exceeding the 6144-byte transport limit:** a 15 KB snapshot was delivered intact.
- **Rich-text injection in chat, category captions or the review header:** these labels escape `<`.

## Not tested, or not verified

- **Host migration after a host crash or network loss, and voluntary host transfer.** These could not be run reliably because of C3. They should be the first thing tested once connections are stable, ideally on real devices.
- **Tick-tick mode and the end-round vote in live play.** These were tested only with mock players.
- **Android device behaviour:** touch, keyboard, notch, and app backgrounding.
- **History tab and "load earlier chat" pagination in live play.**

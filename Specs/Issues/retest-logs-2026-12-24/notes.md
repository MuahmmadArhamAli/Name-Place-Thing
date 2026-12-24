# Raw tester notes (live, 2026-12-24 18:23-19:07 local)

Driver dumps quoted here came from execute_code calls and are not in the Unity logs.
R2 host dump at 18:45:19 (Ben host, epoch 3): players [0 scorer-3 Ben H] [2 scorer-4 Cid] [1 scorer-1 Hana]; LOBBY.away: (empty); awayIds= ; slots={"jv1CEuRt5vmu4PErhFiPSwvtSBWf":{"ClientId":18446744073709551615,"Round":3,"Phase":1,"Deadline":65.71,"WritingDone":false}}; serverTime=52.87

Instances: main=Hana (host), p2=Ava, p3=Ben, p4=Cid. Logs: scratchpad/logs/log-*.txt (local time).
Setup note: at start, main editor blocked by 3 MPPM "Player N failed to sync" dialogs -> Continue anyways.

## Match 1 (room QL7FCB "QA Retest A", public, max 4; 3 players; rounds=2 w=40 rv=20 basic)
- Low 2 PASS: host roster rows 18:31:52.699 "1:Ava", 18:31:53.707 "2:Ben", 18:32:24.937 "3:Cid" - names on first row, no "Player".
- M21 PASS: Ava,Ben Ready 18:32:12/14; Cid joins 18:32:24 -> both still (R). Unchanged save 18:32:36 -> still R. rounds=2 save 18:32:49 -> all unready.
- Low 5 PASS: cat0 "<b>Na</b><i>me</i>" -> "Name"; "<b>Na<color" -> "Nacolor".
- M7 PASS so far: Cid list before start "3/4 ongoing=False round=0"; R1 "ongoing=True round=1"; R2 "round=2".
- N9 STILL PRESENT: Ava ans "Nintroword" at 18:33:52 (start 18:33:50, intro 3.5s): status "Writing hasn't started yet. Use Retry Draft Saves or edit the text." then at lock "Unsaved when Writing locked..." - text lost, never resent. Client gate Match.ServerTime >= _lobby.Round.WritingStartsAt passed while host refused.
- M3 PASS: Hana "Napple/badline": status "Line 2 must begin with N. Until you fix it, only lines starting with N count."; history Name selected "Napple" 10 pts.
- Low 8 PASS: Place awards Hana "Nella" 5, Ava "NELLA" 5.
- Invalid vote PASS: Hana voted Ben "Nile" invalid (1 of 2 eligible others) -> IsValid=false, 0 pts.
- M6 PASS (normal path): lock 18:34:32 -> Review immediately.
- Low 3 PASS (approx): review 18:34:32 -> scoreboard 18:35:25 for 2 answered cats (20s timer) + 4 empty cats.
- Low 1 PASS: Ben chat "hello you shits, that fucked up round" -> "hello you ****, that **** up round".
- Scores R1: Hana 15, Ben 10, Ava 5 (correct).
- Match1 end: FinalStandings Hana 75 / Ben 70 / Ava 65 (R2 autoplay 60 each). M7 after final: "ongoing=False fin=True joinable=False" PASS.
- Low 17 Leave cancels join PASS: Cid join 18:36:29.7, leave 18:36:30.76 -> sessions_relay_ngo timed_out OperationCanceledException 18:36:32; Cid st=Entry; room still 3/4.
- Low 17 Refresh during join PASS: Cid join 18:38:15.59, refresh 18:38:17.10, join connected 18:38:21.35. (attempt logged trigger=user_after_failure - cosmetic).

## Match 2 (room M6HRH6 "QA Retest B", 4 players; rounds=3 w=30 rv=20 tt=1/20 ead=1)
- N9 again: autoplay typed at round start; Ava cat0 "Dutop20" refused "Writing hasn't started yet" (others saved). 2/2 rounds reproduced on Ava (p2) only.
- N7 PASS: Ava Done 18:39:53 after normal time -> TickTick trig=5; undo -> err "Your Done started the countdown, so it can't be undone this round."; Ben Done then undo allowed (Done=false).
- Client drop 40 s: Cid chat 18:39:44.896 + freeze 18:39:44.902-18:40:24.9. Host removed Cid 18:40:13.2 (29 s). Away row "scorer-4:Cid" in published lobby on host+Ava PASS (Low 9 list). Return slot deadline 206.27 vs drop at serverTime ~144.85 -> 61.4 s PASS (60 s slots line up).
  Cid wake: frame_stall 18:40:33, Relay "allocation ID not found" -> relay_recovery (grace 60) -> first join_by_id failed Lobby events 23000 18:40:35.8 -> retry connected 18:40:44.05 (admitted, scorer-4 kept, 60 pts).
- M20 FAIL this run: Cid's "Cid message before drop" never reached host; on return Cid rejChat empty, chatErr empty -> lost silently.
- NEW: Cid returned 18:40:43.9, 2.8 s after round 2 started (18:40:41.1, still in intro) -> not in round 2 participants (parts 0,5,6 only). Sits out whole round.
- Tick-tick round 1 locked lock=TickTickDeadline; R1 standings 60 each incl Cid (answers kept while away).
- End vote PASS: Ava+Ben yes -> 2/3 no lock; Cid (not participant, returned late) vote refused "Writing commands require a verified active round participant."; Hana yes -> lock, review 18:42:30.
- Voluntary host transfer PASS: Hana Leave at R2 scoreboard 18:42:46.9 -> TransferringHost "Saving the match before transferring host…"; clients WaitingForHost; Ava new host Admitting 18:42:54, all Connected 18:43:00.7-00.85 (14 s). Hana "You left the room. Someone else is now the host." epoch 2.
- Low 7 during transfer PASS: Ben Entry=off, Results ON under Loading Overlay.
- Hana (former host, voluntary) rejoin PASS: 18:43:18 join -> Connected 18:43:24, scorer-1 120 pts, single row; late joiner in R3.
- Host crash PASS: Ava (host) frozen 120 s at 18:43:42 during R3 writing. Clients ProtocolTimeout 18:44:11 (+29 s), host_loss confirmed_by_peer, WaitingForHost "The host stopped responding…"; service_host_changed 18:44:21.9 (+40 s) -> Ben host; all Connected 18:44:31.3 (+49 s), epoch 3, R3 intact.
- Low 7 during crash PASS: Ben ui "st=WaitingForHost Writing Screen=ON Match=ON Loading Overlay=ON Entry=off"; after Connected overlay off, writing screen stays.
- M20 PASS on host-loss path: Cid chat 18:43:44 "Cid chat while host frozen" -> Reconnecting 18:44:11 rejChat kept + chatErr "Your message wasn't sent because the connection dropped. Send it again." kept through WaitingForHost/Admitting/Connected.
- Away rows vs return slots after crash: new host Ben slot for Ava (deadline 65.7 vs serverTime 52.9 at 18:45:19 => ~60 s from resume) but NO away row (lobby AwayPlayers empty) -> host cannot kick crashed host during its return window.
- Woken host Ava 18:45:42: DTLS handshake fail -> host_step_down 18:45:45 -> Disconnected "You lost connection, so another player is now the host. Join again with code M6HRH6 to keep playing." PASS. Rejoin 18:46:11 -> Connected 18:46:17, scorer-2 120 pts, one row PASS (slot expired 18:45:32 so watcher for R3).
- Match 2 final: Ava 180, Ben 180, Hana 120, Cid 120. Ava's R3 answers from before crash counted (60). Cid chat after change delivered.

## Room C (DTF8RK, Hana host)
- Low 9 waiting room PASS: Cid frozen 60 s 18:50:59; host lobby away "scorer-4:Cid", UI row "Reconnecting…  ·  Tap to remove" (18:51:39); kickaway 18:51:44.6; Cid woke 18:51:59.9, Reconnecting "Joining the same room (attempt 1)", Admitting, then Disconnected "The host removed you from this room." 18:52:08.
  (first attempt with 45 s freeze: Cid reconnected 18:50:51 before I acted - fine.)
- Normal kick + ban PASS: host flood of 25 bogus RemovePlayer -> 14+ request_rate_limited; kick Ben 18:52:50.07 7 s later still succeeded (0.5 s); Ben "The host removed you from the room."; Ben rejoin 18:53:00 refused 18:53:07 "The host removed you from this room."
- Low 10 (partial): Ava ready:0 accepted while Ben kick in flight (no error).
- Low 4 PASS: 2-player 3 rounds; Ava left at R1 scoreboard 18:54:06; host stays RoundScoreboard, UI "Waiting for another player to start the next round"; Ava rejoin -> R2 started 18:54:49 with both participants; Ava scorer-2 60 pts kept.

## Room D (QDMBNH, private, Hana host; w=120 rv=30 basic)
- Kick w/ retry PASS: 40x bogus RemovePlayer flood, kick Ava 18:56:57.5; pending: Ava suspended (parts 0,17,18; votes 0/3 threshold recomputed for remaining), first removal "request_rate_limited", retry 1 completed 18:56:59.9 -> Ava removed. Ava answers kept (60 pts R1).
  UI nit: host status msg "Player removal failed. Retry: request_rate_limited" and err "Player removal failed. Retrying service removal..." stay after the retry succeeded (seen +12 s and still at 18:59:34).
- FAILED KICK (merge path 1): Ben Done+locked, continuous flood, kick 17 at 18:57:35.2: suspended (votes 0/2), retries 1+2 failed 18:57:36.9/18:57:39.1, err "Couldn't remove that player. Tap them to try again." -> Ben back in round parts, threshold 0/3 PASS. BUT restored with Done=true IsWritingLocked=true (lobby report says seat restored "without the old flags"). Ben not banned.
- DROP WHILE KICK PENDING (merge path 2) PASS: Cid frozen 18:58:24 (50 s); flood + kick 18 at 18:58:49.8 (review phase); host drop detected 18:58:50.99 while pending; retries failed 18:58:51.3/18:58:53.5; 18:58:53.8 lobby away=[Cid], return slot {ClientId 18, Round 1, Phase 3 (Review), Category...} kept. Cid woke 18:59:12.6, Reconnecting, Connected 18:59:21.4 (not banned, correct for a failed kick).
- Away-kick race PASS: kickaway scorer-4 at 18:59:34.8 after Cid already back -> err "That player is no longer away. Check the roster and try again."
- NEW repeat: Cid returned 18:59:21 a few s after R2 start (120 s writing) -> not in R2 participants (parts 0,17). Same as match 2.
- M11 transfer failure NOT forced: flooded UpdateLobby (88 errors, "user does not have authority" after host moved); Hana leave 19:00:38.2 -> checkpoint_stored 19:00:38.6 -> Ben host Connected 19:00:48.3, Cid 19:00:48.4; Hana Entry "You left the room. Someone else is now the host." Transfer under load OK.
- Low 15 PASS: Cid 5 renames at 19:01:26.74 -> host shows Cid1 at 19:01:26.96, Cid5 at 19:01:30.03 (3.07 s), Cid2-4 skipped.
- Low 7 client-only reconnect PASS: Cid ui Reconnecting/Admitting: Results ON + Loading Overlay ON, Entry off; Connected -> overlay off.
- NEW: Cid frozen 35 s 19:01:51; host dropped Cid 19:02:19; Cid woke 19:02:26.25 (frame_stall marked) but stayed st=Connected, overlay off, until ProtocolTimeout 19:02:56.3 (30 s stale screen). Then host_recorded_drop -> relay_recovery -> Connected 19:03:05.7.

## Room E (T6NKGG, max 3, private)
- N7 UI PASS: Ava labels "Finished" + "You started the countdown, so your answers are final." at 19:05:15.
- M5 PASS + R4: see report. Cid joins refused "This room is full or your identity is already connected." 19:05:32 / 19:05:38; full-room joins otherwise "Couldn't find that room." Ben attempts 1-5 failed 19:05:25-36, admitted attempt 6 19:05:44.

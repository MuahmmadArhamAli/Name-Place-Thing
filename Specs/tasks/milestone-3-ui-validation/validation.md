# Milestone 3 UI validation — 2026-12-10

Status: writing UI implementation and isolated presentation checks pass. The independent multiplayer acceptance gate is **unrun**, so milestone 3 is not marked complete.

## Instance availability

Unity MCP resource `mcpforunity://instances` was queried before and after the implementation. Both responses reported exactly one connected instance: `Name_Place_Thing@11a46f3c641e454e`, Unity `6000.0.68f1`, WindowsEditor. No Player 2, Player 3 or Player 4 instance was exposed. Their process/window availability was not inferred from the user's report, and none was counted as an independently observed client. The main Editor was initially out of Play Mode with `Assets/Game/Scenes/Bootstrap.unity` loaded. No desktop control or local player build was used.

## Compilation and scene wiring

- Requested script refresh/compilation through `refresh_unity`. Editor state subsequently reported `is_compiling=false`, `is_domain_reload_pending=false` and a finished compilation timestamp. Console contained zero errors/warnings immediately after compilation.
- Executed existing `Tools/NamePlaceThing/Upgrade Bootstrap Room UI`. It saved the Bootstrap scene using the existing Canvas and system component. Inspected serialized references with `SerializedObject`: WritingPanel, WritingDetails, WritingClock, AnswerList, AnswerTemplate, DoneButton, VoteButton and WritingLeaveButton were all non-null.
- Entered Play Mode through Unity MCP. The real root initialized and the Entry screen displayed Host Public, Host Private, Join, Refresh, room name/capacity inputs, and empty-room feedback. No new gameplay exception appeared.
- The first Play Mode transition briefly produced one MCP infrastructure warning, `[WebSocket] Unexpected receive error: WebSocket is not initialised`; the first code request during the reload returned no result and succeeded on retry. This was not counted as a gameplay failure. After the final compilation and second smoke run, Console returned zero error/warning entries.
- `git diff --check` completed successfully for tracked files, with existing CRLF notices. The Game tree is untracked in this checkout, so that command does not independently validate its contents.

## Isolated view smoke (not network gameplay)

Used `execute_code` only in Play Mode to pass a **synthetic BootstrapPresentation to the actual view**. This did not create a service room, call Start, change authoritative Match state, accept a server draft, or establish a real client. The status explicitly said `VIEW-ONLY SMOKE — no network session`. No probe script was added; stopping Play Mode discarded these view-only changes.

| View check | Observation |
| --- | --- |
| Writing layout | Synthetic Round 1 / 3, letter A, Basic mode, deadline 160 and server time 100 displayed `Normal writing time: 60s`. Three category inputs were created. |
| Multiline text and visible validation | Name input retained `Alice\nAmy`; Place showed `Boston` plus `Line 1 must begin with A.` in its status label. This tests status rendering, not the answer validator or server rejection. |
| Unrestricted entry | Actual input reported `characterLimit=0` and `MultiLineNewline`. |
| Cursor preservation | Set caret to 3, ticked the clock, then rendered the same presentation. Input instance identity stayed the same, caret stayed 3 and the two-line text remained unchanged. |
| Clock-only update | `RenderClock(105)` displayed 55s against the unchanged absolute deadline 160. Bootstrap now supplies live `Match.ServerTime` to this method each connected frame; no local deadline is created. |
| Scrolling/readability | Captured normal Game view and scrolled the real Writing ScrollRect to inspect the multiline category input. Caption, local text and status were readable. See screenshots below. |
| Indefinite tick-tick waiting | Synthetic WaitingForDone with no deadline displayed `Waiting for first Done`; eligible local vote control displayed `End vote: NO (vote yes) — 0 / 1 required`. |
| Trigger Done control | Synthetic tick-tick trigger marked Done with EditAfterDone=true had Unmark disabled and answer editing disabled. |
| Locked view | Synthetic WritingLocked/Locked disabled Done, hid vote and displayed `Writing locked — review follows`. |
| Spectator | Synthetic local ID 99 absent from participants displayed `Join next round`; Done/vote were hidden. Initial smoke found pending Destroy could leave previous input objects active until frame end; implementation now immediately deactivates them before destruction. Retest observed 1 active participant input becoming **0 active spectator inputs immediately**. Category names are available as read-only text. |

[Writing layout screenshot](writing-view-smoke.png) and [scrolled input screenshot](writing-inputs-view-smoke.png) are synthetic view-smoke evidence only.

## Independent multiplayer gate — unrun

No public/private room was created for this task's validation because no independent client was operable through MCP. No network pass is claimed for any of the following:

- Ordinary two-player Ready → Start → Writing with identical letter/categories/mode/deadline and late-client clock alignment.
- Distinct private drafts on Player 2 and Player 3; actual save acknowledgement, invalid-first-letter rejection, retry, flush-before-Done or unsaved lock feedback over the network.
- Basic automatic deadline lock, authoritative Done/Unmark settings, and rejection of edits/votes arriving after lock on both peers.
- Tick-tick protected time, already-Done trigger at expiry, indefinite wait with nobody Done, later trigger, shared active deadline, trigger Unmark rejection and final synchronized lock.
- Three-participant `ceil(0.70 × N)` threshold, changing votes, departures/retained accepted drafts, or Player 4 late join excluding it from the denominator and all private drafts/controls.
- Malformed/spoofed sender/category/version traffic and owner-only transport privacy.

These checks require independent Player 2/3/4 bridges to appear in Unity MCP. Deterministic task 1/2 checks and the view smoke do not substitute for this gate. Final Editor state was restored to stopped Play Mode; no temporary probe or player build remains.

## Review correction 01 — 2/20 player roster layout

Ran a second **synthetic view-only** Play Mode check on the main Editor after applying changes-01.md. No room or independent network client was created. Constructed presentations containing 2 then 20 public roster entries and corresponding participants; rendered the real view, forced Canvas/layout rebuild, and inspected the actual roster Text and LayoutElement.

| Players | Displayed lines | Preferred / actual roster height | Text required height | Final line |
| --- | --- | --- | --- | --- |
| 2 | 2 | 60 / 60 px | 40.99 px | Player 2 — Writing |
| 20 | 20 | 520 / 520 px | 415.11 px | Player 20 — Writing |

Both layouts provide sufficient vertical space for the actual generated text; the existing Writing scroll content expands to contain the roster. A category input retained caret position 3 across clock updates in both checks. The builder minimum and saved scene were updated to 60px; runtime presentation expands it according to roster size. The final Console read returned zero warnings/errors and Play Mode was stopped. An earlier reload transient again reported the MCP WebSocket warning already described above. These checks do not change the unrun multiplayer gate.

## Live four-instance check — 2026-12-10

Unity MCP subsequently exposed the main Editor and three Multiplayer Play Mode instances. All four loaded `Bootstrap.unity` and entered Play Mode. The main Editor hosted a private capacity-4 room; the other three joined by code. Each reached Connected with a four-player Waiting lobby. All four marked Ready, and the host's snapshot reported `CanStart=true`. The host started the round. Each independent instance reported Ongoing / Round 1, letter H, Protected stage, exactly four participants, and the same server deadline `116.08606986989`.

The default settings were Basic mode (`TickTickEnabled=false`, `WritingSeconds=60`). Two clients entered distinct Name drafts, Harry and Hannah. Each client's local draft presentation retained its own text. At the normal deadline, all four instances reported Locked with `NormalDeadline`. The server's locked-answer copy contained two player groups; the three peers' server-only `CopyLockedAnswers(1)` calls returned null. This checks the server-held handoff boundary, though it does not inspect network packets or prove that another peer's text never traversed transport. No error/warning entries were returned from the three multiplayer instances. The main Editor returned one MCP WebSocket initialization warning and no gameplay error.

The focused source-linked checks were rerun in this session: 103 round-rule assertions and 265 answer assertions passed. This live check covers room entry, Ready/Start, synchronized round identity/deadline, distinct local drafts, and Basic deadline lock. It does not cover save acknowledgement of the edited Name drafts, Done/Unmark, invalid-answer recovery, tick-tick timing/voting, late joining, departures, spoofed traffic, or packet-level privacy. Milestone 3 remains short of its full multiplayer acceptance gate.

## Follow-up multiplayer checks — 2026-12-10

Unity MCP again exposed the main Editor plus three Multiplayer Play Mode instances. A three-participant private room with 10-second protected time, 30-second tick-tick time, and EditAfterDone enabled reached `WaitingForDone` after normal time with nobody Done. A fourth instance joined after Start: the roster became four, while the frozen participant set and vote threshold remained three. Its local client ID was absent from participants, its drafts reported `CanEdit=false`, and its vote intent returned the in-game rejection `End votes require an active participant after normal writing time, while writing is open.` The server tally stayed zero.

In the same room, two eligible yes votes produced 2/3 without locking; retracting one produced 1/3. A Relay transport failure then disconnected the third participant. The host and surviving peers reported two participants and threshold two. Two yes votes locked with `EndVote`. The disconnected instance reported transport shutdown, and its Console contained Relay connection and transport-failure messages. This demonstrates departure recomputation, but the transport failure prevents a clean three-of-three lock claim.

A separate two-player tick-tick round marked one participant Done. Both authoritative snapshots reached `TickTick` with that player still Done and a shared deadline. The trigger player's Unmark intent returned `Writing Done cannot be cleared for this participant.` and left Done true. During that round, an invalid multiline Name draft retained its text and reported `Line 2 must begin with U.` The round locked before a correction could be acknowledged.

A longer Basic round exposed a live defect: after correcting an invalid Name draft, the local status changed to `Pending save` and then became blank, without reaching Saved. Inspection showed `DraftAcknowledgement.Error` arrived as an empty string on the successful Unity JSON RPC path; `DraftSystem.Acknowledge` treated it as rejection and left the draft unsaved. This also blocked the flush-before-Done path. [Answers correction 01](../milestone-3-answers/changes-01.md) changes the success check to accept an empty error and adds focused assertions. The revised standalone answer harness passes 269 assertions. The defect was found through real network play, not a synthetic view; the corrected live retest is below.

## Corrected acknowledgement retest — 2026-12-10

After the correction compiled in the main Editor and an independent player clone, a fresh private two-player Basic room used a 120-second writing timer and EditAfterDone enabled. The player entered `Uma\nUmar` under Name and immediately requested Writing Done. Its presentation first showed Pending save with Done false; after the network acknowledgement it showed Saved with Done true. Unmark then set Done false and restored `CanEdit=true`. An invalid `Uma\nBanana` edit retained the local text and displayed `Line 2 must begin with U.` Correcting it to `Uma\nUmar\nUsman` moved from Pending save to Saved. At the normal deadline the client reported Locked/NormalDeadline with editing disabled; a later EditAnswer intent left its text unchanged, and a later end vote returned an in-game rejection. The server-only locked handoff had one owner and exactly `Uma`, `Umar`, `Usman` for that Name category. The peer's `_answers` store was null and its public `LobbySnapshot` had no answer field; packet-level privacy was not measured.

The main Editor reported zero compilation errors after the correction. A new three-player tick-tick room was then created and Start accepted after all three were Ready, but the Unity MCP tools became unavailable before the vote tally or lock could be read. A follow-up MCP resource listing failed to initialize the local server at `http://127.0.0.1:8080/mcp`. No three-of-three lock result is claimed. The standalone answer and round-rule checks were rerun after tool loss and passed 269 and 103 assertions respectively. Remaining live checks include a clean three-of-three vote lock, malformed/spoofed network requests, and packet-level privacy. Host/clone Play Mode state at tool loss could not be restored through MCP.

## Relaunched-instance checks — 2026-12-11

After reconnecting Unity MCP at the server root endpoint, the main Editor's installed Multiplayer Play Mode API reported Player 2/3/4 `NotLaunched`. Invoking each player's `Activate` through Unity MCP returned success, and all four independent Editor IDs later appeared in `mcpforunity://instances`. This run launched the virtual players through MCP rather than relying on user-started clones.

A first three-participant tick-tick room again lost one participant to a transport `ProtocolTimeout` before votes. After normal time, the host showed `WaitingForDone` and the active participant count had fallen from three to two. The fourth player had joined late and remained outside that participant set. While writing was open, a surviving eligible client saved `Gina` in Name. It then sent wrong-category and wrong-round `DraftChunk` messages through `MatchSystem.SendDraftChunk`; the spectator sent a valid-looking category/round chunk through the same RPC path. The server's accepted store still had exactly one owner and one Name category containing `Gina`. This demonstrates rejection at the server storage boundary. The unsolicited acknowledgements were not presented by the local DraftSystem, so no client-facing error is claimed for those probe messages. The `DraftChunk` schema carries no claimed sender ID; packet-level sender spoofing was not performed.

A fresh three-participant tick-tick room used the main Editor and two clones. All three were Connected and Ready before Start. After the protected period, the host reported `WaitingForDone`, three active participants, and threshold three. Its authoritative tally showed 1/3 and then 2/3 with writing still open. The third yes vote produced `Locked`, `EndVote`, 3/3 on the host and both independent clients. Each actual writing view showed Round 1, the same letter M, `Writing locked — review follows`, and disabled Done and vote buttons. The main Editor and two other clones reported zero Console errors/warnings; one clone showed the MCP WebSocket initialization warning previously seen during Play Mode transitions. Packet capture of private draft RPC payloads was not available, so the privacy conclusion remains limited to owner-only presentation, absence of answer fields in public snapshots, and server-only retained storage.

A final three-player Basic room used a 120-second timer and letter I. Two independent clients entered distinct Name answers. Both reached Saved; the actual Name input on one contained only `Ibrahim`, while the other contained only `Isla`. The server answer store had two owner records with exactly those values. This directly verifies separate owner UI and accepted storage after the acknowledgement fix. It does not prove packet-level non-delivery to other peers. No temporary probe script or player build was created.

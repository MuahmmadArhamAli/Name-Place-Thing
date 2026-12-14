# Milestone 4 UI validation — 2026-12-11

## Scene and compilation

- Ran `Tools/NamePlaceThing/Upgrade Bootstrap Room UI` through Unity MCP on `Name_Place_Thing@11a46f3c641e454e`, scene `Assets/Game/Scenes/Bootstrap.unity` (scene GUID `a6ff5f4025504db46b66d6abc2bb7b57`). The existing Canvas was reused. The scene contains serialized references for all Review and Results fields; the scene `.meta` file was unchanged.
- Unity 6000.0.68f1 completed compilation after the final UI edit. `mcpforunity://editor/state` reported `is_compiling=false`; `read_console(types=[error])` returned 0 entries. The generated ResultsStandings and CompletedCategories text components both reported `UpperLeft` alignment.
- Entry at 960×540 was readable: [entry screenshot](../../../Assets/Screenshots/m4-entry.png). The live Review screen showed round, letter, category 3/3, server countdown, Done tally, player headers and answer rows: [review screenshot](../../../Assets/Screenshots/m4-review.png). That screenshot was taken before the final status and layout edit; its bottom answer row requires scrolling.
- Correction [changes-01.md](changes-01.md): the first live final view clipped its populated score text because the tall `Text` was vertically centered. Rebuilt the scene with top-aligned result text, placed standings before category detail, and collapsed empty final clock and feedback labels. A fresh two-client match reached Final standings; both rows and completed categories were readable at the top of the actual Game view: [corrected final screenshot](../../../Assets/Screenshots/m4-final-layout-corrected.png). The final run had 0 Console errors.

## Independent multiplayer observations

Unity MCP exposed four separate Editor instances: main `Name_Place_Thing@11a46f3c641e454e`, Player 2 `mppm02b68f35@5a1eba323d54e7c6`, Player 3 `mppma5518436@8d3cb7cd5d3d560c`, and Player 4 `mppmc32955e8@d4a76eec2c85a50a`. Main and Player 2 were separately selected, loaded `Bootstrap.unity`, joined the same private room, and each reported its own UI presentation. Player 3/4 were not used for gameplay. MCP did not expose a direct click/type action for these uGUI controls, so ephemeral `execute_code` calls invoked the existing `Button.onClick` and assigned existing `InputField.text`, which fired the ordinary UI intent path. No server snapshot or result was fabricated; no desktop control or player build was used.

### Run A: progression with short timers

- Main hosted private room `7GTFHQ`, 4 capacity. Player 2 joined by code. Host applied 2 rounds, 15-second Writing, 10-second Review, and Name/Place/Thing; both clicked Ready and host clicked Start.
- Both clients entered the same Writing phase. The first random letter was **M** and the second was **Z**. Main observed RoundScoreboard after all three categories, then automatic Round 2 Writing, then persistent FinalStandings after Round 2. No Continue intent was used.
- MCP actions reached the 15-second Writing deadline before draft acknowledgement. The final snapshot had 3 completed categories, 0 decisions in each, and tied Host/Player 1 scores of 0. This run establishes phase progression and final stop, not answer scoring or 15-second scoreboard duration. The first host attempt while the Editor was paused timed out; the successful attempt followed `manage_editor(pause)` to resume the game.

### Run B: accepted answers, vote, and scoring

- Main hosted private room `997CTH`, 4 capacity. Player 2 joined. Host applied 1 round, 60-second Writing, 30-second Review, and Name/Place/Thing; both clicked Ready and host clicked Start. Server letter was **X**.
- Main entered `Xara\nXila`, `Xcity`, `Xmug`; Player 2 entered `Xara`, `Xtown`, `Xmug` through their own multiline UI fields. Player 2's three draft statuses were `Saved`; main's three statuses were `Saved`. In first category Review, main saw three stable answer IDs: Host `Xara`, Host `Xila`, Player 1 `Xara`. Only current-category text was in the Review snapshot inspected.
- Main clicked Player 1's `Xara` Invalid row. The locked Name result showed Host `Xara` valid, Host `Xila` valid, Player 1 `Xara` invalid; Host selected `Xara` for 10 points and Player 1 received 0. This is the two-player threshold case: one eligible other voter was sufficient. The public completed-category data retained the fixed decisions after advancing to Place.
- During Thing, main clicked Player 1's `Xmug` Invalid row. A subsequent Review snapshot showed 1 invalid vote, `IsValid=false`, and voter client ID 0. Main clicked the same row again; the next snapshot showed 0 invalid votes and `IsValid=true`. The local toggle followed authoritative voter IDs.
- Final host snapshot showed Host **25** points, Player 1 **15** points, ranks 1 and 2, and decision counts 3/2/2 for Name/Place/Thing. The category awards were consistent with Name 10/0, unique Place answers 10/10, and shared Thing answers 5/5. Final standings persisted on the host.
- Player 2 later reported `Disconnected` with `TransportShutdown`, while the host remained Connected with FinalStandings and one connected player. Unity Console reported Relay inactivity/allocation failure and host transport shutdown during that long-running session. Therefore identical final scores on both clients were **not** established in Run B. The host's Leave action remained `Leaving session...` for over a minute; Play mode was reset for the following check.

### Run C: corrected final view on both clients

- After rebuilding the scene and recompiling, main hosted private room `L7MB8Q`, 2 capacity. Player 2 joined. Host applied 1 round, 10-second Writing, 10-second Review, Name/Place/Thing; both clicked Ready and host clicked Start. No answers were entered in this layout check.
- Main and Player 2 independently reported `Connected`, `FinalStandings`, three completed categories, and the same tied rows: Host round/total 0/0 rank 1; Player 1 round/total 0/0 rank 1. The corrected Game view screenshot above comes from the live main instance. This confirms identical persistent final state for the empty-answer case and the layout correction, but does not substitute for the scored two-client comparison missing from Run B.

### Runs D/E: late-join and Done attempt blocked at connection

- A first room `LDTRBP` started, but its authoritative Review setting remained 10 seconds rather than the intended 60; the match reached FinalStandings before Player 3 joined. No late-join or Done conclusion was drawn.
- In a fresh room `WF7JDR`, the host applied settings separately and verified the authoritative snapshot: 1 round, 10-second Writing, **90-second Review**, three categories. The host stayed Connected in Waiting with one player. Player 2 clicked Join by Code, but `ConnectionDiagnostics` recorded `join_by_code` → `sessions_relay_ngo` timed out at 46,723 ms (`TaskCanceledException`); the UI showed `Connection timed out or was cancelled. Please try again.` Player 3 independently tried the same code and also reached the same visible timeout. Neither joined the gameplay room. The main Editor was stopped afterward. This run did not reach Review, so the late-join/Done checks remain unrun.

### Run F: focused retry after lead review

- Main hosted private room `6FPNPB`, capacity 2. Player 2 independently joined and reported Connected with two players. Host clicked Apply and then verified the authoritative settings **before Ready/Start**: 2 rounds, 45-second Writing, 90-second Review, Name/Place/Thing, two players. Both clicked Ready; the host observed `CanStart=true` before clicking Start.
- Server letter for Round 1 was **Y**. Main typed `Yara`, `Ycity`, `Ymug`; Player 2 typed `Yara`, `Ytown`, `Ymug` through their own UI inputs. Player 2's three draft statuses became `Saved`. Main later reported Connected, Review, Round 1 with one connected player.
- Before Review Done or scoreboard actions, Player 2's UI changed to Disconnected with `TransportShutdown`. Its Console showed `Failed to establish connection with the Relay server`, `Relay allocation needs to be recreated`, and `[Netcode] Client is shutting down due to network transport failure of UnityTransport`. Main Console had 0 errors at inspection. Play mode was stopped without another retry. This establishes a real transport interruption after successful join and draft saves; it does not establish Done, scored final agreement, or the 15-second scoreboard interval.

## Checks still open

- A late joiner during Review, read-only controls, and admission to the next round were not exercised. Player 3's attempted join in Run E timed out before gameplay; Player 4 was not used.
- Review Done mark/unmark and early final-Done advance were not established. A Done click near the last category deadline in Run B was followed by FinalStandings, so it does not distinguish Done from timed advance. Run F disconnected Player 2 before those actions.
- Stale, forged, self-vote, and post-lock command rejection were not exercised through the root/UI path. Zero-eligible-voter behavior, departure's removal of live votes/Done, and retained departed scoring remain unrun in live multiplayer.
- The exact 15 server seconds of RoundScoreboard visibility was not measured. The short-timer run showed automatic next Writing, but no timed per-instance observations at its start and end; Run F's transport interruption prevented the focused retry.
- A 20-player list, long multiline answer readability, deterministic tie selection with adversarial answer sets, and scored final agreement across independent clients remain unrun. These acceptance claims stay open.
- Compile and Console state are separate from the observed gameplay above. The final compile and final layout run had 0 errors. Run B's later Relay timeout/stalled Leave and Run F's client transport failure are recorded as runtime/service failures, not UI or scoring passes.

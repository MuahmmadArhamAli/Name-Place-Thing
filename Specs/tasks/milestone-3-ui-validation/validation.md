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

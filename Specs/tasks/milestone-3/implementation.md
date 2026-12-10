# Milestone 3: writing rounds

Status: implementation in progress. Round rules, private drafts, and basic Unity writing UI are implemented and have focused checks; independent Multiplayer Play Mode validation is unrun because Unity MCP currently exposes only the main Editor.

## Player-visible result

After the fully Ready lobby starts, everyone sees a real Writing — Round 1 screen with the same letter and server deadline. Eligible players type answers by category and mark Writing Done. The host's edit-after-Done and timer settings govern what they can change. Basic mode ends at its deadline; tick-tick mode follows the protected normal period, its Done-triggered countdown, and the post-normal-time end vote. A player joining an ongoing round sees the letter, timer/status, and roster but waits for the next round to write or vote. When writing ends, the server locks the answers for milestone 4 review. No Console-only demo state.

## Tasks and order

1. [Authoritative round rules](../milestone-3-round-rules/implementation.md): round participants, unique letter draw, server clock, Writing Done, basic and tick-tick timing, end vote, and one authoritative lock transition.
2. [Private answer drafting](../milestone-3-answers/implementation.md): category answer entry, validation, bounded network transport without a small UI answer cap, server-only drafts, and locked answer handoff.
3. [Basic UI and multiplayer validation](../milestone-3-ui-validation/implementation.md): wire the existing Bootstrap scene to tasks 1 and 2, show status and errors in Unity uGUI, and record independent Multiplayer Play Mode observations.

Agree on task 1's participant/phase/deadline contract before task 2 binds answer acceptance. Agree on both gameplay contracts before wiring the screen. Avoid simultaneous edits to `MatchSystem`, `BootstrapSystem`, or the scene. The lead reviews each task diff and the complete milestone against these specs when implementation is authorized.

## Integration decisions

- Keep `BootstrapSystem` the scene owner and sole bridge. `MatchSystem` owns NGO authority and the phase machine; plain C# rule/data parts may sit under Match or Answers where they clarify responsibility. UI sends intent through its handler and renders a server-derived presentation. Do not add a second network path, global event bus, or speculative abstraction.
- The existing Ongoing/Round 1 marker becomes a real Writing state on Start. Preserve service listing status as Ongoing plus current round; clients receive the actual writing phase, letter, timing, participation, and Done/vote state from Match.
- Freeze the participant set at each round start. A late joiner watches and waits until the next round. Only the server draws letters, evaluates timers/votes, accepts drafts, and locks writing. Use server time for countdown displays; never let a local UI countdown decide the transition.
- Keep unrevealed answers private. The owner sends each writer their own draft and sends no other writer's unrevealed text to a peer or late joiner. Define a locked, server-held answer snapshot for milestone 4 without implementing review or scoring now.
- Keep one existing Canvas and straightforward category inputs, Done and end-vote controls, status text, and Leave. Show disabled states and rejection messages in the game. Do not add chat, review, scoreboards, history, host migration, or Android polish in this milestone.
- Follow `delegated-implementation-workflow` and `unity-coding-conventions`. Preserve Unity `.meta` GUIDs and the current asset layout. Use the existing Unity MCP/Multiplayer Play Mode test path; do not make a local build or use desktop control for validation.

## Milestone review gate

Review each task against the main [game rules](../multiplayer-game/implementation.md) and its own acceptance criteria. Check server authority, phase and timer transitions, privacy, late-join behavior, and owner-led UI wiring together. Validate with independent Multiplayer Play Mode instances through Unity MCP, including the user-started Player 2, 3, and 4 if available. Observe each instance's actual presentation and server state; inspect compilation and Console errors. Record exact checks and unavailable capabilities in task 3's `validation.md`. A passing compile or single-instance state is insufficient. No local player build or desktop automation.

## Planning review

The three tasks follow the existing Match, Answers, and UI boundaries and keep the user-facing slice small. Timing and vote rules stay in one server-owned task because they decide the same writing lock transition. Answer text has a separate privacy boundary and can feed review later. UI and network validation meet at one integration task so the milestone is judged by actual gameplay flow across clients.

Agent cross-review found and resolved four contract gaps: deterministic tick-tick trigger selection when several players are Done, ordering of saves against server lock, whole-category rejection of invalid draft updates, and flushing an acknowledged draft before Done. Match owns public time/stage state; Answers owns owner-only draft acknowledgement; Bootstrap composes the UI presentation. The end-vote denominator is active round participants, with departures removed and late joiners excluded. Later rounds begin only after milestone 4 review, so this milestone demonstrates a real first round and exposes a server-only next-round handoff without a fake player-facing continuation.

## Implementation review — 2026-12-10

The delegated agents implemented server-owned `RoundRules` and NGO round commands, server-only answer storage with owner-only draft acknowledgements, and a basic writing view in the existing Bootstrap scene. Lead review inspected the new Match/Answers/Bootstrap/UI contracts, actual rule and draft sources, scene-builder wiring, validation record, and view-smoke screenshots. The first review correction keeps a pending Kick in the active vote denominator until service removal succeeds; its failure leaves Done/votes intact. The UI correction sizes the writing roster for 2–20 players in the existing scroll view; view-only 2-player and 20-player checks passed. Existing lobby and public listing paths remain in their current owners.

Focused source-linked checks passed 103 round-rule assertions and 265 answer assertions. The main Unity Editor compiled the integrated scripts and reported zero Console errors/warnings; the UI agent checked serialized scene bindings and a Play Mode view-only presentation. These checks do not prove a live room or independent client synchronization. [Validation details](../milestone-3-ui-validation/validation.md) identify all unrun network scenarios. The user-started Player 2/3/4 instances were not visible through the Unity MCP instance resource, which returned only the main Editor. No desktop control or player build was used. Keep all task and milestone statuses short of complete until real multi-instance gameplay validation passes.

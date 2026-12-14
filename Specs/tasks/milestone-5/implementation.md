# Milestone 5 · Chat and history

Status — implemented and lead-reviewed; multiplayer validation is partial because Relay disconnects blocked same-room return, next-round admission, and cross-client final standings. See the [validation record](../milestone-5-ui-validation/validation.md).

Use the [multiplayer game specification](../multiplayer-game/implementation.md) and build on [Milestone 4](../milestone-4/implementation.md). Apply the delegated implementation workflow and Unity coding conventions. Preserve unrelated workspace changes and Unity asset GUIDs.

## Player-visible result

A player can chat from the lobby through final standings and read completed rounds while the room remains open. A newcomer can join an ongoing room, read retained chat and history, and see the current letter, server countdown, revealed review and scores. They can chat immediately and become eligible for gameplay at the next round. A verified returning player catches up to the live match through the existing same-room connection paths and keeps their scoring identity.

## Tasks and integration order

1. Define the public snapshot and admission handoff in [Role snapshots and same-room return](../milestone-5-role-snapshots/implementation.md).
2. Add [chat](../milestone-5-chat/implementation.md) and [completed-round history](../milestone-5-history/implementation.md) under their own game system folders.
3. Apply [host-controlled masking](../milestone-5-masking/implementation.md) consistently to all destination views.
4. Complete the [basic UI and multiplayer validation](../milestone-5-ui-validation/implementation.md).

Agree on the snapshot and presentation contracts before changing shared code. Serialize work on `MatchSystem`, `BootstrapSystem`, and the Bootstrap scene. Keep `MatchSystem` authoritative for phases, admission, and eligible recipients. Keep `BootstrapSystem` the scene owner and route UI intent through its existing handler. Initialize child systems explicitly and use owner-mediated calls. Use the current NGO and Unity Services paths.

Scope is a live surviving host and room. Milestone 6 owns reconnect grace/countdowns, restoration of active-round participation, transport recovery changes, host wait and migration, and off-host recovery storage. Keep the current disconnect and kick policies. Define a verified return here as successful admission back to the same live room, whether through existing automated recovery or normal join. A newcomer or returning peer without a live round slot observes until the next round. Service problems should be recorded against the actual join path; see the [open Relay disconnect investigation](../relay-review-disconnect/implementation.md).

## Completion gate

Demonstrate chat, history, masking and a newcomer/returning player's permitted view during real gameplay with independent Unity MCP Multiplayer Play Mode instances. Review the implementation against every focused task, especially outbound payload privacy, stale and duplicate messages, and scoring equality with masking on and off. Keep a compact verification record with exact observations and any checks blocked by tooling or services. Use the existing basic Unity UI, without Console-driven demonstrations, desktop control, or a player build.

## Lead review and current limit

The five task implementations and their shared Match/Bootstrap contracts were reviewed together. Verified admission gates phase, chat, and history delivery; writing and review commands require the live round slot. Public snapshots are detached and mask display text before send, while authoring and scoring retain canonical values. Chat and history use bounded transfers. The task review found a long-history uGUI limit, stale chat rows across mask changes, and missing direct scoreboard detail access; [correction 01](../milestone-5-ui-validation/changes-01.md) fixed these and the main Editor compiled with zero Console errors. A focused Canvas check rendered 320 decisions in bounded labels and rejected delayed chat from older masking revisions.

The live three-instance check confirmed host/player chat, late spectator chat and read-only writing state, and the host's scored round history. Relay loss prevented a successful same-room return, spectator activation in the next round, and matching final standings on independent peers. These remain unverified; the open [Relay investigation](../relay-review-disconnect/implementation.md) is the transport blocker. No desktop control or build was used.

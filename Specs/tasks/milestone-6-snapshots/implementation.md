# Milestone 6 task: recoverable match state

Status: source and focused validation lead-reviewed; complete Writing/Review checkpoint delivery proved at the supported five-second cadence and handler activation enabled after correction 01. [Correction 02](changes-02.md) addresses readback pressure observed during later integration. The SDK upload-retry limitation is explicit; takeover rejects a checkpoint older than 15 seconds at host-loss detection unless correction 02 revises that bound with evidence. See [correction 01](changes-01.md) [correction 02](changes-02.md), and [validation](validation.md).

## Objective

Keep a versioned, phase-complete authoritative checkpoint outside the current NGO host so a verified successor can resume the same match. The current host remains the only gameplay authority. A normal player must never receive another player's unrevealed writing answers through the ordinary UI snapshot.

Read the [game plan](../multiplayer-game/implementation.md), [Milestone 5 handoff](../milestone-5/implementation.md), and [host transfer task](../milestone-6-migration/implementation.md). Follow the delegated implementation workflow and Unity coding conventions. Preserve unrelated workspace changes and Unity `.meta` GUIDs.

## Scope and contract

- Capture settings; room and match generation; stable service/player identities and join order; roster and kick-ban identities; phase and remaining time; used letters; active-round participants, canonical private drafts and locked answers; Done and end votes; review category, invalid votes and locks; scores; chat; completed history; masking setting and presentation revision. Include enough state to rebuild the existing `MatchSystem` and its owned `Answers`, `Review`, `Scoring`, `Chat`, and `History` systems without replaying UI events.
- Give each checkpoint a schema version, authority epoch, increasing revision, and source host identity. Reject unknown schema, stale revisions, and stale authority. Serialize detached data; importing it must not reuse mutable arrays from network payloads. Keep existing public `LobbySnapshot` and role-specific display paths separate from recovery data.
- Inspect the installed Multiplayer Services 2.5.1 custom `IMigrationDataHandler` path first. Its `WithHostMigration` extension can periodically upload `Generate()` bytes to Lobby migration storage and download them for the successor's `Apply()` before the fresh Relay/NGO host starts. The installed handler has a minimum one-second interval and uploads only when a session is connected with at least two players. This is the preferred simple path if live proof and the runtime `MigrationDataInfo.MaxSize` support the phase-complete payload. Do not distribute canonical answers to ordinary peers. Capture a coherent current state on each upload, including remaining phase time; measure the actual maximum checkpoint age. Check payload size before upload and record the newest complete confirmed revision. If the service limit or cadence cannot carry the required state, revise this spec before choosing a fallback; do not silently truncate answers or history.
- On restoration, reconstruct state through the existing owners, then publish role-appropriate public snapshots. Keep unrevealed answers private from spectators and other authors. Never use masked display strings as scoring inputs. Resume clocks from saved remaining duration only after transfer completes; do not advance time during host wait.
- If the latest checkpoint was not acknowledged, restore the newest complete acknowledged revision and explain any lost interval in the validation record. Do not claim lossless crash recovery without an observed bound. Large drafts/history need chunking and size checks rather than a small gameplay answer cap.

## Ownership and expected files

`MatchSystem` owns capture/import at phase boundaries and delegates owned data to its child systems. `BootstrapSystem` routes recovery state between Match and Session. `SessionSystem` owns recipient identity and transfer transport, not gameplay semantics. Put recovery contracts and coordinator under a focused `Assets/Game/Recovery/Core/` folder with a single namespace; use a handler interface under `Recovery/Interfaces/` only where child-to-owner communication requires it. Extend existing system files only for their own export/import responsibilities. Do not add a new scene manager or global event bus. Exact filenames and APIs follow the transport feasibility check.

## Implementation steps after authorization

1. Inventory existing public and canonical state and define one schema. Identify every state mutation that needs a checkpoint.
2. Prove custom-handler upload, successor download, payload size limit, and acknowledgement with two independent Unity MCP Multiplayer Play Mode instances before wiring the full payload.
3. Add capture, complete-checkpoint receipt, stale-message rejection, import, and role-specific republishing. Keep one outstanding revision or another bounded queue.
4. Perform light focused checks: serialize/import a Writing checkpoint with private drafts; a Review checkpoint with votes and departed-author answers; reject old epoch/revision; verify only the designated recipient receives canonical data. Check compile/Console and a small live checkpoint exchange. No player build or desktop control.

## Acceptance criteria and limits

After host loss, the designated successor can download a complete state with which to reconstruct the current phase. Restored phase, remaining time, used letters, roster, votes, points, chat, and history agree with the last confirmed upload. An ordinary late joiner receives only permitted public data. Record checkpoint cadence, runtime size limit, maximum observed age, transfer size, and any lost or unverified state. Host election and transport reconnection are completed by the migration task, not by this task alone.

## Implemented boundary and observed transport constraint

The actual ownership hierarchy has Answers and Scoring under Bootstrap, while Match owns RoundRules, Review, Chat, and History. Recovery capture/import follows those existing owners. Recovery data uses explicit detached JSON exports, separate from the public LobbySnapshot. The codec carries schema, room, source host, epoch, revision, and capture timestamp. Import stages canonical state without public republishing or clock advancement. Task 4 still owns verified connection-ID rebinding, complete authority transfer, admission, and final resume.

The SDK's built-in Generate/upload loop has no upload-success callback. The transport uses its single sequential upload writer at the SDK's normal five-second interval, with one bounded host-only storage readback every 20 seconds after completion, plus 30/60/120-second rate-limit backoff, to confirm known complete bodies by SHA-256 digest. Voluntary post-freeze confirmation shares that guard/backoff and uses six-second spacing within a 20-second window. Generation alone never confirms storage. No second periodic upload writer, private scheduler access, or long scheduling workaround is used.

The initial one-second attempt and bounded retry returned RateLimitExceeded. Correction 01 proved the supported five-second path in two independent peers: Writing revision 17 (3,789 bytes, both authors' private drafts), Review revision 28 (6,939 bytes, invalid vote and Review Done) were exactly confirmed. Maximum sampled confirmed age through those observations was 8,750 ms; runtime MaxSize remained 10,000,000 bytes. An ordinary peer's public Writing snapshot contained no host draft and no staged canonical checkpoint.

Bootstrap now activates ConfigureRecovery. SDK upload failure can still terminate its internal async-void scheduler; 2.5.1 has no public retry/restart hook. This limitation is not hidden by a second writer. Recovery exposes confirmed revision, current/max sampled confirmed age, and a freshness flag. ImportStagedRecovery requires the trusted host-loss detection UTC timestamp and rejects missing, future-dated, or older-than-15-second state at that timestamp. The later host-wait grace period is deliberately excluded from freshness age. Task 4 must retain the detection timestamp and display a usable failure when import rejects state; it must not resume from arbitrary old state.

Full host election, verified connection-ID rebinding, peer reconnection, crash proof, and gameplay resume remain task 4. Existing public snapshots/masking and canonical private data remain separate. No silent truncation or player build was introduced.

## Current readback pressure limit

[Correction 02](changes-02.md) supersedes correction 01's five-second ordinary readback interval; SDK uploads remain five seconds. Confirmation retains only eight recent body digests, so delayed readback can acknowledge its known generated revision without extra canonical-state copies. One two-peer Waiting observation made four reads, generated through revision 11 and confirmed revision 7 with a 2,394-byte payload and no storage rate-limit warning. Maximum sampled host-confirmation age was 25,490 ms. This is receipt-polling age, not evidence that the stored latest checkpoint was that old; the existing 15-second capture-at-detection import gate is unchanged. The ring-digest correction passed a focused deterministic receipt check after this live observation; it was not followed by a second live run.

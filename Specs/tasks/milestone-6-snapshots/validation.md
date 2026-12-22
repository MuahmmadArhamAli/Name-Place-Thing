# Milestone 6 task 3 validation — partial, blocked

Date: 2026-12-14. Unity 6000.0.68f1; installed Multiplayer Services 2.5.1 (`com.unity.services.multiplayer@c038e5337965`). Main MCP instance `Name_Place_Thing@11a46f3c641e454e`, independent MPPM instance `mppma5518436@8d3cb7cd5d3d560c`. No desktop control or player build.

## Minimal custom-handler storage/handoff proof

An Editor-only probe created a separate private WSS Relay session with custom IMigrationDataHandler and one-second upload interval. The other MPPM instance joined successfully. Generate ran repeatedly (observed count 13). Runtime Lobby MigrationDataInfo.MaxSize was **10,000,000 bytes**. A 22-byte payload was explicitly uploaded with an awaited IHostSession.SetHostMigrationDataAsync. The host's service Host property was then assigned to the connected peer and saved.

The successor reported `applied=1 data=checkpoint-probe-v1:27 host=True state=Connected NGOserver=True`. This proves the minimal custom handler's Lobby storage and successor Apply path for that tiny payload, and an NGO server on the successor. It does not prove crash recovery, peer reconnection after transfer, gameplay restoration, deterministic election, or a complete phase payload. A warning occurred: `[Multiplayer]: NetworkManagerSession.StopAsync: Called after dispose.`

## Focused owner/codec checks

A bounded in-Editor check passed:

- Writing private accepted draft content and committed version roundtrip; stale same-version draft rejected; remaining writing duration preserved at a different clock origin.
- Review invalid vote, Done, answer validity, and remaining category duration roundtrip; departing-author canonical answer retained.
- Scoring total and identity roundtrip; completed award remains idempotent after import.
- Confirmation stays zero after Generate and advances only with service-style readback.
- Staged state is detached from a caller's mutable copy; duplicate revision, old authority epoch, and unknown schema are rejected.

The codec fixture was 166 bytes. These are owner-level serializer/rule checks, not a full live Writing/Review restore. The bounded source used is retained outside Unity compilation in [checks/CheckpointTransportProbe.cs](checks/CheckpointTransportProbe.cs). Temporary probe scripts and their new Editor asset sidecars were removed from Assets.

## Complete-payload live gate: failed

The wired game was hosted and joined via the existing uGUI input fields and button callbacks on the two independent MCP instances. Both displayed Connected and the 2/2 waiting roster. The host generated a **2,105-byte complete Waiting checkpoint**, below the runtime 10 MB limit. No canonical private gameplay payload was sent by a public RPC.

The SDK automatic upload failed:

```
SessionException: Upload migration data failed
LobbyHandler.UploadMigrationDataAsync / UploadTask (LobbyHandler.cs:804)
HostMigrationHandler.UploadHostData (HostMigrationHandler.cs:151)
```

The SDK schedules the next upload only after that await succeeds; this async-void failure therefore stops its periodic loop. A single bounded explicit complete-payload retry produced:

```
M6 bounded full upload bytes=2357 status=Faulted error=RateLimitExceeded message=Upload migration data failed
M6 bounded tiny upload bytes=22 status=RanToCompletion error= message=
```

Both retries were in the same room. The later tiny non-JSON probe body was correctly rejected by codec readback. Full **ConfirmedRevision remained 0**. This demonstrates a current one-second cadence/service constraint, without proving payload size is the sole cause. No additional retries or broad service debugging were performed.

Maximum observed confirmed complete-checkpoint age and a crash-loss interval are **unavailable** because no complete checkpoint was acknowledged. The configured generation interval is one second after successful SDK upload; actual sustainable cadence is not established. No claim of lossless or phase-complete recovery is made.

## Safe stopping state / remaining work

Automatic activation is disabled: Bootstrap does not call Session.ConfigureRecovery. Explicit exports/imports and the private codec remain available; normal sessions do not opt into the new migration scheduler/readback. Public gameplay snapshots retain their existing projection/masking paths. Both instances were stopped after the check. Existing asset GUIDs and task 1/2 changes were preserved.

A focused correction must establish a sustainable complete-payload upload cadence and failure handling/confirmation without concurrent overwrite, then repeat live complete Writing and Review checkpoint exchange. Task 4 must implement verified connection-ID rebinding before Match.ResumeRecovery can publish; its guard refuses old unauthenticated mappings. Epoch acceptance/import APIs are scaffolding for that owner-driven transfer, not an implemented host election or resume flow. Ordinary peer/late-join canonical-data privacy is source-separated, but a live Writing privacy proof, complete history/chat import check, and complete phase restore remain unverified.

Final Unity compilation / Console result is recorded below after probe cleanup.

After cleanup, main Editor compilation finished (is_compiling=false, no pending domain reload); Console returned zero error entries. No compile failure remains in the dormant implementation.


## Correction 01 — supported five-second delivery passed

This section supersedes the disabled-activation stopping state above. The earlier one-second failure evidence is retained as history. No package scheduler workaround was shipped.

The normal SDK WithHostMigration path was configured at five seconds for both independent MCP peers, with a single sequential SDK writer and bounded five-second host-only readback. The explicit codec confirmation now requires byte-for-byte equality with its current detached complete payload, rather than merely matching a plausible source header. Both instances joined the same actual game room through the existing uGUI fields/buttons. Settings were three categories, 60-second Writing, and 300-second category Review, to keep the focused check within one category.

| Observed state | Captured and confirmed revision | Payload | State evidence |
| --- | ---: | ---: | --- |
| Waiting | 4 | 2,086 bytes | Complete configured room state; no upload errors |
| Writing | 17 | 3,789 bytes | Two accepted authors; both canonical private draft sets present in stored private bytes |
| Review | 28 | 6,939 bytes | One invalid voter and one Review Done retained in the exact confirmed checkpoint |

The peer's own Writing public LobbySnapshot did not contain the host's `Walnut` draft, and the ordinary peer had `HasStagedCheckpoint=false`. Both authors entered multiline drafts through their uGUI answer inputs. A peer invalid vote and Review Done were sent through the visible review button callbacks. These were actual phase payloads, not the tiny probe fixture. Payloads were below the runtime **10,000,000-byte** migration limit, without truncating drafts/history.

At Writing revision 17, sampled confirmed age was 4,808 ms; at Review revision 28 it was 3,902 ms. **Maximum sampled confirmed age through those observations was 8,750 ms**. The successful run reached confirmed revision 28 with no Console error or warning; individual intervening readback revisions were not all recorded. Five seconds is the smallest tested successful cadence; intervals between one and five seconds were not tested, so this is not a claim of the service's absolute minimum. The generation cadence is five seconds after an SDK upload succeeds; confirmation adds bounded polling/network delay. The sampled age is not a guaranteed crash-loss maximum on all devices/networks.

Bootstrap activation is now enabled as directed after the full Writing/Review path passed. The handler is registered through the standard WithHostMigration path on host and join, retaining the successor Apply/network restart mechanism already shown by the earlier tiny handoff. There is no second writer, no near-disabled/long SDK interval, and no private package API access.

SDK 2.5.1's upload failure still escapes its async-void loop and prevents the next schedule; no public retry/restart hook exists. The five-second proof did not trigger another failure. This limitation remains explicit rather than claiming unsupported retry handling. Task 4 can inspect `Recovery.ConfirmedRevision`, `ConfirmedAgeMilliseconds`, `MaximumObservedConfirmedAgeMilliseconds`, and `IsConfirmedCheckpointFresh`. A staged import requires a trusted `hostLossDetectedUnixMilliseconds` and rejects absent state, capture time after detection, or age greater than **15,000 ms at detection**. Waiting 20 seconds for the original host does not count against that saved-at-detection freshness test. Task 4 must visibly fail recovery if this guard rejects the checkpoint.

A focused edit-time guard check passed: 14,999 ms accepted; 15,001 ms and a capture timestamp after detection rejected. Final source review found only the normal five-second registration and one readback loop. Main Editor compiled with zero Console errors or warnings; `git diff --check` passed. Both play instances were stopped. No additional broad tests, desktop control, or player builds were used.

This correction does not prove full takeover after host loss, connection-ID rebinding, cross-device clock alignment, restored gameplay, or complete history-heavy payload sizing. Those remain the documented transfer/integration limits.


## Correction 02 — reduced migration-storage request pressure

Integrated task-5 validation later observed three download RateLimitExceeded warnings followed by an SDK upload exception while ordinary readback and upload both ran every five seconds. This correction preserves the SDK's only writer and changes ordinary readback to **20 seconds after request completion**. A readback RateLimitExceeded backs off **30/60/120 seconds**, capped at 120. A valid storage read clears that consecutive-rate-limit backoff. All reads share one in-flight guard; stale room-generation completions do not reschedule the current room.

Voluntary host transfer still waits for a revision generated after freeze. It requests readback no sooner than **six seconds after freeze**, with six-second spacing after completed transfer reads and the same rate-limit deadline. It never bypasses the backoff or overlaps an ordinary request. The confirmation deadline is now **20 seconds**, consistently replacing the old 12-second window. The existing catch path cancels transfer and resumes gameplay when no post-freeze receipt arrives in time. This timeout path was source-reviewed; a full voluntary handoff/cancellation was not repeated.

One light independent two-peer MCP observation was performed in an actual connected Waiting room through the existing UI host/join fields/buttons. At the final sample:

```
readAttempts=4
readDelay=16.2216256000029
generated=11
confirmed=7
bytes=2394
ageMs=25490
maxAgeMs=25490
RecoveryStorageError=(empty)
Recovery.LastError=(empty)
```

The Console contained **zero error/warning entries during this observation**, including no migration-storage RateLimitExceeded. This is a small Waiting-state observation, not a stress result. The observed **25,490 ms host-confirmation age** includes the longer receipt interval and a receipt rejected by the earlier latest-only comparison. It does not establish that SDK storage stopped receiving its five-second uploads. No service-limit violation was forced, and this correction does not prove that 20 seconds eliminates rate limits on all networks or three-peer flows.

That latest-only comparison miss was addressed after the single live run: the codec now retains a bounded ring of **eight SHA-256 digests** of complete generated bodies. A readback must match the recorded digest of its exact schema/epoch/source/room/revision body; Generate alone still never confirms anything. No extra canonical-payload copies are retained. A focused in-Editor check passed delayed known receipt acceptance, tampered-body rejection, eviction after eight newer revisions, and clearing receipts on Reset. Check source is retained outside Assets in [checks/RecoveryReceiptChecks.cs](checks/RecoveryReceiptChecks.cs). The temporary Editor check asset was removed. No second live run followed that change.

The **15,000 ms captured-at-host-loss freshness gate is unchanged** because successor download freshness differs from the host's receipt-polling age. Actual accepted state loss is still bounded by that capture-age policy when clocks/detection align, rather than by this longer ordinary confirmation interval. If the SDK's known no-retry upload fault stops uploads, a stale downloaded checkpoint remains rejected visibly. The reduced read pressure does not fix that SDK implementation limitation.

Final main Editor compilation finished without C# errors. One MCP tooling warning, `WebSocket is not initialised`, appeared during a later script-domain reload, outside the live service observation. It was not a migration-storage warning. Both peers were stopped; no desktop control, broad test suite, or player build was used.

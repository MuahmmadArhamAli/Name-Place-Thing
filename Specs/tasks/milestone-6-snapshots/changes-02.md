# Review correction 02: migration storage request pressure

Status: implemented; focused receipt checks and compilation passed. One light two-peer observation completed without storage rate-limit warnings. Lead review remains.

The three-peer task-5 run logged three `RateLimitExceeded: Download migration data failed` readback warnings and then an SDK `Upload migration data failed` exception. `SessionSystem` currently reads Lobby migration storage every five seconds while the SDK also uploads every five seconds. This is a concrete risk to the confirmed checkpoint needed for voluntary transfer.

Reduce ordinary readback pressure with a simple bounded interval and backoff on rate limit. Keep the SDK as the only writer. During a voluntary transfer, confirm a post-freeze revision with a bounded, nonoverlapping readback schedule that respects service errors; cancel the transfer and resume gameplay if confirmation cannot be obtained. Do not falsely confirm a revision from `Generate()` alone. Adjust the freshness policy only if the new observed cadence requires it, and document the resulting possible state loss. Keep missing/stale checkpoint failure visible.

Run focused source/compile checks and one light two-peer live checkpoint observation if the service permits. Record exact request cadence, revision/age, and any remaining rate limit. Preserve task-1/2/4 behavior, GUIDs, and unrelated changes. Do not make a build or use desktop UI control.

## Implemented correction

The SDK remains the sole writer at five seconds. Ordinary host readback now waits 20 seconds after a completed request; rate-limit failures impose 30, 60, then at most 120 seconds of backoff. The same in-flight guard/deadline is shared by ordinary and voluntary-transfer reads. Voluntary transfer waits at least six seconds after freeze for a post-freeze SDK upload and uses six-second spacing after completed reads, without bypassing service backoff. Its former 12-second receipt window is now consistently 20 seconds. If a post-freeze revision cannot be confirmed by that deadline, the existing failure path cancels transfer and resumes gameplay.

Readback confirmation accepts only a known generated complete body, verified against a bounded ring of eight SHA-256 content digests. This handles an older completed storage revision after a newer Generate call without retaining multiple canonical payload copies or confirming a generated revision alone. Digests clear when revision/authority resets.

The 15-second captured-at-host-loss freshness policy is unchanged. A slow ordinary receipt poll can show a host-confirmation age above 15 seconds even while SDK uploads remain recent; the successor still checks the actual downloaded checkpoint capture timestamp against host-loss detection. Missing or stale stored state remains a visible transfer failure.

See the correction-02 evidence in [validation](validation.md). No live rate-limit injection or full voluntary transfer was repeated in this bounded correction.

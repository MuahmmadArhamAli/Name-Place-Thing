# Review correction 03: retry service removal after Kick

If `SessionSystem.RemovePlayerAsync` fails after a verified Kick, the target is disconnected and kept banned locally, but the host has no way to retry service removal because the target has left the roster. Retain the pending authenticated identity for the current room and provide one visible retry action through Bootstrap/UI, or an explicit bounded automatic retry with a visible final failure state. Clear pending cleanup on success or room teardown. Keep the ban in place throughout. Verify the retry path with a focused service-failure simulation and ensure a delayed retry cannot affect a newly created room.

## Implementation record — 2026-12-10

Implemented bounded automatic retries without changing the UI or scene. Session retains pending removal identities and retries a failed removal twice, after one and two seconds. Bootstrap disconnects the target after the initial attempt, reports retry progress, then reports cleanup success or terminal failure after three total attempts. The ban remains throughout; pending cleanup clears on success or teardown. Each delayed attempt checks the captured Session reference and room generation before making a service call, and Bootstrap suppresses stale completion messages after a room change. Final Unity compile and focused failure/delayed-teardown validation are pending with the integrated validator.

## Final validation — 2026-12-10

Main Unity compilation passed after temporary clone bridge removal and a main AssetDatabase refresh: compiling=false, scriptCompilationFailed=false, sceneDirty=false, Console errors=0. Player2 last query was stopped, not compiling, no compilation failure, clean scene; it retained two Services Wire websocket errors from the earlier live run. The temporary bridge and .meta are removed; no gameplay or saved scene changes were made by the final validator.

Source review confirms the bounded retry count, retained ban/pending identity, teardown clearing and captured Session/generation checks. Focused service-failure/retry success/terminal failure and delayed retry across room replacement are **unrun**: no safe injectable service seam exists, and no production mutation or real service-removal attempt was used to force failure. This correction's runtime acceptance remains incomplete. See the [validation record](../milestone-2-ui-validation/validation.md) for exact cleanup/compiler observations.

## Safe absent-member probe — 2026-12-10

A later Unity MCP probe created the disposable private room `Retry Safe Probe` with only the host connected. A random 28-character synthetic identity `NPTProbee60cb8a5ffcc406593c3` was verified absent from Sessions and different from the host before invoking Session.RemovePlayerAsync. The call unexpectedly returned true: ban=true, membership=false, pending=false, and host feedback remained `Connected.` Thus removing an absent identity succeeds on the installed service path and cannot safely simulate removal failure. The probe stopped there; no real player was removed and no targeted RPC or retry was invoked. Failure/retry and delayed replacement acceptance remain unrun.

Deleted/left the disposable room through LeaveAsync (completed=true, empty room name, listening=false, generation advanced 1→2) and stopped Play mode. Final main state: playing=false, compiling=false, scriptCompilationFailed=false, sceneDirty=false. Console contained one Services Wire websocket error timestamped 15:25:40, `The header part of a frame could not be read.` No script or saved scene edits, desktop control, player build, or persistent helper were used.

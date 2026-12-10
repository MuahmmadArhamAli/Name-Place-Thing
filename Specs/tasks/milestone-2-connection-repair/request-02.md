# Request 02: clone join crash and startup latency

Status: implementation authorized by the user's follow-up.

The user's Player 2 MPPM clone throws `NullReferenceException` in `BootstrapUiSystem.Render` at line 87, the new `SettingsDetails.text` assignment, during a received lobby snapshot. The clone cannot complete join. The user also observes roughly 0.9 seconds until the service is ready and another roughly 10 seconds for NGO/Relay, and asks whether preparing them at application start could eliminate that delay. The supplied warning repeats `GameObjectsNetcodeNetworkHandler.StopAsync: Failed to stop session: session was never started` during cleanup.

## Required correction

Repair the new UI label binding for the saved scene and MPPM clone. A stale or absent serialized reference must not throw from `Render` or disrupt an NGO RPC. Prefer an explicit, safe fallback and a way for both main and clone to load the updated scene; do not make a silently blank client screen. Confirm the label object and component exist in the saved scene and builder. Then run host/join/Ready/Start through two instances if Unity is usable, inspecting clone Console.

Evaluate initialization latency against actual installed Sessions/Relay/NGO lifecycle. If service/Auth initialization can safely start at app entry and improve the measured 0.9-second segment, implement it without making initial UI unusable. Determine whether Relay allocation and NGO start require a concrete room/session; do not start a dummy network or claim its latency can disappear if the APIs require room-specific setup. Do not weaken verified identity admission or add a second stack. Record stage timings and remaining delay. Handle the repeated package cleanup warning only through supported project lifecycle changes; do not modify package cache.

## Acceptance

No `BootstrapUiSystem.Render` exception on either player with the saved scene; client reaches an admitted roster, can Ready, host sees it and can Start after both Ready. Normal leave and a failed join leave the entry usable. Report which latency can be moved earlier and which remains room-specific, with observed timings where a live run succeeds. If MPPM remains blocked by stale clone compilation, state that precisely and do not claim a live pass.

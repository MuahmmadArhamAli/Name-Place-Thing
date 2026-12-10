# Milestone 2: rooms and lobby

Status: complete for now by user acceptance on 2026-12-10, with the controlled service-removal failure/retry check explicitly unrun. See [Request 01](request-01.md). Authenticated Kick and same-identity rejoin prevention passed live two-instance checks; the user confirmed testing the other remaining behavior.

## Player-visible result

A player creates a public or private room, or joins one from a public list or private code. In the room, everyone sees the same settings, categories, roster, and Ready marks. The host can edit settings, kick another player, and start only with at least two players and every player Ready. A started public room remains discoverable as **Ongoing — Round 1**. The milestone stops at that shared start state; writing gameplay begins in milestone 3. The flow uses basic Unity uGUI with useful errors and empty states, not Console messages as its interface.

## Tasks and order

1. [Room discovery and connection](../milestone-2-rooms/implementation.md): public/private Sessions, browse and refresh, join/leave, creation-time 2–20 cap, and service listing status.
2. [Authoritative lobby rules](../milestone-2-lobby/implementation.md): settings and categories, roster, Ready, host Start gate, kick, and server-owned Ongoing/Round 1 state.
3. [Basic UI and multiplayer validation](../milestone-2-ui-validation/implementation.md): wire the Unity scene to those contracts and record a two-instance Multiplayer Play Mode check through Unity MCP.

Complete the service contract before wiring lobby publication; complete the lobby presentation and command contract before final UI wiring. Tasks may be drafted independently, but implementation should avoid simultaneous edits to shared Bootstrap files.

## Integration decisions

- `BootstrapSystem` is the sole bridge. Session owns Unity Services calls, Match owns game rules and NGO authority, and UI sends intents and renders the root's presentation. Keep the existing scene, NetworkManager, and ownership hierarchy.
- The host chooses room name, visibility, and cap at creation. The cap remains fixed for that room and appears read-only in the lobby. Other settings and categories can change while Waiting; an accepted change clears Ready marks. A new join also clears Ready marks.
- Match validates a host kick. Bootstrap coordinates Match roster removal with Session removal and a room-lifetime ban keyed by authenticated service identity. The implementation must verify the installed Sessions/NGO APIs and handle a join racing with a kick. A transient NGO client ID is insufficient as a ban identity.
- The server accepts Start only when all current players are Ready. It freezes settings and publishes Ongoing/Round 1 through Bootstrap to Session. A metadata publication error is visible and retryable without reversing the authoritative start.
- A player joining the Ongoing marker can observe room state but cannot participate in a writing round yet. Milestone 3 defines round participation and late-join waiting. Host migration and phase-specific departure effects are later work.

## Milestone review gate

Review the implementation diffs against all three task specs and the Unity coding conventions. Use Unity MCP with independent Multiplayer Play Mode instances to observe public discovery, private code join, capacity, settings synchronization, Ready/start rejection and success, kick and same-identity rejoin rejection, and Ongoing/Round 1 visibility. Inspect each instance's actual UI/presentation state and Unity Console errors; record exact results in the UI task's `validation.md`. No PC desktop control or local player build is part of this milestone's validation. Do not mark implementation complete from a compile or single-instance test alone, and report any unavailable MCP capability honestly.

## Review of the plan

The task boundaries keep Unity Services, server rules, and presentation in their existing owners. Manual Refresh and one entry/room UI flow avoid extra polling and screens. The cap is fixed at creation so the session admission limit and lobby display cannot drift. Ongoing/Round 1 is a shared start marker, not a fabricated writing round. Before implementation, verify installed Sessions discovery, metadata, removal, identity, and admission APIs; those are concrete integration dependencies, not grounds to silently reduce the player-visible behavior.

## Implementation review — 2026-12-10

The three delegated tasks implemented the Session adapter, server-owned lobby rules, and basic Unity uGUI scene. I reviewed the owner contracts, Match/Bootstrap/Session flow, UI code, Unity `.meta` sidecars, and the [live multiplayer validation record](../milestone-2-ui-validation/validation.md). Written corrections addressed joined-private visibility, readable validation text, stable category IDs, stale settings feedback, and disconnected-entry recovery. `git diff --check` passed. Final Unity refresh reported no compile failure and zero Console errors in the main and Player 2 instances; no desktop control or player build was used.

Two independent Multiplayer Play Mode instances passed public discovery and join, private code join and exclusion from public results, shared settings/categories, Ready gating, synchronized Ongoing/Round 1, late join to that marker, and Leave/host-loss UI. A third instance was attempted for full-room admission but did not finish loading, so the rejection case is unrun. The text-area category editor retains IDs for separate rename or reorder actions; a combined rename and reorder in one Apply can create a new ID.

**The milestone is not complete.** The installed Sessions NGO path does not expose a trustworthy mapping from an NGO client ID to an authenticated Sessions player ID. Kick therefore fails visibly rather than remove or ban an unverified identity. Authenticated removal, room-lifetime rejoin ban, and its admission-race check still require a verified identity-binding design and live validation. The `SessionSystem` removal helpers are present but not used by the blocked Kick path. See the task records for exact API findings and remaining checks.

## Authenticated Kick follow-up review — 2026-12-10

The preceding blocked-Kick paragraph describes the first implementation pass. [Request 01](../milestone-2-lobby/request-01.md) supersedes it: a one-time NGO challenge is proven through a service-owned Sessions player property before a client enters the active roster. I reviewed the sender-bound challenge, claimed-member-only comparison, verified client-to-service identity map, ban-before-removal order, disconnect cleanup, and room-generation guards in the actual code. The [live validation record](../milestone-2-ui-validation/validation.md) shows Waiting and Ongoing Kick, target reason, service removal, same-identity code/list rejoin rejection, client Kick rejection, and a distinct identity's voluntary leave/rejoin all passed through two independent MPPM instances. These are observed service/network flows, not injected snapshots.

[Correction 03](../milestone-2-lobby/changes-03.md) adds two bounded automatic service-removal retries with a visible final result and room-generation checks. Final main Unity compile and Console check passed after the temporary clone bridge was removed; main scene is clean. Runtime service-failure/retry and delayed-room replacement tests remain unrun because there is no safe service failure injection seam. The clone retained two Unity Services Wire websocket errors during repeated removal/rejoin; the successful flows continued, but recurrence is unresolved. Full-room admission rejection also remains unrun because a third MPPM instance did not finish loading. No desktop control or player build was used. Keep the milestone at partial validation until those gates are exercised.

A later safe probe in a disposable private room called service removal for a synthetic identity confirmed absent from the room. Unity Services returned success, so it did not exercise the retry path; no real player was removed. The room was deleted and Play mode stopped with a clean scene. That probe produced another Services Wire websocket error. Details are in the [validation record](../milestone-2-ui-validation/validation.md); the runtime failure/retry gate remains open.

## User acceptance — 2026-12-10

The user confirmed they tested the other remaining behavior and authorized marking Milestone 2 done for now. This supersedes the earlier partial-validation status. The controlled service-removal failure/retry and delayed-room runtime check was not run and remains the one accepted validation exception; no pass is inferred from source inspection or the absent-member probe. The user-provided test confirmation is not presented as an agent-observed MCP result. See [Request 01](request-01.md).

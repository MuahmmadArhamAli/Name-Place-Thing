# Session handoff: why do clients keep disconnecting?

Date: 2026-12-23. Status: **cause unknown, nothing changed yet.** This is a fresh investigation. It is based only on what was observed and checked on 2026-12-23. Older connection notes in `Specs/tasks/` (for example `relay-review-disconnect`, `connection-diagnostics`, `milestone-2-connection-repair`) were written against older code. Treat them as unverified and don't start from their conclusions.

## Goal

1. Find out **what actually causes** clients to drop out of a room, with evidence, not guesses.
2. Propose **how to fix it**, and prove the fix by running a full match with 3–4 players and no unexplained drops.

Gameplay bugs from the QA pass (scoring, UI, rules) are out of scope. They're listed in `Specs/Issues/qa-test-report-2026-12-23.md` and will be fixed later.

## What was observed on 2026-12-23

Setup: the main editor was the host, plus three Multiplayer Play Mode (MPPM) virtual players. Everything ran on one Windows PC, Unity 6000.0.68f1. Instances were driven through Unity MCP (`execute_code`).

### The drops

- **Clients drop every 1–3 minutes, then auto-reconnect.** The client's `ConnectionDiagnostics` log shows one of two causes:
  - `transport event=disconnected scope=local code=ProtocolTimeout`
  - `transport event=failed source=ngo_transport_failure`, followed by `TransportShutdown`. Unity logged `Failed to establish connection with the Relay server` and `Transport failure! Relay allocation needs to be recreated`.
- **Times seen, measured from each client's join or reconnect attempt:** ProtocolTimeout at about 68 s and 76 s, and once about 37 s into a reconnect. Transport failure at about 83 s and 105–106 s.
- **It happens with no input at all.** With nothing sent to any instance for about 2 minutes, the host's NGO client ids changed from `0,5,6,7,8` to `0,7,8,9`.
- **Several drops happened at the moment the host pressed Start.**
  - Run 2: Ava and Cid both had `ngo_transport_failure` within about 0.6 s of each other, right at Start. All three clients dropped, and round 1 was played by the host alone.
  - Run 3: Ava dropped again right at Start.
- **The host often doesn't notice.** When a client comes back, the host logs `peer_identity_verification … replacedPreviousConnection=true`. So the client stopped hearing from the host (and timed out) while the host still thought the client was connected. Host-side `scope=peer code=ProtocolTimeout` lines also appear, but fewer of them.

### Second, separate failure: rate-limited admission

Joining or reconnecting sometimes ends with `status=Disconnected msg=Room identity verification failed: request_rate_limited`. This happened 3 times, for example when three players joined within about 10 s, or when several reconnected at once. The player was dropped with no retry.

Likely related code:
- `SessionSystem.cs` around line 500: a `session.RefreshAsync()` call for every identity proof.
- `BootstrapSystem.cs` around lines 636–639: the peer is rejected on failure.

This is a confirmed cause of disconnects, but a different one from the transport drops above.

### What was ruled out (measured)

- **Editor freezes.** An `EditorApplication.update` gap monitor on the host and on one clone recorded a worst gap of **0.044 s** (host) and **0.113 s** (clone) over 75 s. Frame times logged at transport failure were 54–104 ms.
- **Message size.** The host saved legal settings (20 categories with maximum-length text), giving a 7,721-character lobby snapshot (about 15 KB as an NGO UTF-16 string). It reached the client intact. The transport's `MaxPayloadSize` is 6144, so NGO does fragment large messages.
- **The MCP test tooling.** Drops happen while no MCP commands are sent.

### Not ruled out yet

- **Editor or MPPM-only behaviour.** All four instances were on one machine; it was never tried with standalone builds or phones.
- **Relay over WebSockets (WSS) itself.** The game forces WSS and was never compared with UDP/DTLS.
- **Host send-side backpressure.** Drops cluster at Start, when the host sends several full snapshots at once, and the host keeps the connection while the client times out. This was not measured: no UnityTransport send-queue, reliable-window or `NetworkDriver` error counters were captured.
- **Earlier runs were contaminated.** Before the fix below, the clones could not load any textures. Drops continued after the fix, but the first two runs are weaker evidence.

## Facts checked in the code today

- **Packages:** `com.unity.netcode.gameobjects` 2.14.0, `com.unity.services.multiplayer` 2.5.1, and `com.unity.transport` 2.7.4 (resolved in `packages-lock.json`).
- **UnityTransport in `Assets/Game/Scenes/Bootstrap.unity`, around line 1871:**
  - `MaxPacketQueueSize` 128
  - `MaxPayloadSize` 6144
  - `HeartbeatTimeoutMS` 500
  - `ConnectTimeoutMS` 1000
  - `MaxConnectAttempts` 60
  - `DisconnectTimeoutMS` 30000
  - `UseWebSockets` 0 in the scene
- **`SessionSystem.Initialize`** (`Assets/Game/Session/Core/SessionSystem.cs`, around lines 93–111):
  - Sets `transport.UseWebSockets = true`.
  - Raises `MaxPacketQueueSize` to `PACKET_QUEUE_CAPACITY`.
  - Subscribes to `OnTransportEvent`, `OnTransportFailure`, and the NGO client and server callbacks.
- **Session options:**
  - Create uses `options.WithRelayNetwork()` and `WithNetworkOptions(new NetworkOptions { RelayProtocol = RelayProtocol.WSS })` (around lines 135 and 266).
  - Host migration is enabled on both create and join (`WithHostMigration(..., RECOVERY_UPLOAD_SECONDS, 10 s)`). The SDK uploads recovery data periodically, and one upload failed during the test with `SessionException: Upload migration data failed`. Check whether these uploads line up in time with drops.
- **Snapshot traffic:**
  - `MatchSystem.PublishState` (around line 1229) sends the full lobby snapshot as one JSON string RPC to every admitted client, on every state change.
  - `ReceiveSnapshotRpc` is at around line 1289.
- **Diagnostics:** `ConnectionDiagnostics` lines come from `Assets/Game/Session/Core/ConnectionAttempt.cs`.

## Suggested approach

1. **Reproduce cleanly and measure first.**
   - Use the host plus 1 client, then plus 3 clients.
   - Record exact timestamps of every drop on both sides, both sides' `NetworkManager`/UTP state, and how many messages and bytes the host sends per second, especially around Start.
   - Read the installed package source under `Library/PackageCache` (UTP `RelayLayer`, WebSocket layer, NGO `UnityTransport`) to see which errors are swallowed. Log them from project code; **don't edit PackageCache**.
2. **Split the problem with A/B tests**, one variable at a time:
   - 2 vs 4 players.
   - Lobby kept idle vs a match in progress.
   - Snapshot sending throttled or batched vs as-is.
   - WSS vs UDP/DTLS.
   - Editor/MPPM vs standalone Windows builds. **Ask the user before making builds.**
   - Host migration uploads on vs off.
3. **Settle the cause, then propose a fix with evidence.** Examples: reduce or batch host traffic, tune transport settings, switch protocol, or fix how the host notices dead peers. Also fix the rate-limited admission with retry and backoff.
4. **Verify.** Run a full match (Ready → Writing → Review → Scores → Final) with 4 players for well over 3 minutes with no unexplained drops, and record the results in this folder.

## Practical notes for driving the instances (learned today)

- **Main editor build target must be Windows.** It was switched from Android to StandaloneWindows64 today. If the main editor is on Android, the read-only MPPM clones can't import textures and show no art ("Asset Database is set to Read Only…"). Switch back to Android only for APK builds.
- **Never use `manage_camera(action="screenshot")` in Play mode.** It paused the main editor, MPPM paused every player with it, and after about an hour all Relay connections were dead. To see the UI, switch root canvases to Screen Space Camera, render a temporary camera into a 540×1140 RenderTexture, save a PNG, then switch the canvases back. That worked well.
- **All instances share PlayerPrefs.** A profile set in one instance changes the others, so call `SetProfile` right before each `Host`/`Join`. Restore the user's real profile afterwards: `Profile.Name = "Arham"`, `Profile.Face = "^_^"`, `Profile.Color = 3`.
- **Stagger joins by about 15 s** to avoid the Lobby rate limit, unless you are testing that issue.
- **Clone MCP bridges sometimes disappear** for a few seconds ("instance not found"). Wait about 5 s and retry. Instance ids from today:
  - main: `Name_Place_Thing@11a46f3c`
  - clones: `mppmc32955e8@d4a76eec`, `mppma5518436@8d3cb7cd`, `mppm02b68f35@5a1eba32`
- **`execute_code` compiles as C# 6 (CodeDom).** Read state through reflection on `BootstrapSystem` private fields: `_status`, `_message`, `_lobby`, `_joinCode`, `_isHost`, `_matchError`. Drive the game through its public methods: `Host`, `Join`, `JoinRoom`, `RefreshRooms`, `SetReady`, `StartMatch`, `EditAnswer`, `SendChat`, `Kick`, `Leave`.
- **Frame-gap monitor:** add an `EditorApplication.update` delegate that tracks the largest gap in `EditorApplication.timeSinceStartup`, and store the array with `AppDomain.CurrentDomain.SetData`. It's removed on the next script reload.
- **Don't run game scoring code on the main thread when testing.** Known scoring inputs loop forever. Use `Task.Run` with a timeout, then `EditorUtility.RequestScriptReload()` to clean up.
- **Follow the project skills:** unity-mcp-orchestrator, unity-coding-conventions, and delegate-and-review. There is unrelated uncommitted work in the repo; don't reset or overwrite it.

## Prompt for the next session

> Investigate why multiplayer clients keep disconnecting in `D:\Projects\Name_Place_Thing` (Unity 6000.0.68f1, NGO 2.14.0, Multiplayer Services 2.5.1 Sessions + Relay forced to WSS, Unity Transport 2.7.4). Start by reading `Specs/tasks/connection-drops/session-handoff.md`. It's a fresh write-up of what was observed on 2026-12-23. Treat older connection notes in `Specs/tasks/` as unverified and don't start from them. Use the unity-mcp-orchestrator, unity-coding-conventions and delegate-and-review skills. I'm running the main editor plus three Multiplayer Play Mode virtual players, all reachable through Unity MCP.
>
> The symptom: clients drop every 1–3 minutes with `ProtocolTimeout` or an NGO transport failure ("Failed to establish connection with the Relay server"), often right when the host presses Start. The host often still thinks they're connected. Editor freezes, message size and the MCP tooling have been ruled out. Separately, joins and reconnects sometimes fail with `request_rate_limited` during identity verification and are not retried.
>
> Your job is to find the actual cause with measurements, not guesses. Reproduce it, instrument both host and client (transport and NGO errors, send volume around Start, drop timestamps on both sides), and run A/B tests one variable at a time: player count, idle vs in-match, snapshot throttling, WSS vs UDP, host migration uploads on/off, and Editor vs standalone. Ask me before making player builds. Then tell me what causes the drops and how to fix them, including retry/backoff for the rate-limited admission. Prove the fix with a full 4-player match running well over 3 minutes with no unexplained drops.
>
> Don't edit `Library/PackageCache`. Don't fix the unrelated gameplay bugs in `Specs/Issues/qa-test-report-2026-12-23.md`. Don't reset uncommitted work. Keep the main editor on the Windows build target while testing, and don't use `manage_camera` screenshots in Play mode, because they pause every instance. Write your findings to `Specs/tasks/connection-drops/`.

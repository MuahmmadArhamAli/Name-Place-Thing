# Connection drops: findings and fix

Date: 2026-12-23. Setup: main editor host plus three MPPM virtual players on one Windows PC, Unity 6000.0.68f1, NGO 2.14.0, Multiplayer Services 2.5.1, Unity Transport 2.7.4. All times are UTC.

## Verdict

There are three independent causes. The first is the one behind the in-match drops; the other two made the picture confusing.

1. **The WebSocket (WSS) Relay path in Unity Transport 2.7.4 loses client connections, and never repairs them.** During a match, each client's TCP/TLS/WebSocket connection to the Relay server is torn down within seconds of a host hitch plus a burst of snapshots (Start, admissions, phase changes). Unity Transport's `RelayLayer` does not reopen a failed underlying connection:
   - if the Relay link is younger than 60 s (`ConnectTimeoutMS` 1000 × `MaxConnectAttempts` 60), the client silently stops receiving and NGO reports `ProtocolTimeout` 30 s later (`DisconnectTimeoutMS`);
   - if it is older than 60 s, the Relay status flips to `AllocationInvalid` at once, Unity logs `Failed to establish connection with the Relay server.`, and NGO raises the transport failure.

   The host's own Relay link stays up, so it only notices through its own 30 s peer timeout. If the client is back sooner, the host logs `replacedPreviousConnection=true`. **Switching Relay to UDP/DTLS removes these drops completely** (runs C and D below).
2. **Editor stalls while the display is off (test environment, not a game bug).** The display turns off after 300 s without user input (power plan, AC), and MCP-driven tests provide no input. After that, every Unity editor on the machine stalled for 147–224 s at a time, including one belonging to another session. That covers the host and the virtual players: `unscaledFrameMs=171973` and `146704` were logged at the failure. Any stall longer than about 30 s drops the peer on any protocol. In run A the Relay server closed Ava's WSS socket 53 s after her last packet (TCP `CloseWait`).
3. **Rate-limited admission (confirmed, separate).** The host's `session.RefreshAsync()` during identity verification returned `RateLimitExceeded` when two players were re-admitted in the same second (run B, 13:11:23), and the player was rejected with no retry.

## Evidence

Instrumentation added for this investigation:
- `Assets/Game/Session/Core/TransportProbe.cs`: 1 Hz probes in both directions, silence start/end with UTC times, Relay status changes, received bytes per second, RTT.
- `ConnectionDiagnostics` lines now carry `utc=`.
- An OS-level sampler logged every TCP connection that each Unity process opens or closes.
- Relay server endpoints (port 37011) were identified from the driver settings.

| Run | Protocol | Display | Players | Phase | Result |
| --- | --- | --- | --- | --- | --- |
| A | WSS | turned off at about 12:30 | 4 | idle lobby, then Ready | 6 min idle, clean while the display was on. Then Ava stalled 224 s and Ben 179 s, both resuming at 12:37:14, and the host stalled 147 s. Every drop followed one of these stalls. Ava's Relay socket went `CloseWait` (server FIN) 53 s after her last traffic. |
| B | WSS | held on | 3 | 5 min idle, then match | Idle lobby clean (no gaps, silences or socket closes). After Start at 13:09:44, both clients' Relay sockets closed: Ben at 13:09:45.9 (`AllocationInvalid`), Cid at 13:09:56. Both reconnected and dropped again at 13:10:06, 13:10:47 (both together) and 13:11:24; `ProtocolTimeout` followed 30 s after each silence. 5 drops in 100 s. One re-admission was rejected with `RateLimitExceeded`. |
| C | DTLS | held on | 3 | 2 min idle, then a full 3-round match | **0 drops, 0 silences, 0 frame gaps.** Start 13:19:27 → Final 13:32:12 (12.75 min in match, 15 min in room). Same driving as run B, including the same host `StartMatch` hitch. |
| D | DTLS | held on | 4 | 1 min idle, then a full 3-round match | **0 drops, 0 silences, 0 frame gaps on all four instances.** Start 13:35:17 → Final 13:48:37 (13.3 min in match, 15.5 min in room). |

Details behind run B:
- Just before each WSS drop, both clients stopped hearing the host at the same instant (13:09:42.49) and resumed 3.3 s later with probes that were already 1.2–1.3 s old. That gap is the CodeDom compile hitch of the MCP `StartMatch` call on the host. The client sockets failed right after the burst that followed.
- Receive volumes stayed tiny, with a peak of 9 KB/s. This is not bandwidth, message size or snapshot volume.
- The client sockets were closed locally ("gone", not `CloseWait`). That fits the WSS stack closing the connection after an error.
- Unity Transport's `TLSLayer.CheckForFailedClient` closes the connection silently whenever UnityTLS reports any error state. `RelayLayer` (`ProcessRelayServerConnection`) then treats an underlying failure as fatal after 60 s, or leaves the link dead before 60 s.
- The exact error inside UnityTLS/WebSocket could not be logged without editing `Library/PackageCache`, so the trigger is narrowed to the WSS stack but not to a single line.

Code facts (Unity Transport 2.7.4, read-only):
- `RelayLayer.cs` lines 443–457: an underlying connection failure resets the connection id only while `Time - ConnectStartTime < MaxConnectTime`. `ConnectStartTime` is never reset after the link is established, so after 60 s the failure is fatal.
- While the status is `Established`, the reconnect branch (`NotEstablished`) never runs, so a link younger than 60 s whose socket died is never reopened.
- `TCPNetworkInterface.cs` lines 514–526: a zero-byte `recv` (the peer's FIN) is treated as "no data", not as a disconnect, so a server-closed socket sits in `CloseWait` until a send fails.

Ruled out, with measurements:
- **Bandwidth and snapshot volume:** peaks under 10 KB/s.
- **Host migration uploads:** they stayed enabled in runs C and D with no drops.
- **Player count:** WSS dropped with 3 and with 4 players; DTLS was clean with 3 and with 4.

Not tested:
- **Standalone Windows builds:** this needs player builds, and the user has to approve them.
- **2-player runs:** the 3- and 4-player runs already split the result cleanly.

## Changes made

All changes are in `Assets/Game/Session/Core/SessionSystem.cs` unless noted.

- `RELAY_PROTOCOL = RelayProtocol.DTLS` is now one constant. It drives both `UnityTransport.UseWebSockets` and the Sessions `NetworkOptions.RelayProtocol`, and it appears in the diagnostic lines. Previously the code forced WSS.
- **Retry with backoff for rate-limited admission.** `RetryWhenRateLimitedAsync` wraps the client's `SaveCurrentPlayerDataAsync`, which writes the identity proof, and the host's `RefreshAsync`, which verifies it.
  - It retries only on `SessionError.RateLimitExceeded`, or on HTTP/service `…429` error codes.
  - It makes up to 4 attempts, with waits of 1, 2 and 4 s plus up to 50% random jitter, so the total stays inside the host's 20 s identity challenge.
  - It stops if the room or the connection changed in the meantime.
  - Each retry is logged as `event=rate_limited_retry`.
- `TransportProbe.cs`, plus UTC stamps in `ConnectionAttempt.cs`: these are diagnostics. Keep or remove them as you prefer. They send one 12-byte probe per peer per second and write one summary line every 10 s.

## Recommendations

1. **Ship DTLS as the default.** The earlier switch to WSS was made "to avoid failed DTLS delivery on restrictive networks". If those networks matter, add a fallback: try DTLS first, and reconnect over WSS only when the DTLS bind fails. Do not use WSS as the primary path while Unity Transport 2.7.4 cannot repair a failed WSS socket. WebGL builds must stay on WSS.
2. **For MPPM/MCP test runs, keep the display on.** Set the display timeout to Never while testing, or run a process that calls `SetThreadExecutionState(ES_CONTINUOUS | ES_DISPLAY_REQUIRED)`. This investigation used `keep_display_on.ps1`, now in this folder: run it with `-Seconds 7200` in a separate PowerShell window and close it when you finish testing. Otherwise the editors stall for minutes and every protocol drops.
3. **Standalone desktop builds:** `ProjectSettings.runInBackground` is `0`. An unfocused Windows player pauses its game loop, so it stops sending Relay keepalives and will drop exactly like a stalled editor. Turn it on for desktop builds.
4. **Keep host-side MCP calls light during tests.** Each CodeDom `execute_code` stalls the host editor for 2–3 s.

## Proof run (run D)

- **Setup:** UDP/DTLS, the display held on, the host (Hana) plus Ava, Ben and Cid as MPPM virtual players, joining 15–22 s apart.
- **Flow:** room created 13:33:09, all four admitted by 13:34:21, Ready, Start at 13:35:17, then three rounds of Writing → Review → Scoreboard, ending in Final standings by 13:48:37.
- **Driving:** all four players submitted answers in rounds 1 and 2. Reviews advanced on the game's own timers. The host ran several MCP `execute_code` calls during the match, each with its usual 2–3 s hitch.
- **Result:** host connected ids stayed `0,3,4,5` throughout. No `silence_started`, `disconnected`, `failed` or `relay_status` changes on any of the four instances. No frame gaps longer than 11 s. No reconnects.

## Admission retry check

- **Live check:** three clients left and rejoined within 4 s (13:49:07–13:49:11). All three were admitted, in 317–348 ms each. The service did not rate-limit this time, so the retry was not exercised live.
- **Direct check:** `RetryWhenRateLimitedAsync` was called on the host with a request that throws `SessionException(RateLimitExceeded)` twice and then succeeds. It logged `event=rate_limited_retry retryNumber=1 delayMs=1245` and `retryNumber=2 delayMs=2207`, then completed successfully on the third call.
- **Still to see live:** a real 429 being retried during a rejoin storm.

## State left behind

- The main editor stays on StandaloneWindows64. Play mode is stopped.
- The user's profile is restored: Arham, `^_^`, colour 3.
- Nothing is committed.
- A clone once showed a blocking Unity dialog, "Opening file failed … `Preferences/Overlays/CanvasesSaveData.asset` … used by another process". It comes from several editors sharing the global preferences folder, and it freezes that player until someone clicks Try Again.

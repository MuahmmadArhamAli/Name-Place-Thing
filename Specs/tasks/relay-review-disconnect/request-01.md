# Request 01 — reproduce and repair client Relay failure

Status: implementation authorized by the user on 2026-12-13.

## New evidence

The user reproduced the unexpected failure on Player 2. The client joined and completed lobby admission by 8.552 seconds. At 110.302 seconds after the join attempt began, its Console logged `Failed to establish connection with the Relay server`, then `Relay allocation needs to be recreated`, `OnTransportFailure`, local `TransportShutdown`, and NGO disconnect in that order. This was not a Leave request. The host joined and admitted Player 2; its Console did not show an earlier transport error, but later reported `client_stopped` and service cleanup failure after play stopped.

The installed `com.unity.transport` RelayLayer at `Library/PackageCache/com.unity.transport@98ef8bfec34d/Runtime/Layers/RelayLayer.cs` logs the first error when the underlying connection reports disconnection and `Time - ConnectStartTime >= MaxConnectTime` (lines 443–455). `ConnectStartTime` is initialized once during first connection (lines 362–366) and not reset when BindReceived establishes the connection (line 220). The scene config has 1000 ms connect timeout and 60 attempts, so after 60 seconds any underlying disconnect takes this failure path immediately. This explains the immediate allocation-invalid response at 110 seconds, but does not explain the underlying socket loss itself. Do not edit PackageCache.

## Required work

Determine the first underlying connection failure as far as available Unity logs, local package code, and live MCP tools permit. Check whether a WebSocket close, Editor pause/stall, service allocation expiry, or project code initiated it. Distinguish confirmed cause from inference. Choose the smallest supported project/package configuration or supported package upgrade that prevents or handles this failure while preserving Sessions/Relay/NGO, identity validation, and server authority. Do not merely increase the startup timeout or hide the disconnected UI. If the root cause cannot be established, implement only a supported recovery that creates fresh Relay allocation/session state; do not claim the cause was fixed.

Expected code scope is SessionSystem and directly related connection configuration or diagnostics; change other project files only for a demonstrated dependency. Preserve unrelated uncommitted work and Unity asset GUIDs. Do not edit generated files or PackageCache.

## Validation

Inspect the actual diff, compile in Unity, check both Consoles, and run independent MCP Player 1/Player 2 instances through host/join/Ready/Start and longer than 110 seconds including quiet Writing or Review. Record whether both stay Connected, or whether any failure now recovers using fresh Relay state. Check normal Leave and rejoin. Record precise limits if MCP cannot drive a full run. Run `git diff --check` for tracked changes and an equivalent whitespace check for new files.

# Request 02 — active-match admission and fresh Relay recovery

Status: implementation authorized by the user's continuation request on 2026-12-13.

Read `session handoff.md`, `implementation.md`, `request-01.md`, and `changes-01.md`. Apply Unity coding conventions and Unity MCP guidance. Preserve unrelated uncommitted Milestone 4 work, Unity GUIDs, the Sessions/Relay WSS/NGO stack, service-backed identity proof, host authority, and kick/ban rules. Do not edit PackageCache, use desktop control, or create a player build.

## Required behavior and approach

1. Isolate the deterministic fault in ordinary late join to an active match. The client receives the authoritative snapshot; the host receives `RequestIdentityRpc` and sends `ReceiveIdentityChallengeRpc`, but the late client receives no challenge or later host message. Inspect only relevant project code and supported local UTP/NGO diagnostics. Repair message delivery or the lifecycle causing the loss. Keep nonce challenge, service player property proof, host verification, and admission gating intact. A fixed delay or repeated blind sends alone is insufficient.
2. After ordinary late join completes identity admission and agrees with the host, implement bounded client recovery only for an actual transport failure. Clean old client Sessions/NGO state, acquire fresh Relay state, and complete full identity and lobby admission before reporting Connected. Exclude host failure, kick/ban, and intentional Leave. Stop with actionable guidance if recovery cannot proceed or the host allocation is gone.
3. Validate with two independent Unity MCP Multiplayer Play Mode instances. First test ordinary late join during active match through final standings. Then trigger or observe a real client transport failure, verify fresh allocation, returning client admission, and authoritative agreement through scored final standings. Run beyond the prior 150-second failure window, inspect both Consoles and pause/compile state, and test normal Leave/rejoin. Record exact pass/fail and unresolved WSS cause. NGO connection alone is not success.

Expected code scope: `Assets/Game/Match/Core/MatchSystem.cs`, `Assets/Game/Bootstrap/Core/BootstrapSystem.cs`, `Assets/Game/Session/Core/SessionSystem.cs`, and directly required interfaces or data types. Keep edits focused and review the actual diff. Check Unity compilation and Consoles in both instances, plus focused whitespace checks.

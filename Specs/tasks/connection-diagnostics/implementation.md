# Connection timing and retry diagnostics

Status: implemented and source/build validated; independent player interaction unverified.

## Objective

Add detailed, correlated timing diagnostics to the existing standalone host and join paths. Preserve Sessions with Relay WSS, NGO, identity proof, lobby admission, and all connection behavior. Record failures and retries without logging credentials, identity proofs, or join codes.

## References

Follow `Specs/tasks/milestone-2-connection-repair/implementation.md` and its requests, the Milestone 2 room/lobby specs, the delegated implementation workflow, and Unity coding conventions. Primary code: `Assets/Game/Session/Core/SessionSystem.cs`, `Assets/Game/Bootstrap/Core/BootstrapSystem.cs`, `Assets/Game/Match/Core/MatchSystem.cs` and their existing interfaces. Preserve all user edits and Unity meta GUIDs.

## Required diagnostics

- Use one attempt identifier and monotonic elapsed time for each host/join. Report services/auth wait, Sessions create/join request, observable NGO connection, identity proof/verification, lobby snapshot/admission, timeout, failure, disconnect, cleanup, and retry attempt. Include operation and stage on every event.
- Distinguish automatic retries made by project code from a new user initiated attempt. Report transport failure details available from installed UTP/NGO callbacks without changing their behavior. Never infer separate Relay allocation, join, or bind durations from the opaque Sessions request; label that span as combined.
- Capture final outcome and total elapsed time. Keep logs safe: no token, challenge, player identity, code, or private room details. Avoid excessive per-frame logs and avoid duplicate terminal events from callbacks/cleanup.
- Preserve existing connection timeout, authentication and admission validation, and UI behavior.

## Validation

Review diff and run focused compile/source checks plus `git diff --check`. If available, make a fresh Windows development build and run independent host/join players, collecting exact timing events and failures. If unavailable, state the specific limit and avoid claiming runtime timings. Document any API stage that remains opaque.

## Review and validation — 2026-12-10

The implementation adds `ConnectionAttempt` and instruments Session, Bootstrap, and Match callbacks with a monotonic attempt ID and elapsed milliseconds. It reports user retries and the existing member-removal retry loop, typed transport disconnect status, service/session errors, identity proof and verification, snapshot, admission, cleanup, and a single terminal outcome. The Sessions create/join span contains Relay allocation/join/bind and internal NGO start; the installed API does not expose separate durations or SDK retry counts.

The implementing agent compiled the development player sources against the installed Unity references with zero diagnostics. The lead forced an Editor asset refresh and compile; the Console had zero errors. A fresh Windows development build succeeded in 90.425 seconds with zero errors and one warning at `Builds/ConnectionDiagnostics/NamePlaceThing.exe`. `git diff --check` and an explicit whitespace scan of the untracked game files passed. Existing asset GUIDs were preserved.

The player launched and its log recorded Services preparation in 3.43 seconds. Windows UI capture returned inconsistent content for the selected player window, so host/join interaction and independent-player timing were not verified. No host/join stage durations are claimed from this run. Rebuild the player after any later code changes.

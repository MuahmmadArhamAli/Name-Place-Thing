# Milestone 1 task 1: project and network setup

Status: complete. Unity packages resolved, Editor compilation passed, Unity Cloud was linked, and the post-fix Windows development build succeeded with zero errors.

Review correction: [setup handoff wording](changes-01.md).

## Objective and boundaries

Prepare this Unity 6000.0.68f1 project for a simple PC test in which one player hosts and another joins through Unity Multiplayer Services and Netcode for GameObjects (NGO). This task establishes packages, service configuration prerequisites, and a reproducible build path. The visible flow and synchronized game phase belong to later milestone 1 tasks.

Use [the main game plan](../multiplayer-game/implementation.md) and [the PC test request](../multiplayer-game/request-12.md). Follow `delegated-implementation-workflow` and `unity-coding-conventions`. The PC build is an early test target; the main game's eventual Android portrait target remains. Do not add the full lobby, public discovery, room settings, gameplay rules, host migration, or UI art here.

## Work

1. Inspect the current `Packages/manifest.json`, `Packages/packages-lock.json`, Unity project version, and relevant project settings. Preserve unrelated existing package changes.
2. Choose and record versions of NGO, Unity Transport, and the unified Multiplayer Services SDK that resolve together in Unity 6000.0.68f1. Prefer the current supported Sessions path over separate legacy Relay/Lobby packages unless compatibility requires otherwise. Let Package Manager resolve transitive dependencies. Record exact versions and why they were selected in this spec when implemented.
3. Link the Unity project to a Unity Gaming Services project/environment, enable the services required for anonymous sign-in and a Relay-backed session, and document any dashboard action or account access that cannot be performed locally. Do not commit service credentials or secrets.
4. Document Windows build prerequisites and the selected Sessions/Authentication API for task 2. Task 2 owns the one runtime services initialization and anonymous sign-in path in `SessionSystem`.

## Ownership and expected files

- This task owns `Packages/manifest.json`, the resolved lockfile, and Unity Services project configuration. It does not write runtime gameplay code or the scene.
- Task 2 owns session create/join/leave and NGO transport wiring, and owns and calls the single runtime Unity Services initialization path in `SessionSystem`.
- The UI task owns the bootstrap scene, Canvas, controls, build scene list, and build test checklist.
- Keep one declared type per C# file, system-first folders, explicit initialization, and handler-based upward notifications. Avoid wrappers with no behavior.

## Acceptance and validation

- Unity Package Manager resolves without compilation errors; the chosen direct package versions and service setup are recorded.
- The selected package APIs support task 2's planned anonymous sign-in and Relay-backed session path; runtime sign-in is verified in task 2.
- Windows build prerequisites and the intended Editor-plus-build test path are documented. Task 3 adds the scene to the build and runs the actual PC test.
- A focused compile/Editor launch check confirms the package and service setup. Record any check that requires the owner's Unity dashboard access or a real PC build as unverified until performed.

## Assumptions and handoff

Use Unity's cloud-backed session/Relay path for the first PC demonstration, because the full game plan requires it later. If service linking needs the project owner's account, prepare the local changes and list the precise dashboard step; do not replace this with an undocumented local-only networking path. Hand the connection task the selected package APIs and exact versions. The milestone plan records the future recovery design boundary; no migration implementation belongs in this setup task.

## Implementation record (2026-12-09)

### Package selection and resolution

Installed through the running Unity 6000.0.68f1 Editor Package Manager; both install jobs reported success. Direct dependencies are `com.unity.netcode.gameobjects` **2.14.0** and unified `com.unity.services.multiplayer` **2.5.1**. Both package manifests declare Unity `6000.0` support and were the released versions returned by this Editor's registry search. MPS resolves `com.unity.transport` **2.7.4**, satisfying NGO's minimum 2.6.0, so Transport stays transitive rather than adding a redundant direct pin. The generated lockfile also records Authentication **3.9.1**, Services Core **1.19.1**, Collections **2.6.8**, Burst **1.8.29**, and Newtonsoft JSON **3.2.2**. No standalone Lobby or Relay SDK was added. The preexisting Unity MCP git dependency and its locked hash were preserved.

Sources: [Unity 6000.0 released Multiplayer Services packages](https://docs.unity.com/en-us/engine/6000.0/manual/packages-list/packages-all/pack-safe/com-unity-services-multiplayer), [SDK installation](https://docs.unity.com/en-us/mps-sdk/install-and-upgrade). Local installed package manifests confirm the exact versions and dependencies.

### Services prerequisite and task 2 handoff

The local `cloudProjectId`, project name and organization ID are empty; the live Editor confirms no linked cloud project. No credentials or invented project identifiers were written. Before cloud testing, the owner must sign into Unity, open **Edit > Project Settings > Services**, choose the intended organization and link/create the intended Unity Cloud project. In that project's Unity Dashboard, select the same intended environment (use `production` for this initial slice), finish any required project onboarding, verify Authentication permits anonymous players and that Multiplayer Lobby and Relay are available/enabled, and accept any service terms required by that account. No paid service or billing change was performed. Commit the resulting non-secret project link settings after verifying the correct project. Service availability and permissions remain unverified until a real sign-in/create/join succeeds.

Task 2 owns the only runtime initialization in `SessionSystem`: await `UnityServices.InitializeAsync` with the selected environment, then `AuthenticationService.Instance.SignInAnonymouslyAsync` when not already signed in. Use distinct Authentication profiles for the Editor and Windows process to avoid sharing one cached identity. Installed source confirms `MultiplayerService.Instance.CreateSessionAsync(SessionOptions)` and `JoinSessionByCodeAsync(code, JoinSessionOptions)`, plus `SessionOptions.WithRelayNetwork()` and `ISession.LeaveAsync`. For the demo create a private session with `MaxPlayers = 2`; display its session code. MPS supplies the NGO network handler and Relay configuration: an active configured `NetworkManager` with `UnityTransport` must exist before creating/joining. Do not independently start NGO a second time if using that handler. Task 2 must validate startup, transport ownership and teardown against the installed APIs. Anonymous sign-in and Relay traffic were not exercised in task 1.

### Windows build preparation

The active Editor reports `StandaloneWindows64`, and `BuildPipeline.IsBuildTargetSupported(Standalone, StandaloneWindows64)` returned true. Editor path: `D:/Unity Editors/Installs/6000.0.68f1/Editor/Unity.exe`. Use this exact Editor version with Windows Build Support; start with a Windows x86-64 Development build using Mono for the early test. If choosing IL2CPP later, install its Windows support module plus the required Visual Studio C++ build tools and Windows SDK. Task 3 owns the bootstrap scene, adding it to Build Profiles, selecting the actual build profile, outputting a player outside Assets, and recording successful build output. Keep internet access available for Authentication, Lobby and Relay. Run that player beside the Editor with separate identities, host in one process and join by code in the other; then reverse roles, check the shared preview, leave and host-loss paths. A supported build target is not a successful build or two-process test.

### Checks and remaining acceptance

- Passed: existing package diff inspected before installation; MCP dependency/hash preserved; both Package Manager install jobs succeeded and generated the lockfile.
- Passed: live Editor is 6000.0.68f1 with Windows64 target support and an empty cloud project ID.
- Pending: final post-package Editor compilation/domain reload and Console error check. A transient in-memory MCP probe referenced removed old package-cache DLLs during reload; it is not evidence of a project C# compilation error.
- Pending owner action: link the correct Unity Cloud project/environment and verify service permissions in the dashboard.
- Deferred as specified: runtime anonymous sign-in and Relay session check to task 2; actual build and Editor-plus-player flow to task 3.

Changed by task 1: `Packages/manifest.json`, `Packages/packages-lock.json`, and this specification. No runtime script, scene, build scene list or service credential was added.

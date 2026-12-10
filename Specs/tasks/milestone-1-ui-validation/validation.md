# Milestone 1 PC validation record

Status: milestone 1 PC validation complete. Real two-player Relay host/join/phase/leave checks passed in Main Editor + MPPM Player 2 on 2026-12-09; the post-fix Windows development build succeeded with zero errors. The user confirmed standalone mouse/keyboard interaction and 1024×768 layout on 2026-12-10. Historical blockers below describe earlier attempts.

## Environment

- Unity 6000.0.68f1, Windows x64.
- NGO 2.14.0; Multiplayer Services 2.5.1; uGUI 2.0.0; Input System 1.18.0.
- Scene: `Assets/Game/Scenes/Bootstrap.unity` (sole enabled build scene).
- Intended development build: `Builds/Windows/NamePlaceThing.exe`.
- Reproduce authoring: Unity menu **Tools > NamePlaceThing > Create Bootstrap Scene**.
- Reproduce build: execute `NamePlaceThing.UI.BootstrapSceneBuilder.BuildWindows` in Unity, or run the installed Unity Editor with `-batchmode -nographics -quit -projectPath D:/Projects/Name_Place_Thing -executeMethod NamePlaceThing.UI.BootstrapSceneBuilder.BuildWindows` after closing the existing Editor for this project.

## Actual checks

- Unity compiled the project UI and network scripts; the scene creation menu executed.
- Inspected root serialized Session, Match, View and NetworkManager references in live Unity: all assigned. Match has its required scene NetworkObject. Built-in `LegacyRuntime.ttf` loaded successfully.
- Scene and build list were saved. InputSystemUIInputModule references the project's imported `InputSystem_Actions.inputactions` UI actions; these persisted in scene YAML.
- Repeated scene authoring exposed a transient default input-action reference exception. Fixed authoring to use serialized existing input actions and regenerated the scene.
- Batch CLI attempts were blocked by the existing user Editor instance (log: `Temp/milestone-1-build-resume.log`). Continued building through the live Unity MCP connection instead of terminating the Editor.
- Windows development build completed successfully (live Unity result: `Succeeded`, `Errors: 0`). Executable and UnityPlayer.dll exist at the path above.
- Editor Play mode: invoked the actual Host button. It rendered `Error: Connection failed: Link this project to Unity Services before hosting or joining.` Host retry remained enabled and entry stayed visible. Console inspection returned zero warnings/errors.
- Captured and visually inspected the entry/service-error screen and preview screen at 1920×1080: readable controls and no overlap. Screenshots: `Temp/milestone-1-ui-entry.png`, `Temp/milestone-1-ui-preview.png`.
- Preview/disconnected checks supplied display state directly to the UI only: preview showed `14 seconds remaining` from deadline 115 / server time 101 and disabled preview while active; disconnected state showed its reason on entry with Host enabled. This does not test NGO replication or a real server clock.
- Stopped Editor Play mode after inspection. Mouse/keyboard interaction in a standalone player, 1024×768 layout, and two independent player connections remain unverified.

## Two-process test procedure (pending Cloud setup)

1. Link this project in Unity Services and enable the selected Multiplayer/Relay services. Use independent Authentication profiles for the two players.
2. Launch the Windows executable twice in separate processes (or Editor plus standalone), with a typical 1024×768 window.
3. First player: Host. Verify progress disables Host/Join and that a visible private join code appears on success.
4. Second player: enter that code and Join. Verify both show Waiting, 2 connected and the correct Host/Player role.
5. Verify only the host sees Start Phase Preview; it stays disabled until two players are connected. Click it and compare the server-derived approximately 15-second countdown on both windows. Both must return to Waiting.
6. Leave on the participant. Verify the host count updates; rejoin. Leave on the host and verify the participant gets a visible disconnection and usable return/retry controls.
7. Retry with an invalid code and a service failure. Verify the visible message and enabled retry controls, keyboard focus, and no clipped/overlapping controls.

None of steps 3–7 have passed until a real connected run is recorded.


## Review correction 01

Inspected the three previously clean render configuration diffs. `GraphicsSettings.asset` had line wrapping changes only; the URP assets contained editor/build-generated shader-prefilter and runtime-settings serialization. The bootstrap UI uses a screen-space overlay Canvas and requires no changes to lighting, pipeline assets, or shader filtering. Restored exactly `Assets/Settings/PC_RPAsset.asset`, `Assets/Settings/UniversalRenderPipelineGlobalSettings.asset`, and `ProjectSettings/GraphicsSettings.asset` to their pre-task HEAD content.

Searched project Assets and ProjectSettings for the generated default network-prefab asset GUID and names. The GUID occurred only in its own `.meta`; Bootstrap's `NetworkPrefabsLists` is empty and this slice uses a scene NetworkObject without runtime-spawned prefabs. Removed the unreferenced empty `Assets/DefaultNetworkPrefabs.asset` and its `.meta`. `ProjectSettings/SceneTemplateSettings.json` contained generated default editor template type policies, with no project reference or bootstrap dependency; removed it as incidental editor output.

Preserved the enabled Bootstrap build scene and Input System preloaded action reference, package changes, `.vscode`, reference images, and all purposeful UI/network files. The prior successful build is evidence for the implementation before this configuration cleanup; no new build was needed for restored unrelated settings. Ran `git diff --check` after cleanup (result recorded below).
Result: `git diff --check` passed (exit 0); remaining output was line-ending normalization warnings only. Git restore could not acquire the sandbox-protected index lock, so the three worktree files were restored byte-for-byte from `git show HEAD:<path>` without touching the index.


## Review correction 02: NetworkManager scene root

Removed only the NetworkManager parenting call from `Assets/Game/UI/Editor/BootstrapSceneBuilder.cs`. Bootstrap still owns its serialized NetworkManager dependency; UnityTransport assignment and scene management configuration are unchanged. Session/Match gameplay code and user settings were not edited.

Regenerated `Assets/Game/Scenes/Bootstrap.unity` using **Tools > NamePlaceThing > Create Bootstrap Scene** in the existing Unity Editor. MCP confirmed the Editor project path as `D:/Projects/Name_Place_Thing/Assets`; no second Editor was launched. After compiling the corrected builder, Unity reported `isCompiling = false`, `isUpdating = false`, and Console query returned zero error entries.

Live Unity checks passed: NetworkManager has no parent; `BootstrapSystem.NetworkManager` references that manager; `NetworkConfig.NetworkTransport` is its attached UnityTransport; `EnableSceneManagement` is true. Independent YAML assertions passed: manager GameObject `895790894`, Transform `895790897` has `m_Father: {fileID: 0}` and appears in `SceneRoots`; Bootstrap references manager component `895790896`; transport reference `895790895` belongs to the same GameObject; scene management remains enabled.

The lead will rebuild the isolated linked project copy and inspect its Windows player startup log. This authoring check does not yet establish that the NGO startup error is absent in the rebuilt player, or that two-process multiplayer acceptance passed.

## Review correction 03: NGO scene identity

The builder now saves the scene, establishes its build index, reloads it, and invokes NGO's own `OnValidate` callback before saving again. It asserts nonzero `GlobalObjectIdHash` and `m_InScenePlaced` so a future package/editor regression fails authoring visibly. No hash is invented. Through MCP, the same callback regenerated the saved scene with `GlobalObjectIdHash: 2658851726` and `m_InScenePlaced: 1`. Bootstrap's Match component remains serialized and NetworkManager remains a scene root.

Reproduce after a successful compile: call `NamePlaceThing.UI.BootstrapSceneBuilder.CreateScene()`; inspect MatchSystem's NetworkObject with `SerializedObject`, or search the saved YAML for the two fields. Reload and confirm the hash remains unchanged. Enter Editor Play mode, invoke Host, then check that MatchSystem's NetworkObject is spawned and no `ServerSpawnSceneObjectsOnStartSweep` message appears. The live host step has **not passed** in this correction.

## Multiplayer Play Mode installation and remaining checks

UPM resolved `com.unity.multiplayer.playmode` **1.2.1** into manifest and lockfile. Versions 1.6.2 and 1.6.1 failed compilation with Multiplayer Services 2.5.1: experimental Scenarios code references removed `Unity.Services.Multiplay` authoring APIs. The package's experimental-disable define also caused an unguarded Configurations reference in WorkflowUI; the define was removed. No package source was edited. Version 1.2.1 contains the local virtual-player workflow without those remote scenario assemblies.

The existing Editor retained case-renamed assembly import records after downgrading (`Unity.Multiplayer.PlayMode.Common.Editor` versus `Unity.Multiplayer.Playmode.Common.Editor`), reporting duplicate assemblies despite one actual asmdef per folder. Package removal/re-add, synchronous reimport, refresh, and clean script compilation did not clear these records. Current compilation and host validation therefore remain blocked; an Editor restart/reimport is the next recovery step. No Editor or player process was launched or terminated and no desktop/window control was used.

Session initialization now selects a distinct `mppm-<16-character clone-path hash>` Authentication profile only for an Editor player carrying the `Player2` MPPM tag. Main Editor and standalone default profiles remain unchanged; existing tokens/credentials were untouched. This code is not yet verified in a compiled cloned player.

After recovering compilation, open **Window > Multiplayer > Multiplayer Play Mode**, add/assign the `Player2` tag to Player 2, and enable Player 2. The package's `UnityPlayer.Activate` API launches its clone immediately, so it was deliberately not called under the instruction to avoid launching player windows. Tag configuration could not run because the workflow assembly was not available. Bootstrap is already enabled in build settings. Then run the host/join/preview/leave procedure above using Main Editor and Player 2. Player 2 enabled, actual two-player connection, phase synchronization, and post-fix Windows rebuild remain pending. The project is now Cloud-linked; the older missing-link observations above describe the earlier run only.

## Post-restart correction 03 verification (2026-12-09)

The user restarted Unity and MCP. The stale assembly records cleared: MCP returned `isCompiling: false`, `scriptCompilationFailed: false`, MPPM version `1.2.1`, and zero Console errors. Executed the newly compiled `BootstrapSceneBuilder.CreateScene()` successfully. The regenerated scene has `GlobalObjectIdHash: 2354334034`, `m_InScenePlaced: 1`, Bootstrap Match reference assigned, and NetworkManager at scene root. Reloading the scene preserved hash `2354334034`. The earlier hash above belongs to the previous generation; creating a new scene generates new local file IDs, whereas reloading the saved scene preserves its identity.

Assigned `Player2` to Player 2 using the package's tag APIs. The project tag is persisted in `ProjectSettings/VirtualProjectsConfig.json`; the local Player 2 record returned `Tags: [Player2]`, `Active: False`. No activation or clone launch was requested.

Entered Editor Play mode through MCP and invoked the real `BootstrapSystem.Host()` path. After services initialized, Unity reported `IsHost: true`, `IsListening: true`, `IsConnectedClient: true`; MatchSystem's NetworkObject reported `IsSpawned: true`, `IsSceneObject: true`. Bootstrap reported Host role, 1 connected player, Waiting phase; the UI status was `Connected: Connected.` Authentication used the existing `default` profile. Console contained zero errors and warnings, including no `ServerSpawnSceneObjectsOnStartSweep` message. This is a real service-backed single-host check, not injected presentation state.

Invoked `Leave()`; Unity returned `IsListening: false` and UI `Entry: Host or enter a join code.` Stopped Editor Play mode. Player 2's separate Authentication profile, two-player join/phase/leave behavior, and post-fix Windows build remain unverified. The only remaining activation step is enabling Player 2, which immediately launches a clone window and must be coordinated with the user. No desktop control or additional player window was used for these checks.

## Approved Player 2 activation attempt

After explicit user approval to open its virtual Editor window, invoked MPPM 1.2.1's `PlayerTwo.Activate(out error)` through Unity MCP. It returned `true` / `None`; Player 2 has the `Player2` tag and clone identifier `mppm02b68f35`. It remained `Launching` for several minutes. Its focused startup log at `Library/VP/mppm02b68f35/Logs/Editor.log` reached `Application.AssetDatabase Initial Refresh Start`, without a reported exception/failure or a completed refresh. MCP's instance resource continued listing only the main Editor. No clone game command, join, connected-count comparison, countdown, or clone Authentication check could be performed. No desktop/window automation was used; the clone was left launching for user inspection rather than forcibly terminated.

One service warning appeared after the prior successful Host/Leave and stopping Play mode: `GameObjectsNetcodeNetworkHandler.StopAsync: Failed to stop session: session was never started.` This is a cleanup observation, not the original scene-spawn error, and does not invalidate the observed spawned Host. It should be rechecked during two-player leave/disconnect validation.

Extended MCP monitoring and focused full-log diagnostics: clone log had 234 lines and no package-resolution failure, compile exception, or explicit crash cause. It included an unavailable licensing access-token update followed by successful entitlement resolution; that alone does not establish the startup blocker. Its manifest uses the intended package versions. MPPM process APIs briefly returned `NotLaunched`, process ID `-1`, and not running; a later attempt reported process ID `30160`, no first/last heartbeat, and `Retry: 0`. This does not establish an automatic restart loop. MCP still exposed one main Editor instance. No further activation or termination was requested; actual two-player checks remain blocked by clone startup/connection readiness.

At approximately 15:33 UTC, Player 2 reached **Launched** through MPPM's player-state API. PID 30160's log confirms initial refresh completed in 194.281 seconds and project load in 206.748 seconds. The long initial import explains that attempt's earlier delay. Two `OpenPlayerWindowMessage` 10-second timeout warnings occurred during startup; the process subsequently became communicative. MCP still lists only the main Editor, so a clone-specific command route is not available yet. Next manual check: verify Player 2 is ready and connect its Unity MCP session if that is supported in the virtual Editor; do not activate another clone. Player 2 is now enabled/launched, but join and replication checks remain unperformed.

## Correction 04: actual two-player MCP validation

Added a temporary Editor-only helper guarded by MPPM's `--virtual-project-clone` process flag. It called the installed package's public `MCPServiceLocator.Bridge.StartAsync()` once per clone Editor session. After code synchronization, MCP listed main `Name_Place_Thing@11a46f3c641e454e` and clone `mppm02b68f35@5a1eba323d54e7c6`; all game actions below used supported per-instance MCP calls, without desktop automation. Player 2's tag had been lost during intervening restarts/activation, so reassigned it through the package API and verified the runtime tag before Join.

- At 15:41 UTC Main Editor hosted a real Relay session; Player 2 joined using its generated private code. Both reported Connected, Waiting, count 2. Main used Authentication `default`; clone used `mppm-959ad2e3e7fc3570`.
- Participant preview button was hidden and disabled. Calling its Bootstrap preview intent left the host in Waiting. Host alone had an enabled preview button at count 2.
- Host started preview. At 15:41:45 both reported PhasePreview and exactly the same server deadline `68.01381614354672`. Main server time `54.42668096218258` and clone `54.61687974183471` showed approximately 13 seconds remaining shortly after start; these are sequential samples, not simultaneous clock-drift measurements. Both later returned to Waiting with deadline 0; host preview became enabled again.
- Participant Leave returned it to Entry/count 0; host count became 1 and preview disabled. Participant successfully rejoined and both returned to count 2.
- Host Leave returned host to Entry. Participant reported Disconnected/count 0 and visible `Disconnected: The host or connection was lost. Leave to return to entry.` Its Leave command returned to entry.
- Joining `INVALID` produced the visible invalid-character connection error; Host and Join retry controls were both enabled afterward. No injected display state was used for these checks.
- Both instances' Console error queries returned zero errors, including no `ServerSpawnSceneObjectsOnStartSweep`. Participant Leave logged the redundant cleanup warning described below.

Warning investigation: the captured stack runs from package `SessionHandler.LeaveAsync`'s `RemovedFromSession` event to package `SessionManager.OnRemovedFromSession`, `CleanupSessionAsync`, `ReleaseLocalStateAsync`, `LeaveModulesAsync`, `NetworkModule.ResetAsync`, then `GameObjectsNetcodeNetworkHandler.StopAsync:115`. Installed source shows LeaveAsync already stops modules before firing that event; package manager cleanup stops them again. The handler finds `m_CurrentSession == null`, warns, and returns `Task.CompletedTask`. Project SessionSystem nulls its session and unsubscribes callbacks before its single LeaveAsync. This evidence identifies redundant package cleanup in the observed stack, not a project-issued second Leave. Leave and rejoin succeeded; no code was changed for the warning.

Removed the temporary helper and its .meta after testing, returned both players to entry and stopped Play mode. The clone remains enabled; no clone termination was requested. To repeat a manual connection, select the Player 2 virtual Editor's MCP for Unity connection controls and start its connection to the existing server; verify the second instance in MCP before routing commands. If that panel is unavailable in its virtual layout, the same small temporary clone-only bridge initializer can be recreated for a controlled validation run; do not introduce a permanent gameplay harness. Post-fix Windows build, standalone interaction, layout, and visual countdown comparison remain separate pending checks.

## Post-fix Windows development build

Executed `BuildPipeline.BuildPlayer` through the main Unity MCP instance with the existing saved Bootstrap scene, `StandaloneWindows64`, and `BuildOptions.Development`; did not regenerate the scene or launch a player. The build interrupted the MCP connection, so recovered its authoritative summary using `BuildReport.GetLatestReport()` after reconnection: **Succeeded**, **0 errors**, **2 warnings**, **150,776,473 bytes**, **81.469543 seconds**, output `D:/Projects/Name_Place_Thing/Builds/Windows/NamePlaceThing.exe`. The two report warnings are MCP WebSocket receive/close-handshake warnings during the blocking build, not compiler or game warnings. Console error query returned zero entries. Player data files were freshly written; the copied Unity executable retaining its prior timestamp does not indicate a stale data build. Saved the summary in `Builds/Windows/build-result.txt`.

Inspected `Assets/UserChoices.choices`: it is a Multiplayer Center questionnaire/recommendation asset containing a `NoNetcode` answer and selected-solution preferences. No Bootstrap scene or project runtime reference was found in focused searches. It does not configure the actual NGO/Relay runtime, but it was left untouched pending explicit review/correction. Standalone launch, mouse/keyboard interaction, and layout remain untested in this pass.

## Final review correction 05

Current result: NGO scene identity and post-restart Host passed; two independent Editor processes passed real Relay host/join, host-only synchronized preview/expiry, participant leave/rejoin, host disconnection, and invalid-code retry; the post-fix Windows development build succeeded with zero errors. Standalone launch/input/layout and a simultaneous visual countdown comparison were not run. Historical pending/blocker notes above describe earlier stages, not the current multiplayer result.

Searched Assets and ProjectSettings for the generated asset names and both GUIDs (`b49f2a1fa611a19479db512ea5a3ff1b`, `82315478f7072ee4d87c4c688448ed85`). No external references were found. Bootstrap serializes `NetworkPrefabsLists: []` and its scene Match reference; the generated default prefab list is empty. SceneTemplateSettings contains generated default type policies without a project reference. Removed only `Assets/DefaultNetworkPrefabs.asset` and .meta, `Assets/UserChoices.choices` and .meta, and `ProjectSettings/SceneTemplateSettings.json` as authorized by correction 05. Preserved VirtualProjectsConfig, packages/lock, build scenes, Cloud linkage, reference images and .vscode. No gameplay change was made.

`git diff --check` passed after cleanup. No additional build is required to remove these unreferenced editor-generated assets; the immediately preceding successful Windows build and two-player checks remain the recorded validation.

## Final review correction 06

Reviewed the three post-build render diffs: GraphicsSettings changed YAML wrapping only; PC_RPAsset contained Unity-generated shader-prefilter serialization; URP global settings populated its generated runtime settings list. Project-owned gameplay and UI scripts/assets have no references to these changed values; the screen uses a screen-space overlay canvas. Restored exactly `Assets/Settings/PC_RPAsset.asset`, `Assets/Settings/UniversalRenderPipelineGlobalSettings.asset`, and `ProjectSettings/GraphicsSettings.asset` byte-for-byte from HEAD, preserving every other change. A focused `git diff --exit-code` confirmed all three are clean; `git diff --check` passed. No rebuild or gameplay change was made for this unrelated serialization restoration.

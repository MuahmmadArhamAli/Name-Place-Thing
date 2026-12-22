# Milestone 8 Android APK

Status: complete. The final APK includes [art Correction 04](../milestone-8-art-ui/changes-04.md), which makes the hidden test hotspot available in the normal Android player. The full viewport background correction was saved and reviewed before the build.

## Objective

Produce an Android APK from the current Milestone 8 project after the art/background changes are saved and reviewed. The APK should contain the actual game scene and current UI, not a mock/test scene. Keep the prior no-desktop-control preference; use Unity MCP build capabilities. The user's current APK request supersedes the earlier no-build limit for this task.

## Scope and approach

- Read the Unity Editor state, project/build settings, Android target support, Bootstrap scene inclusion, package setup, and any Android build configuration before changing them. Preserve the existing working tree and project settings not needed for this APK.
- Use the project's Unity 6000.0.68f1 Editor via MCP. Select Android, include the Bootstrap scene, and make a development or release APK suitable for a user smoke test. Prefer a normal unsigned or debug-signed Unity APK if signing credentials are not configured; do not invent credentials or publish to a store.
- Place the output under `Builds/Android/` outside `Assets` in the workspace with a clear name. Do not commit generated build output. Record exact path, size, Unity target, build options, and any build warnings/errors. No desktop UI automation and no multiplayer or device smoke is required to produce the artifact.
- If Unity MCP cannot build because Android support is missing or the Editor is blocked, report the concrete blocker and any safe steps taken. Do not claim an APK exists without inspecting the actual file and build result.

## Acceptance and validation

- Art/background task complete and Unity Console has no compile errors before build.
- Unity build result reports success for Android APK, and the output `.apk` exists and has nonzero size.
- The saved Bootstrap scene is included. Report the artifact link and note that installation/device behavior was not tested unless actually observed.

## Build validation

- Unity 6000.0.68f1 reported **Build Succeeded** for Android job `build-97db35935d`, with 0 errors and 1 warning. The Unity Console error query returned 0 entries before and after the build.
- Built a non-development ARM64 IL2CPP APK with the detailed report option. Android custom keystore was disabled. The explicit build scene list contained only the saved `Assets/Game/Scenes/Bootstrap.unity`.
- Verified [Name_Place_Thing-M8.apk](../../../Builds/Android/Name_Place_Thing-M8.apk) at `D:/Projects/Name_Place_Thing/Builds/Android/Name_Place_Thing-M8.apk`. The file is 61,982,483 bytes and contains the Android manifest, ARM64 IL2CPP library, and Unity scene data.
- The APK was written at 12:56:02 UTC on December 21, 2026, during the rebuild. The non-development Android IL2CPP-generated code activates the hidden hotspot and registers its click listener in BootstrapUiSystem.Initialize. The saved Bootstrap scene supplies both hotspot and panel references.
- Installation, device behavior, and multiplayer were not tested.

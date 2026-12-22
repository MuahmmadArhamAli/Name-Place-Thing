# Correction 04: hidden test panel in the requested APK

Final APK review found that `BootstrapUiSystem.Initialize` registers and enables the invisible top-left hotspot only under `UNITY_EDITOR || DEVELOPMENT_BUILD`. The requested Android APK is a non-development build, so its hidden testing panel would be unreachable. The user explicitly requested the invisible button in the actual game screen.

Keep the hotspot transparent, top-left, and default-closed, but enable its toggle in the normal Android build as well. The panel may show display/scroll diagnostics; it must not fabricate network or authoritative gameplay state. Preserve normal controls and all recent art/safe-area behavior. Keep the panel closed on room/phase changes as already implemented.

Verify through Unity MCP compilation and a focused non-development configuration or source/runtime check that the hotspot listener exists in the Android player. Rebuild the APK after this correction and recheck actual output/build result. Record the new artifact size and verification in the art and APK task records. Do not claim the previous APK includes the corrected behavior.

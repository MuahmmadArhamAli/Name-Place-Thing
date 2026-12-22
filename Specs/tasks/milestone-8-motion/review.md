# Milestone 8 motion specification review

Reviewed the motion plan against the portrait UI, art implementation, and current DOTween import. Implementation and Editor results remain pending.

- The dependency section records DOTween 1.3.030 as imported, while implementation step 1 describes the project before import. Use the import as current state and verify the loaded DLL and uGUI module. Keep the archived planning detail as provenance if needed.
- The art pass adds a serialized writing tile and foreground in BootstrapUiSystem. Use that existing decoration for the letter reveal. BootstrapArt applies the theme both to the existing scene and when the builder regenerates it. Coordinate motion binding through that path if the motion target is created there.
- Keep trigger tracking separate from animation cleanup. Reopening a tool or restoring a phase must restore visible properties and preserve the last observed round and state identities. Confirm that a repeated presentation can refresh text without retriggering an accent.
- The validation criteria cover pending Done, repeated snapshots, fast navigation, UI focus and scrolling. A controlled fixture can exercise those requirements while preserving live scene behavior. Label fixture observations and actual live interactions in the resulting validation report.
# Lead implementation review

I inspected `BootstrapUiMotion` and the focused `BootstrapUiSystem` diff. The motion owner is view local, uses DOTween's uGUI extension, unscaled time, short nonblocking effects, and restores alpha and scale on screen switches or disable. The render path triggers accents from round, stage, category, standings, and confirmed Done state rather than button presses or clock redraws. Existing presentation updates and gameplay callbacks remain outside tweens. The imported vendor plugin includes its metadata and license.

Unity MCP compiled with zero Console errors and checked the production UI using mocked states, including rapid switching, repeated snapshots, and pending versus confirmed Done. No required correction remains in this scoped review. Visual timing on a physical portrait device, native text input during a tween, and live multiplayer were not exercised; those are validation limits, not passes.

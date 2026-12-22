# Request 01: reference-faithful screens and hidden test controls

Status: authorized for implementation. This updates [the art task](implementation.md) after its first pass. The user's current direction supersedes the earlier allowance for a general themed scroll page or for reference-only mock screens as the final UI.

## Required player experience

- Recompose the saved portrait uGUI scene into distinct game screens following the supplied `Assets/Game/UI/Art/ReferenceScreens/01`–`14` images and the Toy Box sheet. The default Entry should read as the main menu, with separate Host setup, Public lobbies, and Private code views. Waiting, late joiner messaging, letter/round entrance, Writing, Review with inline invalid votes, Chat, Scores, and History should follow their matching reference compositions where the existing game state supports them. Use real presentation data, current gameplay intents, and functional uGUI controls. Adapt labels/actions when the reference depicts rules the actual game does not use; do not fabricate a Submit Answers action, manually advance an authoritative round, or show fake players on the production path.
- Keep connection errors, recovery state, settings, custom categories, multiline answers, long rosters, scrolling, and touch targets accessible. Hide secondary settings and diagnostics in clear sections or a secondary view; do not let them dominate the normal screen. The normal UI must be navigable from the main menu through each screen and back without relying on test harnesses or Console text.
- Every PNG in `Assets/Game/UI/Art/Shared`, `Letters`, and `ReferenceScreens` must have a valid nonzero 9-slice border in its Unity sprite import metadata, preserving its GUID and source pixels. Use `Image.Type.Sliced` for resizable panel/card/button backgrounds. Preserve decorative logo, icon, and letter artwork without distortion at its authored aspect; a border on a source sprite does not require stretching every displayed image. Measure borders against transparent edges and avoid clipped ornamentation. Keep ReferenceScreens as guides rather than production screen backdrops with baked-in text.
- If mock or testing controls are present or added for visual inspection, place them in one panel hidden by default. A transparent, touch-size hotspot at the top-left inside the safe area toggles that panel. The hotspot itself has no visible label or icon and does not cover a normal back/action control. The panel is visually distinct and can close; test actions never appear in the default player view and never alter network authority. Keep mock controls Editor or Development-only if feasible. A production build should not accidentally expose fabricated gameplay.

## Ownership and files

- The UI owner remains `Assets/Game/UI/Core/BootstrapUiSystem.cs`, with its existing handler interface and presentation contract. Keep screen navigation local to this view. Do not move room/session/match rules into the UI. `Assets/Game/UI/Core/BootstrapUiMotion.cs` may receive narrowly scoped changes if transitions need new screen identities.
- Rework `Assets/Game/UI/Editor/BootstrapSceneBuilder.cs`, `Assets/Game/UI/Editor/BootstrapArt.cs`, and `Assets/Game/Scenes/Bootstrap.unity` together. The saved scene must match builder output. Preserve existing scene GUIDs and prior dirty gameplay edits. Sprite `.meta` files under the existing art folders are in scope. Add only a small view-owned component/editor helper if it reduces complexity.
- Use the existing Shared sprites and A–Z letters. Any additional pieces should be sliced from existing project art only when useful. Preserve the source assets and `.meta` files. No new generated art, audio, build, desktop control, or gameplay rule changes.

## Implementation sequence

1. Inspect the current saved scene and reference images through Unity MCP and direct asset reads. Map each existing UI control/state to a reference screen, including states whose reference depiction differs from the real rules. Identify the present screen hierarchy and any test-only controls. Record the mapping in the task validation note.
2. Set sprite borders for all supplied art PNGs. Verify in Unity that imports are Sprite (2D and UI) and that borders are nonzero. Make representative resizable card/button Images sliced and check small/large sizes for intact corners.
3. Recompose navigation and screen hierarchy. Keep the real game path on the default view. Group host settings, browse, and code join into their own screens; preserve references and listeners. Compose phase panels, tool panels, dynamic rows, and visual hierarchy to match the reference at 360×640 and a taller portrait size. Use live labels and current state.
4. Add the invisible top-left hotspot and hidden test panel if test controls exist or controlled mock preview is useful for inspecting phase screens. Make default state closed and avoid obstructing normal navigation. Keep test data isolated from network-facing intents.
5. Use Unity MCP for focused compilation, screenshot-based visual review of every main screen (live or controlled local preview, clearly labeled), one real navigation/action check, scroll reachability, sprite-border checks, and a Console error check. Keep testing light; no build or full multiplayer run.

## Acceptance

- Main menu and each reachable game phase visibly resemble its corresponding reference in structure, hierarchy, colors, and artwork, with all words/values driven by Unity controls. The default Entry no longer exposes a long stack of host, code, and public-room controls at once.
- Host, Browse, Join by code, Back, Ready/Start, Writing, Review, Chat, Scores, and History controls remain reachable when their state permits. The UI does not imply fake server progress or show mock players by default.
- All supplied art PNGs have nonzero sprite borders. Resizing cards/buttons retains corners and text remains legible; decorative art retains its intended proportions.
- Test controls are absent from the normal presentation until the invisible top-left hotspot is used, and can be hidden again. This does not cover normal controls or affect multiplayer state.
- Unity Editor compiles, saved scene references resolve, and the scoped visual/navigation checks pass. Record any screen that could not be viewed through MCP rather than calling it verified.

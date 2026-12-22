# Milestone 8 — Toy Box gameplay UI art

Status — complete for the scoped art follow-up, including [Correction 04](changes-04.md). The prior requests and corrections passed focused Unity Editor checks, and the hidden hotspot listener was found in the rebuilt non-development Android player; see the [validation record](validation.md#current-reference-screen-pass) and [lead review](review.md#follow-up-lead-review).

Replace the placeholder presentation in the existing portrait uGUI flow with the supplied Toy Box artwork. Follow the [multiplayer game plan](../multiplayer-game/implementation.md), [portrait UI contract](../milestone-7-portrait-ui/implementation.md), and Unity coding conventions. This is the art slice of Milestone 8. Audio, music controls, motion, Android builds, desktop control, and gameplay changes are outside this slice.

## Art and screen coverage

Use the [Toy Box concept sheet](../../Reference%20images/ui-set-3-toy-box.png) and the 14 cropped compositions in [ReferenceScreens](../../../Assets/Game/UI/Art/ReferenceScreens) as layout references. Use the existing [Shared and Letters assets](../../../Assets/Game/UI/Art/README.md) directly. Use the supplied artwork for this pass and keep labels, values, list rows, and actions as live Unity controls. Full-screen crops may be used for isolated mock screens.

| Existing UI | Art direction |
| --- | --- |
| Entry, host controls, public room list, and code join | Use the Toy Box logo, teal background, yellow ribbon headings, cream cards, and distinct action buttons. Keep the existing host, browse, join, and connection controls available. |
| Waiting room and spectator feedback | Use cream cards for room details, roster and settings. Maintain readable Ready, Start, and late-join states with their present permissions. |
| Writing | Emphasize the authoritative round letter and timer above scrollable category fields. Compose the shared tile with the appropriate A–Z foreground sprite and retain a text fallback. |
| Review and invalid votes | Use cream grouped cards and legible category, answer, and vote cues. Style the existing vote controls and preserve their enabled and selected states. |
| Results | Use score cards with trophy or star accents and preserve the existing round and cumulative score presentation and progression controls. |
| Chat and History | Style both existing portrait tool panels with the same backgrounds, cards, and action hierarchy. Keep chat input, history selection, and the route back to the live phase. |

Use the reference's main menu, late-join confirmation, dedicated letter reveal, and round-end screen as visual guidance where the live flow has corresponding information. A standalone composition may be a mock if it would otherwise require a new phase or route. Existing writing uses multiline fields and Writing Done. Retain its current actions and timing. The concept's answer chips, Submit Answers, and extra transitions are illustrative.

## Implementation

1. Inspect the supplied sprites and existing metadata under Assets/Game/UI/Art. Preserve GUIDs. Confirm single-sprite, alpha, and filter settings. Configure measured sprite borders where cards or buttons need to resize and the art supports nine-slicing. Preserve aspect on the logo, ribbon, icons, and letter tiles where needed. Keep the supplied source images.
2. Use the existing Unity uGUI Canvas, portrait safe area, EventSystem, ScrollRects, layout groups, and standard control states. Give the active phase a clear heading and place decorative Images behind live content with raycasts disabled. Use shared visual construction for repeated controls and dynamic template rows. Let content expand for custom categories, long text, and populated lists.
3. Update Assets/Game/UI/Editor/BootstrapSceneBuilder.cs and Assets/Game/Scenes/Bootstrap.unity together. Keep serialized bindings and dynamic templates aligned with production scene behavior. Review the dirty scene and builder before editing. The existing Upgrade tool replaces canvas children, so verify that any rebuild preserves work already present in the scene.
4. Limit edits to UI assets, applicable sprite metadata, the scene and builder, and narrow view presentation changes in Assets/Game/UI/Core/BootstrapUiSystem.cs if required for dynamic visuals. BootstrapUiSystem keeps ownership of presentation and bindings. Use its existing presentation data for letters and other dynamic state. Preserve Bootstrap, Session, Match, drafts, review, scoring, and network contracts.

## Acceptance and light validation

- Open the saved Bootstrap scene through Unity MCP. Check compilation, serialized references, the main Canvases and EventSystem, and that the UI assets appear in the live scene.
- Inspect compact and tall portrait views such as 360 × 640 and 390 × 844, or equivalent Editor sizes. Exercise a representative existing control. Check that the active phase is legible, scrollable, and reachable with populated or mocked content. Confirm the letter can vary, long lists retain usable layouts, and decorative Images leave input targets accessible.
- Check the accessible live route and use mock content for visually exercising phases that would otherwise require multiplayer setup. Identify which screens were inspected live or mocked and report any Editor or service limitations. Keep validation to a light Unity MCP pass, without desktop automation, builds, or full multiplayer revalidation.
- Review the final diff for preserved dirty changes and visual-only scope. Finish with a brief report of what changed and what Unity MCP verified.

The current portrait UI remains the functional baseline. Adapt each concept composition to the existing screens and controls.

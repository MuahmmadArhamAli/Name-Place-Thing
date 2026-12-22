# Milestone 8 Toy Box art UI specification review

Reviewed the [implementation specification](implementation.md) against the [Milestone 8 plan](../multiplayer-game/implementation.md), [portrait UI contract](../milestone-7-portrait-ui/implementation.md), and [motion slice](../milestone-8-motion/implementation.md). The spec is ready to implement.

The proposed treatment covers the live Entry, Lobby, Writing, Review, Results, Chat, and History surfaces with the supplied art and existing controls. The screen table gives enough art direction to make the style consistent. Keeping reference-only compositions as optional mocks avoids introducing routes, authority states, or input behaviors to match the concept sheet. The scope keeps audio and motion out of this implementation pass.

The smallest implementation is to theme the existing uGUI scene and dynamic row templates with measured sprite borders and a few shared construction methods. Keep the lettering tied to the current round projection and preserve its text fallback. The scene and builder must agree on the controls and references they create. Review their dirty diffs before using the builder because rebuilding the Canvas can replace existing scene content. Apply portrait and interaction checks to the saved scene and label any controlled mock checks explicitly. Coordinate the scene and builder handoff with the motion slice so it can reuse the finished artwork and hierarchy.

The paragraph above records the pre-implementation plan review; implementation results follow.

# Lead implementation review

I inspected the new `BootstrapArt` theme code, the builder call, letter binding in `BootstrapUiSystem`, saved scene sprite references, and the focused Unity MCP validation record. The theme stays within the existing UI owner and uses the supplied sprites without flattening live controls into screenshots. The saved scene contains the letter references and themed headings; the scene builder reapplies the theme. MCP checked Entry input and portrait scroll reachability at two sizes. The writing letter lookup was probed with B and Z and has a text fallback.

No required art correction remains from this review. Unity-generated scene YAML adds trailing spaces in empty fields, as in the prior milestone; that formatting warning is separate from UI behavior. Review, Results, Chat, and History were not visually exercised as live gameplay screens in this pass. Their hierarchy and art bindings were inspected, and the milestone review should keep that limit explicit.

## Follow-up lead review

The later user requests superseded the first pass's generic single page. I inspected the revised builder, art helper, UI presenter, saved scene, and captured Unity renders against the supplied screen references. The main menu now has separate Host, Browse, and Code routes. Waiting, Writing, Review, Scores, Chat, and History use live uGUI controls with reference artwork, rows, and fixed primary phase actions. I identified and sent written corrections for compressed buttons, clipped actions, return navigation, and visible Edit Mode placeholders; the resulting captures and focused Unity checks addressed those issues. The invisible development hotspot reveals only the small test panel and starts closed.

All 52 supplied PNG sprite metadata files have nonzero borders. Unity imported them as sprites and checked representative nine-slice corner behavior. The full viewport background uses an opaque teal fill beneath the sliced artwork; rendered perimeter checks at 360×640, 390×844, and 480×640 found no exposed camera color. The safe area remains a separate sibling for controls. The final saved-scene defaults hide conditional Status, Retry, and Return controls. Focused C# diff checks passed and Unity reported zero Console errors.

The phase screenshots used controlled Play Mode presentation data, not a live multiplayer room. Those captures were temporary and later cleared; the validation record preserves the observed layouts and exact checks without claiming the files remain available. Native Android touch and a full room-to-results run remain unverified in this art review. No further in-scope correction is required before the requested APK build.

The final APK review found the hidden hotspot was initially gated to Editor and Development builds. [Correction 04](changes-04.md) removed that gate while keeping the panel closed by default. Unity recompiled with zero Console errors; the rebuilt non-development Android IL2CPP output includes the hotspot activation and click listener. A physical tap was not observed.

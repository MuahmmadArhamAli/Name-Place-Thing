# Correction 03: clean saved-scene default view

The Request 02 Edit Mode captures show the placeholder Status sentence, Retry Public Status Publication button, and Return to Entry/Clear Connection button over the menu before the runtime renderer runs. These are conditional status/recovery controls and should not appear in the normal saved-scene default composition.

In `BootstrapSceneBuilder.cs` and the saved Bootstrap scene, set these controls inactive by default. Keep their serialized references and existing runtime `Render` behavior so they become visible when a real error, public status publication failure, or disconnected return state needs them. The full viewport background and menu must remain intact. If the builder invokes the art helper, the regenerated scene should have the same defaults.

Use one light Unity MCP Edit Mode portrait capture or hierarchy check to confirm the saved scene opens on a clean main menu, then a focused Play Mode presentation check showing an applicable error can activate its control. Confirm zero Console errors. No build, desktop control, or multiplayer run in this correction.

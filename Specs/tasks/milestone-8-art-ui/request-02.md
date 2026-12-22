# Request 02: full viewport background

The Toy Box background must cover the entire screen at different portrait resolutions and aspect ratios. The previous fixed art sizing or safe-area treatment must not leave camera-color bars, exposed edges, or an image that only covers its source resolution.

Keep the decorative background behind the safe-area content. Make its RectTransform stretch to the full Canvas viewport, independent of the safe-area inset; use an appropriate sliced/fill presentation of the existing `Shared/panel_background.png` so resizing retains the border/corner treatment without exposing empty screen area. The CanvasScaler may size controls, but the background's coverage must not depend on one reference resolution. Preserve readable controls and the invisible test hotspot's position inside the safe area.

Update `BootstrapSceneBuilder.cs`, `BootstrapArt.cs`, and `Bootstrap.unity` together where needed. Preserve source art, existing sprite GUIDs, and the recent navigation/phase layouts. Do not create new art, change gameplay, or build.

Use Unity MCP to inspect the saved scene at 360×640, 390×844, and one wider/narrower portrait aspect if practical. Check the rendered outer edges and corners visually, confirm the background RectTransform spans the full Canvas, and check Console errors. Record actual observation in `validation.md` and update task status. Keep this a light visual check.

# Correction 02: reset Entry navigation and record final checks

After the corrected phase captures, the screen routes are built with persistent `SetActive` callbacks in `BootstrapSceneBuilder.Navigate`, while `BootstrapUiSystem.Render` only toggles the outer Entry panel. When a player leaves or loses a room after visiting an Entry subpage, reopening Entry can preserve Host Setup, Browse, or Code as the visible page. The normal return destination is the main menu.

Add a small view-owned reset when transitioning from a connected/busy room state back to Entry. Activate Main Menu and hide Host Setup, Public Lobbies, and Private Code; do not reset while the user is editing a subpage or after a failed Host/Join attempt where their input must remain visible. Ensure the hidden test panel closes on return and cannot leave an overlay open through a phase change. Preserve keyboard focus handling.

Verify with a focused Unity MCP navigation check: visit a subpage, enter/leave a controlled room, then confirm the main menu is visible; attempt a failed join and confirm the code remains available for retry. Check Console errors. Append current sprite, screen capture, touch target, footer, hidden-panel, and mock/live evidence to `validation.md`, and update the task status. No full multiplayer run or build.

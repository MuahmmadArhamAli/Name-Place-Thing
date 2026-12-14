# Review correction 01: bounded history rendering and chat reprojection

Status: required before task completion. This correction follows the task review of the first integrated pass.

## Long completed-round detail

`BootstrapUiSystem.FormatHistoryRound` places an entire valid round in one uGUI `Text`. A large but valid round (for example two players, 20 categories, multiple long lines) can exceed Unity's per-text vertex budget and disappear. Render the detail in bounded sections or pages using the existing scroll view. Preserve every completed category, decision, answer, and score, with a clear way to reach later content. Do not truncate the authoritative history or introduce a gameplay answer limit. Ensure the regular results screen still provides a clear path to the completed detail now stored in History. Use a focused large-record presentation check; no large multiplayer run is required.

## Mask change and retained chat

`BootstrapSystem.OnMatchChanged` clears the client chat transcript when `MaskVulgarWords` changes, but `BootstrapUiSystem.RenderChat` leaves previously instantiated rows visible until revised messages arrive. Remove or hide rows absent from the current projected transcript and ensure an old projection cannot reappear after the new setting. Preserve message ordering and a reasonable scroll anchor across the replacement. Check both off-to-on and on-to-off with retained messages and a delayed revised transfer. Do not show unmasked text while the new setting is enabled.

After correction, recompile in the main Editor, check Console errors, inspect the affected Canvas states through Unity MCP, and update `validation.md` with the exact checks and limits. No desktop control or player build.

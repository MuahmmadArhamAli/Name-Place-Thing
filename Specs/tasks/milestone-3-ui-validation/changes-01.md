# Correction 01: keep the writing roster readable at room capacity

Lead review of `BootstrapUiSystem.RenderWriting` and `BootstrapSceneBuilder` found that `WritingRoster` has a fixed 100-pixel preferred height. A room can have 20 players, so roster lines can clip while the writing ScrollRect has room to scroll.

Size the roster label's preferred height from the number of displayed players (with a sensible minimum) or use another equally simple layout under the existing Writing scroll content. Do not add a new panel or scrolling system. Preserve the existing one-line-per-player status and answer input focus. Verify the 2-player and 20-player label heights with a view-only presentation check; identify it as a layout check, not a network test. Record the correction in the task spec and validation record.

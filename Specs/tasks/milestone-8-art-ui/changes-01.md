# Correction 01: finish reference composition and reachable actions

The first saved-scene captures in `Temp/UiReview/` show the new menu and separate entry routes, but several phase screens still look like one large text scroll card. At 360×640, `Waiting.png`, `Ongoing.png`, `Review.png`, and `RoundScoreboard.png` do not yet match their supplied reference compositions. The rounded button and ribbon art appears vertically compressed; Writing only shows the first category, Review Done is clipped at the bottom, and the Results history action is clipped. `ChatButton.png` and `HistoryButton.png` show the Entry menu, so they do not verify Chat or History.

Required correction, within Request 01:

1. In `BootstrapArt.cs`, `BootstrapSceneBuilder.cs`, and the saved Bootstrap scene, size sliced buttons and ribbons so the drawn shape and text have the reference's visual weight. Verify actual rendered artwork rather than only the RectTransform height. Preserve 9-slice corners and touch target size. Keep decorative art undistorted.
2. Give Waiting, Writing, Review, Results, Chat, and History distinct visual sections and usable card/row hierarchy matching their corresponding ReferenceScreens. Keep data-driven text and all existing gameplay states. Use category panels, roster/vote rows, score rows, and timer/letter emphasis where current presentation permits. Avoid a large empty cream area and plain paragraph as the dominant layout.
3. Keep the primary phase action (Ready/Start where applicable, Writing Done, Review Done, Results/History route) visible and tappable at 360×640. Scroll the content region while keeping the action reachable, or use another simple layout. Check at 390×844 as well. Preserve long lists, multiline input, and focus.
4. Capture actual Chat and History views using a connected controlled presentation or live state, plus the corrected Entry, Host, Browse, Code, Waiting, Writing, Review, and Results. Record screenshot paths and whether each used live or controlled local data. The local fixtures must not remain in the saved scene or fabricate network state in normal play.
5. Recheck the invisible hotspot toggles the hidden test panel, its contents stay hidden by default, and the hotspot does not intercept the top-left navigation control. Keep test actions Editor or Development-only.

Second capture review: the main layouts improved, but `Waiting.png` and `Review.png` still show a clipped blue secondary button immediately behind the fixed red/blue primary footer. Remove, hide, or correctly position duplicate phase Leave actions; the global toolbar already offers Leave. Check Writing and Results for the same overlap and confirm the visible control receives the tap.

Validation is a light Unity MCP visual/interaction pass. Confirm compilation and zero Console errors after the final scene save; no desktop control, build, or full multiplayer run.

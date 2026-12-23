# Handoff: UI polish (for the animations session)

## Start here

- **All of this work is on branch `ui-polish-and-recovery` (commit `b15b257`), which is the branch checked out now.** `main` is still at `8c8d1a2` and has none of it, so don't switch back to `main`.
- The branch may not be on GitHub yet: the push failed with a 403 (token without write access). The user is pushing it themselves.
- Deliberately left uncommitted: `Packages/manifest.json` and `packages-lock.json` (the only change is the `com.coplaydev.unity-mcp` package; earlier commits keep it out, see `push_exclude_mcp.py`), `.mcp.json`, `.vscode/` and the `push_exclude_mcp.*` files.
- Unity MCP is set up for Claude Code through `.mcp.json` (stdio, `uvx --from mcpforunityserver mcp-for-unity`). An MPPM virtual-player clone may also be connected; target the main `Name_Place_Thing` instance.
- The user wants changes made **directly in `Assets/Game/Scenes/Bootstrap.unity`**, not through editor menu tools. The old tools `BootstrapSceneBuilder` and `BootstrapArt` in `Assets/Game/UI/Editor` are outdated: running them would rebuild the legacy UI and undo this work.
- Follow the `unity-coding-conventions` skill: system-first folders, handler interfaces for upward calls, owner-led initialization, `PascalCase` private `[SerializeField]` fields.

## What the UI looks like now

- **Main menu:** logo, tagline card, red "Host a Room", blue "Find a Room" and "Join with Code". The user likes this screen; leave it as is.
- **Entry pages:** Host Setup (room name input, "How many players?" slider 2–20 with a gold value badge, Host Public/Private), Find a Room (room rows with name, players and a state pill), Join with Code (large, widely spaced code input).
- **In a room:**
  - Top bar: a "CODE xxxxxx" pill on the left and a small red "Quit" pill with a power icon on the right.
  - Bottom tab bar: Game, Chat and History. The selected tab is raised with a label, in the style of Royal Match.
  - Pages swipe horizontally between Game, Chat and History.
- **Waiting room:** big "ROOM CODE" card, Public and player-count pills, player rows (crown or player icon, name, ready check or waiting dots, "Tap to remove"), Not Ready and Start Game footer buttons.
- **Writing:** letter tile and round card, timer text, colored category cards (bold name and hint), "I'm Done!" footer.
- **Check Answers:** header card (category name, "Category x of y · Letter B", hint), author headers, answer rows with a vote pill (rejected answers are tinted light red).
- **Scores:** trophy, round title card, "LEADERBOARD", rows with a gold, silver or bronze rank badge, name, +round points and total. First place gets a gold row.
- **Chat:** message cards (teal author, body) with the input and Send button side by side.
- **Loading overlay:** a dimmed screen with a cream card, a ring of 10 spinning dots and captions like "Joining room…" or "Reconnecting… 12s".
- **Error banner:** a centered card at the top of the safe area.

## Fonts and text

- Everything is TextMeshPro; no legacy `Text` or `InputField` remains.
- Body text is Nunito: `Assets/Fonts/Nunito-SemiBold|Bold|ExtraBold SDF.asset`.
- Headings and primary buttons use `HollyBerryPop SDF.asset`, which falls back to Nunito ExtraBold. The face is white, with the outline color matching the background:
  - `HollyBerryPop Ribbon.mat` on the yellow ribbons
  - `Red.mat` on red buttons
  - `Blue.mat` on blue buttons and tab labels
  - `Teal.mat` on the teal background
  - `Card.mat` (teal face, no outline) on cream cards
- The user doesn't want dark heading text.
- Holly Berry Pop has no "·", "—" or "–" glyphs.
- Gotcha: TMP's `Ellipsis` overflow also truncates vertically. Only the `Name` row labels use it; everything else uses `Overflow`.

## Code you'll touch for animations

All of the UI code is in `Assets/Game/UI/Core` (namespace `NamePlaceThing.UI`). DOTween is installed (`Assets/Plugins/Demigiant`).

- **`BootstrapUiSystem.cs`:** the view.
  - `Render(BootstrapPresentation)` decides which panel is shown.
  - `RenderMotion(...)` calls `BootstrapUiMotion`.
  - Row helpers: `SetRowLabel` / `SetRowPart` with recursive `FindPart`, `RankColor`, `RenderTab`.
  - Implements `ITabPagerHandler.OnPageSwiped`.
- **`BootstrapUiMotion.cs`:** the existing motion.
  - `ShowScreen` fades a panel's CanvasGroup from 0.86 to 1 over 0.18 s.
  - `Accent` gives a small scale pulse (round letter tile, timer, done buttons, review header, results title).
  - This is the natural place for new transition and game-start animations.
- **`TabPager.cs`** with **`PagerDragRelay.cs`**, plus the interfaces `Assets/Game/UI/Interfaces/ITabPagerHandler.cs` and `IPagerDragHandler.cs`.
  - Pages are Game (`LivePhase`), Chat and History, inside `Stage/Pager/Page Track`.
  - It settles with `DOAnchorPosX`, 0.3 s OutCubic.
  - Each ScrollRect inside a page has a relay that hands horizontal drags to the pager.
- **`LoadingOverlay.cs`:** a DOTween fade-in plus spinner rotation.
- **`PortraitSafeArea.cs`:** safe-area padding.

## Scene structure

`BootstrapSystem/UI/SafeArea` contains, in order:

- `Status Banner`
- `RoomTools` (top bar)
- `Retry Public Status Publication`
- `Stage` → `Pager` → `Page Track` → (`LivePhase`, `Chat`, `History`)
- `TabBar`

`LivePhase` holds `Entry`, `Room Screen`, `Writing Screen`, `Review Screen` and `Results Screen`. Each screen is a ScrollRect plus a pinned `Phase actions` footer.

`Loading Overlay` is the last child of `UI`.

Row templates are referenced by these fields on `BootstrapUiSystem`: `PlayerTemplate`, `RoomTemplate`, `ReviewAnswerTemplate`, `ScoreRowTemplate`, `ChatMessageTemplate` and `HistoryRoundTemplate`.

The art is in `Assets/Game/UI/Art/Shared`:
- the original toy-box sprites
- icons drawn in code: `icon_chat`, `icon_history`, `icon_game`, `icon_logout`, `icon_power_white`, `icon_check`, `icon_waiting`, `icon_crown`, `icon_player`
- 9-slice sprites: `tab_bar`, `tab_selected`, `pill_white`, `chip_code`, `badge_round`

AI image providers in Unity MCP (fal.ai and OpenRouter) have no API keys set up.

## How to check visually

Screen-space overlay canvases don't appear in normal screenshots, so I rendered them myself:
1. Enter Play mode.
2. Use `execute_code` to call `view.Render(new BootstrapPresentation(...))` with sample `LobbySnapshot`, `RoundSnapshot`, `ReviewSnapshot` and `ScoreRowSnapshot` data.
3. Temporarily switch the canvas to `ScreenSpaceCamera` and render the camera into a 720×1520 RenderTexture, saved to `Temp/Shots`.
4. Before rendering, call `ForceMeshUpdate()` on every TMP label and rebuild all layout groups. Otherwise new rows show up blank.
5. Buttons can look greyed out on the frame a panel opens; that's a capture artifact.

Pager swipes can be tested by calling `TryBeginPageDrag`, `DragPage` and `EndPageDrag` on the `TabPager` directly.

## Not done or not verified

- Nothing has been tested on an Android device since the TextMeshPro and pager work: swipe feel, notch spacing and text sharpness.
- The settings panel (Game Settings) is only restyled; its inputs are still plain number fields.
- Animations are the next task: screen transitions and the game start (round and letter reveal).

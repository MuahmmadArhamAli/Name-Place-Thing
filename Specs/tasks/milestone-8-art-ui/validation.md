# Toy Box UI validation

The art was applied in place with the Bootstrap Editor menu through Unity MCP. The saved scene retains the original controls and serialized bindings. The scene builder applies the same styling when rebuilding the hierarchy.

- The first live Entry check found the supplied logo and an active InputSystemUIInputModule. A synthetic left pointer event sent through the EventSystem invoked one temporary listener on the existing Host Button. The probe restored the existing callbacks and made no host request.
- An isolated probe of the live writing letter renderer resolved the B and Z sprites. A missing letter hid the decorative tile and left the textual presentation available.
- The first portrait layout check found that sprite borders dominated the preferred sizes of buttons. The adjusted import density lets the normal uGUI layouts control sizing while preserving the drawn borders.

- After the density adjustment, compact 360 × 640 and tall 390 × 844 viewport layouts held a 52-unit Host control. Twelve synthetic long public-room rows wrapped to about 78 layout units. The final row reached the viewport at the bottom of the scroll range at both sizes. The layout probe used safe-area dimensions calculated for each viewport and left the actual Game View size alone.
- A 360 × 640 render of the live Entry showed the teal frame, logo, cream card, ribbon, and button artwork. The join and public rooms headings were positioned before their controls in the saved scene.
- The loaded hierarchy contained themed headings for Waiting, Writing, Review, Results, Chat and History, one EventSystem, and 26 valid letter references. Only Entry and the targeted writing letter presenter were observed in Play Mode. Multiplayer progression and actual device input remain unverified.

## Current reference-screen pass

The rebuilt Bootstrap scene uses four Entry pages, one scrollable content region per match phase, fixed primary actions, and separate Chat and History views. The final Unity asset query loaded all 52 source PNGs as sprites with a positive border on all four sides: 11 Shared images, 27 letter assets and 14 screen guides. Production cards and buttons use sliced Images. The logo, icons and letters preserve their aspect. The reference-screen textures are guides.

### Portrait evidence

Unity MCP rendered the scene canvas to a temporary camera and render target with full rectangular portrait bounds at 360 × 640 and 390 × 844. The temporary captures have been cleared. The table records the original filenames and the data exercised in each capture.

| Reference and presentation | 360 × 640 capture | 390 × 844 capture | Input |
| --- | --- | --- | --- |
| 01 Main menu | `menu360.png` | `menu844.png` | Live Play Mode Entry |
| 02 Host setup | `Host a Room.png` | `Host a Room844.png` | Live navigation |
| 03 Public lobbies | `Public Lobbies.png` | `Public Lobbies844.png` | Live unrefreshed room list |
| 04 Private code | `Join by Code.png` | `Join by Code844.png` | Live navigation |
| 05 Waiting | `Waiting.png` | `Waiting844.png` | Controlled host and roster |
| 07 Letter reveal and 08 Writing | `Ongoing.png` | `Ongoing844.png` | Controlled B round and multiline draft fields |
| 09 Round end | `WritingLocked.png` | `WritingLocked844.png` | Controlled locked Writing phase |
| 10 Review and 11 inline invalid votes | `Review.png` | `Review844.png` | Controlled category, participants and answer |
| 12 Chat | `ChatButton.png` | `ChatButton844.png` | Controlled connected transcript |
| 13 Scores | `RoundScoreboard.png` | `RoundScoreboard844.png` | Controlled standings and available history |
| 14 History | `HistoryButton.png` | `HistoryButton844.png` | Controlled published round |

Reference 06 uses the existing spectator presentation. A controlled late join showed the waiting-until-next-round message in the spectator Writing capture (`Spectator.png`). The letter appears beside the active round summary; locked Writing uses the same phase surface until the authoritative review arrives. All fixtures lived only in Play Mode.

### Controls and return navigation

- The normal menu buttons opened Host, Browse and Code. Each Back action returned to Main Menu.
- The transparent top-left hotspot opened the development panel from its default closed state. Its scroll check closed the panel and took Writing to the bottom, with roughly 696 layout units of content in a 248-unit viewport. `diagnostics.png`
- Settled Play Mode EventSystem raycasts at the center of Ready, Start Match, Writing Done, Review Done and the Results History action hit the corresponding controls. The fixed footers provide 56-unit-high hit rectangles. The global room toolbar provides Leave.
- A controlled Connecting-to-Error attempt kept Private Code visible with the entered value available for retry. A controlled admission followed by Leaving and Entry restored Main Menu, hid all three subpages, and closed the development panel. The panel also closed on admission. These navigation checks exercised the production renderer without sending a network request.
- Unity rebuilt and saved Bootstrap, then exited Play Mode. The final Console check returned zero errors. Device input, actual service failure, and multiplayer progression were outside this Editor pass.

### Navigation recheck on the saved scene

A fresh Unity MCP Play Mode probe confirmed the panel started closed. With Private Code open, a controlled transition from Connecting to Error kept the code field visible, editable, and unchanged. The panel closed on admission and on departure. After Connected, Leaving, and Entry, Main Menu was visible and all three subpages were hidden. The probe injected presentation states through the production renderer without sending network requests. Unity returned to Edit Mode and reported zero Console errors.

## Full viewport background

Unity MCP rendered the saved Bootstrap Canvas in Edit Mode to 360 × 640, 390 × 844, and the wider 480 × 640 portrait target. The sliced teal artwork reached the outer edges, the rounded cream frame stayed visible on all sides, and the opaque teal fill covered the transparent sprite corners. A contrasting magenta camera clear color produced zero exposed pixels along the four outermost pixel rows and columns at all three sizes.

The Canvas, art, and fill RectTransforms matched at all three sizes, including the tall viewport's 360 × 779.08 scaled units and the wider viewport's 360 × 480 scaled units. SafeArea was a sibling of both background layers, and the test hotspot stayed under SafeArea. The Edit Mode renders exercised viewport coverage and used the saved menu's placeholder labels. Unity finished script compilation and reported zero Console errors.

## Saved-scene default view

The saved Bootstrap hierarchy showed Main Menu and the sliced background with Status, Return to Entry, and Retry Public Status Publication inactive. A Unity MCP Play Mode probe confirmed that normal Entry also kept all three hidden. A controlled error made the message and Return to Entry visible, while a controlled host publication failure showed the message and retry button. The editor returned to Edit Mode and reported zero Console errors.

## Hidden diagnostics in Android player

The hotspot listener is registered by `BootstrapUiSystem.Initialize` without an Editor or Development Build condition. The saved scene still binds both the hotspot and panel. The listener toggles the local display panel and shows screen dimensions. Its scroll action changes the current scroll position and closes the panel without sending network or gameplay intents.

Unity completed script compilation and domain reload with zero Console errors. The source check confirms the listener is compiled for the normal Android configuration.

The corrected [Android APK](../milestone-8-android-apk/implementation.md) build `build-97db35935d` succeeded with zero errors and one warning. The rebuilt file is 61,982,483 bytes. Generated non-development Android IL2CPP code contains hotspot activation and click listener registration, and the saved Bootstrap scene binds the hotspot and panel. Device tap behavior was not tested.

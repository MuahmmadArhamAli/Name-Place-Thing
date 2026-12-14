# UI correction 01: visible final standings

The live final-standings view had populated score text, but its screenshot appeared blank because a tall uGUI `Text` was vertically centered and clipped by the scroll viewport.

Top-align the result text in the scene builder and any relevant runtime layout. Put final standings ahead of completed-category detail and collapse empty labels so the score rows are visible without scrolling through blank space. Regenerate `Bootstrap.unity` with the same builder, keep existing references, and inspect the actual Game view at final standings. The score rows must be readable within the scroll view. Record the screenshot/view result and Unity compile/Console state in `validation.md`; server score data alone is insufficient.

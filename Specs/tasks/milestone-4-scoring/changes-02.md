# Scoring correction 02: retain locked review decisions in public results

Task 3's review UI must show each locked answer's final valid/invalid decision after the category advances. The current in-progress `CategoryScoreSnapshot` exposes only selected answers and points, which loses those decisions as soon as the next category opens.

Extend the completed-category public result with a bounded, read-only list of that category's revealed answers and final validity, using safe display labels and opaque answer IDs. Keep future-category answers absent. Publish the final decisions and awards together before opening the next category. The UI task will render this summary; do not edit UI files here. Add focused checks for a rejected answer, an unselected valid answer, and no future-category leakage.

## ARC-UI-5834 — the message window's frame after the original (2026-12-26)

With HD on, the frame of the message window in the middle of the bottom strip is made from the original's own picture (issue #5834). The game draws it from the HD pack, so the checks need the pack with the new frame.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | In play, look at the empty message window. | One frame: bright brass on worn grey iron. No second, blurred frame beside it at the left, the top or the bottom. | open |
| 2 | Point at an item in the inventory, so that its icon and text show in the window. | Icon and text stand in the black field, as far from the frame as in the original. | open |
| 3 | Start a fight and point at an enemy. | The same frame round the hit chances. | open |
| 4 | Turn HD off and on. | The frame keeps its place, size and colours. | open |

## ARC-UI-6003 — one frame round the message window of the menu screens (2026-12-26)

With HD on, the message window in the middle of the menu screens' bottom strip has the original's one frame (issue #6003). The checks need the kit with the new `hardware.menu_window` and `board.charcreatebottombar`, and the HD pack with the new frame of #5834.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Open the character editor of a new game, then the shop. | One frame: bright brass on worn grey iron. No second, blurred frame, no rivets. | open |
| 2 | Point at Back. | Icon and text stand in the black field, clear of the frame. | open |
| 3 | Open Load Game. | The same frame. | open |
| 4 | Open New Character and Pick Character. | The middle is black; at its left and right end a narrow strip of the same grey iron, no line of brass. | open |

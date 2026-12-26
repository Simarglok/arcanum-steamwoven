## ARC-UI-6003 — one frame round the message window of the menu screens (2026-12-26)

With HD on, the message window in the middle of the menu screens' bottom strip has the original's one frame (issue #6003). The checks need the kit with the new `hardware.menu_window` and `board.charcreatebottombar`, and the HD pack with the new frame of #5834 (both installed 2026-12-26). New Character, Pick Character, Save and Load draw the kit's strip only when their backgrounds (#5988) are installed; until then they show the HD pack's old strip picture, and New Character and Pick Character no frame.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Open the character editor of a new game, then the shop. | One frame: bright brass on worn grey iron. No second, blurred frame, no rivets. | open |
| 2 | Point at Back. | Icon and text stand in the black field, clear of the frame. | open |
| 3 | Open Load Game. | The same frame. | open |
| 4 | After #5988 is installed: open New Character and Pick Character. | The same frame with an empty black field. | open |

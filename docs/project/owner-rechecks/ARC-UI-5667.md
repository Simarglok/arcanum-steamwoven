## ARC-UI-5667 — a button of the inventory windows answers only its own press (2026-12-27)

Your decision of 2026-12-24 (issue #5667): in Steamwoven a stray drag presses nothing, under the Original rules it presses the button as in the original.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | In Steamwoven open a body, press the mouse on an empty cell, drag onto Take all, wait a second and let go. Do the same with an item of the body in hand. | No click and no pressed button; nothing is taken, and the item goes back to its place. | open |
| 2 | In Steamwoven press the bag button by the hero's portrait and drag onto the doll button. | The view does not change. | open |
| 3 | Do step 1 under the Original rules. | After a moment Take all clicks, and when you let go everything that fits is taken once. | open |
| 4 | In both, press Take all itself, hold it for a second and let go over it. | It clicks at once and again about four times a second; everything is taken once, when you let go. | open |

## ARC-COMBAT-6305 — a Shift click stops a long walk in a turn-based fight (2026-12-27)

In a turn-based fight a click while the hero walks starts nothing new, but with Shift it stops the hero on the next tile. Under the Steamwoven rules this did not work on a long walk or one around a building. The Original rules have no such walks: a click that far does nothing there.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Steamwoven rules, turn-based fight, Fast Turn Based off, your turn: click the ground behind a house, so that the way goes around it. While the hero walks, hold Shift and click any character. | The hero finishes the tile he is stepping on and stops there. The turn stays yours, and no action points go after that tile. | open |
| 2 | The same, but walk by attacking an enemy who stands behind a house or a fence, and Shift-click him while the hero is on the way. | The hero stops on the next tile and does not strike. The turn and the action points left stay. | open |
| 3 | After the stop in step 1 or 2 click the ground without Shift. | The hero walks again with the points he has left. | open |

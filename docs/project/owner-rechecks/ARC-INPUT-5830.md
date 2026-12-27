## ARC-INPUT-5830 — a hidden body under the pointer (2026-12-27)

A body the game does not draw can no longer be named or clicked, as in the original. A critter asleep in a bed is not drawn either, but stays named and clicked.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Cast Disintegrate on a critter and hold the pointer on it while it is hidden (in our game nearly 2 seconds before it is gone, in the original one frame). | No name and no ring show for the hidden body. | open |
| 2 | Do it again and click the hidden body's place. | The hero walks to the tile under the pointer; he does not attack or talk. | open |
| 3 | At night, point at a critter asleep in its bed, then click it. | Its name shows and the click is on the critter, as on one that is awake. | open |

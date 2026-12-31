## ARC-WORLD-6786 — killed creatures lie where they fell when you come back (2026-12-31)

After the way out of the Crash Site cave some of the killed creatures lay on the cells where they had stood at the start of the game, away from their blood. Now each lies where it fell.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Crash Site, turn-based: let the wolves and boars come to you, best on the east side of the wreck, and kill them away from their first places. Go into the cave and come out again. | Every body lies on its own blood, at the same place as before the cave. | open |
| 2 | Walk to the bodies and search one. | The hero goes to the body where it lies, and its things are there. | open |
| 3 | Save there, load, look again; then the same with a load made in the cave. | Nothing has moved. | open |
| 4 | Lead a creature far from its place, do not kill it, go into the cave and come back at once. | It is near the place you left it at, not back at its first place. | open |
| 5 | Load the save you made after you saw the fault. | The bodies lie on their blood again. | open |

Not part of this check: a creature led more than a window (about 64 cells) from its first place may still be missing from the picture after the way back (#6791), and a body turns to its first facing as it falls (#6792).

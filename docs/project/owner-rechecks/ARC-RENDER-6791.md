## ARC-RENDER-6791 — creatures from far away are seen when you come back (2026-12-31)

A creature that followed you, or was killed, more than a window's width from its first place could be missing from the picture after a way back or a load, though it was there: its blood lay on the ground without a body. Now it is drawn.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Crash Site: let the creatures from the east side come after you to the west side of the wreck and kill them there. Go into the cave and come out again. | Every body lies on its blood; there is no blood without its body. | open |
| 2 | Point at such a body and search it. | Its name shows, the hero goes to it and its things are there. | open |
| 3 | Do the same with one creature you do not kill, go into the cave and come back at once. | You see it near the place you left it at, and it moves and fights as before. | open |
| 4 | Save there, load, look again; then walk to the east side and back. | Nobody is missing and nobody is there twice. | open |

Not part of this check: a body turns to its first facing as it falls (#6792).

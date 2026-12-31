## ARC-WORLD-6846 — creatures made by a script no longer vanish (2026-12-31)

Some enemies keep calling new creatures while you fight them, as in the haunted castle of Ashbury. Such a creature was removed from the game when it had to go home to a part of the map that was not loaded. Now it is at its place.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Original, haunted castle of Ashbury: let creatures that were called during your visit run after you to the way out, leave before one strikes and come back at once. Walk to where they were called. | The creatures are there. Before, they were gone for good. | open |
| 2 | The same, but save and load at the entrance when you are back, wait half a minute, then walk there. | They are still there. | open |
| 3 | Walk into Tarant and Shrouded Hills by day and by night. | No stutter that was not there before. | open |

## ARC-COMBAT-6692 — using and throwing an item while the hero walks in a round (2026-12-30)

In a turn-based fight an item used from the item cursor was refused while the hero still walked. The hero now gives up the walk and does it. A held item
pressed on a foe or a thing is refused until the walk is over, as an attack is; before, the hero stopped for it.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Turn-based fight: order a long walk, and while the hero walks use a healing kit on a wounded companion. | The hero leaves the walk, goes to the companion and heals them. | open |
| 2 | The same with a trap device, set on a tile. | The hero leaves the walk, goes to the tile and sets the trap. | open |
| 3 | Order a long walk, drag an item from the hotkey bar while the hero walks, and press it on the ground. | The hero stops and throws it. The points of the steps already taken are gone, no others but the throw's. | open |
| 4 | The same, but press it on a foe while the hero walks. | Nothing happens and the walk goes on; the item stays on the cursor. Pressed again when the hero stands, it is thrown. | open |

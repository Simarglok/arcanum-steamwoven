## ARC-UI-5763 — a broken item is red in the inventory (2026-12-27)

A weapon or a piece of armour that broke (a critical miss, blows on armour, a hard door or chest struck with a sword) now turns red in the inventory, as in the original. With HD off and with HD on.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Strike a chest or a door with a weak weapon until the weapon breaks, then open the inventory. | The weapon left the hand and lies in the grid; its picture is red and black, without any other colour. | open |
| 2 | Pick the broken item up with the pointer and put it back. | On the pointer it has its usual colours, in the grid it is red again. | open |
| 3 | Open a chest or a merchant's window with the broken item in the pack, and put the item into the chest. | Red in both grids. | open |
| 4 | Let a master of Repair mend it. | The usual colours are back. | open |

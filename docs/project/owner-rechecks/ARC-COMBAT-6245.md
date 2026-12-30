## ARC-COMBAT-6245 — a throw at an item lying on the ground (2026-12-30)

An item thrown at another item on the ground now hits it also when you dropped that item yourself, made it or brought it from another map. Before, only an item that had never been moved could be hit.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Drop a potion or a weapon, step a few tiles away, take a heavy weapon onto the cursor in the inventory and click the dropped item. | The weapon hits the item and falls on its tile; a damage number stands over it. | open |
| 2 | Throw at the same item several times. | It breaks in the end and stays broken on the ground; one more hit destroys it. | open |
| 3 | In combat mode click an item on the ground, then another one with Alt held. | The hero picks it up both times and does not attack it. | open |
| 4 | Drop two items on one tile, so that they make a pile, and throw something at the pile. | Nothing in the pile is damaged. | open |

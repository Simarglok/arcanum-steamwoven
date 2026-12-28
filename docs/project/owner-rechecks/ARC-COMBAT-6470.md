## ARC-COMBAT-6470 — a throw at an occupied bed flies at the sleeper (2026-12-28)

An item thrown at a bed somebody sleeps in is now thrown at the sleeper. Before, it hit the bed and the sleeper noticed nothing.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | At night, find a townsperson asleep in a bed. Open the inventory, take a throwing weapon onto the cursor and click the bed. | The weapon flies at the sleeper and usually hits, since a sleeper is easier to hit. | open |
| 2 | Watch the sleeper during the flight. | They stay in the bed until the weapon arrives, then get up, hurt, and react. | open |
| 3 | Throw until one misses. | The sleeper stays asleep, unless a missed item happens to strike somebody. | open |
| 4 | Throw at an empty bed. | The item hits the bed every time and falls at it. | open |

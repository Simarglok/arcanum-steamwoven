## ARC-WORLD-6388 — the world map follows the party and keeps the route (2026-12-27)

The world map now stays centred on the party while it travels, remembers the route after an encounter, and opens while the hero walks.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Set a far route point on the world map and press Travel. | The party stays in the middle of the view and the map moves under it. Only near the map's edge does the party leave the middle. | open |
| 2 | Travel until an encounter stops the journey. Deal with it, wait a few seconds and open the world map. | The route points are still there and the line starts at the hero. The journey does not start by itself; Travel goes on to the same goal. | open |
| 3 | Start a journey, close the map with `W` on the way, walk some distance and open the map again. | The rest of the route is shown from the new place. In Steamwoven the party then follows the line; in Original it takes the old steps and jumps onto the point at the end. | open |
| 4 | Click far away so that the hero walks, and press `W` on the way. Do it again with the Map button and with the controller stick held. | The hero stops and the map opens, every time. | open |
| 5 | With a route left over, load a save and open the map. | No route points. | open |

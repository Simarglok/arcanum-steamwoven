# The world map's view and route during and after a journey (ARC-WORLD-6388)

2026-12-27: read from the exports of the retail 1.0.7.4 executable (the decompiled C) for
[#6388](https://github.com/Simarglok/arcanum-steamwoven/issues/6388) by two readers (the issue's and the task's); F1, nothing run. It continues
[WM12, WM13, WM18](ui-audio.md#world-map-window-arc-ui-073) and [WT9..WT12](world.md#world-map-travel-arc-res-068).

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6388-1 | the view during a journey (0x564C20 → 0x563590) | Every travel step centres the view on the party before it redraws; there is no margin at which it starts to follow. The offset stops at 0 on the left and top; the right and lower limit is half a view too large (WM13), so near those edges the view shows blank fill. | Original, both modes; the limit is a technical bug, fixed in both |
| R6388-2 | the route after a close (0x5595B0, 0x560F40, 0x561520, 0x5615D0; 0x560760, 0x5607E0, 0x560FA0) | Neither the close nor the normal open writes the waypoint count (0x64E408) or the step index (0x65E968). The next open shows the waypoints and the Travel button; nothing goes on by itself. | Original, both modes |
| R6388-3 | a kept route from another place (0x565170, 0x5643E0) | The next step reads the route buffer at the kept index and goes on from the party's place now. The segment's last step puts the party on the segment's end, however far that is. | Original keeps it; doubtful behaviour, Steamwoven plans the way anew (`ReopenedRouteKeepsSteps`) |
| R6388-4 | what clears it | The arrival and a refused segment (0x564C20), the removal of the last waypoint (0x564840), the teleport spell's open (0x560790, before the open's refusals) and the interface reset (0x560200 through 0x53E6E0). The reset runs at the quit to the main menu (0x541710), after the death and the end of the game (0x57D410), and in a load before the save is read (0x5432B0 → 0x541710). | Original, both modes |
| R6388-5 | a step past the map's edge (0x4CFFA0) | The neighbour of an edge sector is refused and nothing is written, so the party stays in its sector and the step index goes on. Only R6388-3 can meet it. | Original, both modes |
| R6388-6 | the open while the hero walks (0x5607E0 → 0x424070) | The order of WM3 has no test for movement. After the refusals the hero's runs are interrupted at level 4, which ends a walk at once with the hero on its tile. | Original, both modes; here the hero first ends its step |

**Built:** `KeptWorldRoute` and `AreaWorldMap` (world), `WorldJourney.TakenUpAt` (simulation), `WorldMapPressStep.StopHero`, the viewer's opener and view.
Before, the view moved only when the marker had left it, every open began without waypoints, and a press between two cells was lost without a word.

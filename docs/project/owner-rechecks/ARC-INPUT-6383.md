## ARC-INPUT-6383 — the view stays after a map load (2026-12-27)

After every map load the view followed the walking hero until you moved it by hand. Now a load centres the view once and leaves it there.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Go to another map (an exit or the world map) and, without scrolling, click a place to walk to. | The hero is in the middle on arrival, then walks and the view stays still. | open |
| 2 | Load a save and walk with the mouse. | The same: the view stays still. | open |
| 3 | Open and close the inventory, then walk with the mouse. | The view centres on the hero when the window opens and then stays still. | open |
| 4 | Travel by the town map. | The view follows the hero by jumps, as before. | open |
| 5 | With a gamepad: walk with the left stick after a load, then take the mouse and click a place to walk to. | The view follows while you walk with the stick and stays still on the mouse walk. | open |

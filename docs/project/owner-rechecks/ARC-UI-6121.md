## ARC-UI-6121 — the Fate Point window over a change of map (2026-12-28)

The Fate Point window closed by itself whenever the hero went to another map. It now stays open, as in the original.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Open the Fate Point window (`F`), arm one kind and walk through a door or passage that leads to another map. | On the new map the window is still open and the armed kind is still down. | open |
| 2 | On the new map press the armed kind again, then Space. | The point comes back, and Space closes the window. | open |
| 3 | Open the window and load a save. | The window is closed after the load. | open |

## ARC-UI-6158 — a save that does not load, chosen right after the start of the game (2026-12-27)

The load window stays open and tells the failure as the original; "Last Save" gives the menu back with the same words. Put a damaged save (a copy of a save with its text cut off in the middle) into the save folder first; a copy made last is the newest one.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Start the game, open Single Player, Load Game and load the damaged save. | "Save Game Corrupt!  Load Failed!" with the icon and its sound in the message window, as in the original; the window stays open and the row stays chosen. | open |
| 2 | In the same window load a good save. | It loads. | open |
| 3 | Start the game again and press Single Player, Last Save (the damaged save is the newest). | The menu comes back with the same words and the sound. The original stays on the black "Loading Save Game..." until Escape; this is a deliberate difference. | open |

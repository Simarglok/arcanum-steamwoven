## ARC-UI-6272 — a save whose map does not load, chosen over a running game (2026-12-27)

Needs a save of a map whose files are missing or damaged, which an ordinary installation does not have, so the smoke stage `menu` checks it; what the owner can see is that an ordinary load of another map still works.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | In play, press Escape, Load Game, and load a save made on another map. | The window's picture stands with the clock, then the saved game is there and neither the window nor the menu is left. | open |
| 2 | Quit to the main menu; Single Player, Last Save, with the newest save made on another map. | "Loading Save Game..." with the clock, then the saved game; the menu's song ends. | open |

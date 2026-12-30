## ARC-UI-5807 — the glow of the bottom strip's lamps and columns (2026-12-28)

On by default since ARC-UI-6780, which also makes it move (set "Animation" Off to judge the still light): the launcher's tab "HD effects" (shown with HD On) has the switch "Glow of lamps and columns" (issue #5807).

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Turn the glow on, play and look at the health and fatigue columns. | Red and blue light lies on the brass, the glass and the wood close to the liquid; the numbers, the buttons and the message window look as before. | open |
| 2 | Take a wound, then heal. | The number changes at once, the liquid goes to its new level in a third of a second, and the light goes with it. An empty column has no light. | open |
| 3 | Gain experience until a new lamp lights. | The lamp lights up softly and the caps beside it are lit. | open |
| 4 | Load a save with another health. | The levels stand at once. | open |
| 5 | Turn the glow off, or HD off. | Everything is as before. | open |

## ARC-GPAD-6428 — two boxes answered with a gamepad (2026-12-28)

The question whether to quit and the start-up box about an unusable HD pack took the gamepad's buttons and did nothing with them. Now A accepts and B declines. The original has no gamepad, so `same` means "works as described".

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | In the game, close the window (Alt+F4, Cmd+Q or its close button) and press B on the gamepad. | The question closes and the game goes on; the hero does nothing because of that press. | open |
| 2 | Close the window again and press A. | The game ends. | open |
| 3 | Only if the box "HD pack problem" ever comes up at the start: press A. At another start press B. | A goes on with the original graphics, B closes the game. | open |

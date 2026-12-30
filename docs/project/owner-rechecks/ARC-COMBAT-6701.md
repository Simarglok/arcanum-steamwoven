## ARC-COMBAT-6701 — the refused exit from combat mode is told (2026-12-30)

Under attack the hero cannot put the weapon away. Now the message window says so in the game's own words.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Real-time fight, somebody near the hero fights him. Press **R**. | The hero stays in combat mode and the message window shows the game's line that he cannot leave it under attack. No sound. | open |
| 2 | The same with the Combat button of the bar, then with a right click in the world while the hero stands. | The same line. | open |
| 3 | The same within 3 seconds after another message, such as a message of the fight. | The hero stays in combat mode; the older message stays and the line is not shown. | open |
| 4 | When nobody fights the hero any more: **R**. | The hero leaves combat mode, no line. | open |
| 5 | Gamepad, step 1 with LB. | The line stands once, beside the prompts. | open |

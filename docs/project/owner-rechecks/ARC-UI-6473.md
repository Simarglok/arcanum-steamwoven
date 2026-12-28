## ARC-UI-6473 — the character sheet tells its texts when the pointer rests (2026-12-28)

A text comes when the pointer stops on a part of the sheet, as in the original, and no longer while the pointer crosses the sheet. The skills, tech and spells pages and the editor of a new character do the same, in both rule modes.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Open the character sheet, wait a few seconds after the last message and sweep the pointer over the stats without stopping. | No texts flicker in the message window. | open |
| 2 | Stop on a stat, then on a skill, a discipline and a spell. | The text comes at once at each stop. Moving off takes it away. | open |
| 3 | With a free point press a + and keep the pointer still. | The point is spent and the text goes. A small move and a stop bring it back. | open |
| 4 | Do steps 1 and 2 in the editor of a new character. | The same, in the message window at the bottom. | open |

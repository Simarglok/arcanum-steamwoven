## ARC-UI-6452 — the bar buttons tell their names when the pointer rests (2026-12-28)

A name comes when the pointer stops on a bar button, as in the original, and no longer while the pointer crosses the bar. The spells and skills panes give and take the message window at the same moment. Both rule modes do the same.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | A few seconds after the last message, with no spells or skills open, sweep the pointer over the top bar's buttons without stopping. | The buttons light up, no names flicker in the message window. | open |
| 2 | Stop on one of them. | Its name comes at once. Moving off takes it away. | open |
| 3 | Open the spells pane, move the pointer up over the world and stop. | The message window shows the log again. Back over the bottom bar, at a stop, the spells return. | open |
| 4 | With the spells pane open move the pointer in one quick movement onto the clock and stop. | The pane gives way to the log, without the time and date. Leave the clock and enter it again: they show. | open |
| 5 | Press a top bar button, drag off it onto another button, let go and move a little. | Nothing opens; the button under the pointer lights up and at a stop shows its name. | open |

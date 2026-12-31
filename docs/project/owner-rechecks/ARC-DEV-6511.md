## ARC-DEV-6511 — a slow frame is no stop of the pointer (2026-12-31)

A frame that took long while the pointer moved could write a bar button's name, as if the pointer had stopped. Now the name comes only after a frame without a move, as in the original. Both rule modes do the same. The character sheet's hover texts follow the same rule.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | A few seconds after the last message, sweep the pointer over the bar's buttons without stopping, best while the game is busy (just after a map has loaded). | The buttons light up, no name comes. | open |
| 2 | Stop on a bar button, then on an attribute of the open character sheet. | The name or text comes at once and goes when the pointer leaves. | open |

## ARC-GPAD-1375 — the world waits while a pad player looks at a window (2026-12-27)

With Controls: Pad Interface, an open window or a target pick stops real time while the pad is in hand. The mouse and keyboard play as before. The schemes have no
buttons of their own yet, so open the windows with the keyboard and then press a pad button to take the pad in hand.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Options, Controls, Controls: Pad Interface. In a town with people walking, press I, then press any pad button and wait a second. | The people stop where they stand. | open |
| 2 | With the inventory still open press Shift and wait a second. | The people walk on: the keyboard is in hand. | open |
| 3 | Press a pad button again so that the people stop, then close the inventory. | They walk on at once, without a jump. | open |
| 4 | Set Controls to Original Windows and repeat step 1. | The people go on walking behind the inventory. | open |
| 5 | Options, Controls: move each stick slider, set Pad Holds to Toggle, close the game and start it again. | The page keeps the values. | open |
| 6 | Turn-based combat with Pad Interface: open the inventory on your turn, press a pad button, close it. | The round is as without the pad. | open |

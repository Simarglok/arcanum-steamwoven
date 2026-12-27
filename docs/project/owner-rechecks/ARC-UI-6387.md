## ARC-UI-6387 — identify and repair windows: the price on hover, one click pays (2026-12-27)

Resting the pointer on an item now shows its description and the price at once, and a single click pays. Ask a merchant or a smith to identify or to repair your items.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Ask to identify an item and rest the pointer on an unidentified one, without a click. | The message window at the bottom describes the item; the line at the top left names the price at once. | open |
| 2 | Move the pointer to an empty cell. | The line with the price goes away. | open |
| 3 | Click the unidentified item once. | It is identified and 100 coins are gone after this one click; the message window shows its true name. | open |
| 4 | Click an identified item. | Nothing is paid. In Steamwoven the line says that it is already identified; the original wipes that line at once. | open |
| 5 | With fewer than 100 coins click an unidentified item. | Nothing is paid. In Steamwoven the merchant says that you cannot pay; the original wipes that line at once. | open |
| 6 | Ask for a repair, rest the pointer on a damaged item and click it once. | The price shows on the rest; the one click repairs and pays. | open |
| 7 | With a gamepad: step over the items with the D-pad, then confirm. | Each step shows the price of the item; one confirm pays. | open |

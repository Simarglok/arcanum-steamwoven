## ARC-SCRIPT-6261 — the merchant's line stays when a move is refused (2026-12-28)

The line under the merchant in the trade window now holds only what the merchant says. A refusal is written in the message window at the bottom, as in the original.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Rest the pointer on a ware until the merchant names a price, then press the arrange button. | The items are laid out, the merchant's words stay. | open |
| 2 | With a full pack, rest on a ware you can pay for and drag it over to your items. | The ware stays with the merchant, the merchant's words stay, the message window says there is no room. No coins are taken. | open |
| 3 | Do the same with a right click on the ware. | Steamwoven rules: the same message. Original rules: nothing is said. | open |
| 4 | Show your own figure, rest on a ware, then drag a worn ring to the other ring slot, and a weapon onto the boots. | The merchant's words stay both times; the second time the message window says why it cannot be worn. | open |
| 5 | Drag your weapon onto a slot of the merchant's figure it does not fit. | It goes back, the merchant's words stay, nothing is said. | open |
| 6 | Repeat step 2 in the shop before a new game. | The same, in the message window of the menu. | open |

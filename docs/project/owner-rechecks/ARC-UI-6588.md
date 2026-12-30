## ARC-UI-6588 — a usable item on a quick slot is used (2026-12-29)

Put a stack of healing salves or potions into the pack and drag one onto slot 5 of the hotkey bar.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Hurt, with the inventory closed, hold Shift and press 5. | The hero is healed, the number on the slot falls by one, the item stays on the slot. | open |
| 2 | Press 5 without Shift. | The target cursor opens for an item that needs a target; a click on the hero or another creature uses it, a right click cancels it and nothing is spent. | open |
| 3 | Open the inventory and click slot 5 with Shift held. | The inventory closes and the item is used, as in the original. | open |
| 4 | Use the last one. | The slot is empty; its key and a click on it do nothing. | open |
| 5 | In a turn-based fight use one on your turn, then press 5 and click the slot on an enemy's turn. | 4 action points on your turn; nothing on the enemy's. (Original rules: the click works on the enemy's turn and costs nothing.) | open |
| 6 | Put a scroll that works on an item of the pack (Divine Magick) on a slot and press its key. | The inventory opens with the cursor over it. (Original rules: the cursor opens over the game view and finds nothing.) | open |
| 7 | Put a book or a note on a slot and press its key. | The reading window opens. | open |

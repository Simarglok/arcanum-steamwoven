## ARC-UI-6502 — more ways an item goes back from the cursor (2026-12-28)

To take an item onto the cursor: open the inventory (I) and drop an item on the round view; the window closes and the item hangs on the pointer. The "put-down sound" is the short knock of an item; coins ring.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | With an item on the cursor let an enemy knock the hero out. | The item leaves the pointer as he falls, with one put-down sound. | open |
| 2 | With an item on the cursor press F7. | One put-down sound, the item is in the inventory again, the game is saved. | open |
| 3 | With an item on the cursor click the upper or lower half of the message window. | One put-down sound; the text does not scroll. | open |
| 4 | Take some coins onto the cursor and click the bar beside the hotkey slots, then again on a slot. | The coins ring once each time and are back; the slot does nothing. | open |
| 5 | Drag an item off the hotkey bar with the right button, then throw it with a left click. | One put-down sound at the click, then the throw. | open |

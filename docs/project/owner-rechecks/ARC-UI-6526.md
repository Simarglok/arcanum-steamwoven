## ARC-UI-6526 — the hotkey bar and an item on the cursor (2026-12-30)

An item on the cursor used to stay there when it was let go over the hotkey bar, and the slot was used instead. Now the bar takes it.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | In the inventory drop an ordinary item (no weapon, coins or ammunition) into the round view, so that it hangs on the cursor, then click a hotkey slot. | The item is in the slot, one sound, and nothing is used. An item that was in the slot is in the pack. | open |
| 2 | Do it again with a second item of the same kind. | It goes back to the pack with one sound, and the message window says why. | open |
| 3 | Drag an item out of its slot with the right button and let go over the world. | It is back in its slot, one sound. | open |
| 4 | Drag it with the right button again and, still holding, click the ground with the left button. | The item is thrown there and its slot is empty. | open |
| 5 | Open the inventory, drag an item from its slot with the right button and let go over the pack. | It lies in the pack at that place, the slot is empty and the window stays open. | open |

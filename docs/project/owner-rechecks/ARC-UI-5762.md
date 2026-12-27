## ARC-UI-5762 — the sound of an item put down in the inventory or on a hotkey slot (2026-12-27)

Sound only; nothing looks different. Any map, a hero with some items; "put-down sound" is the short knock of an item, coins ring.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Open the inventory (I), take an item and release it on a free place of the grid, then on its own place. | One put-down sound each time. | open |
| 2 | Release an item on a place where it does not fit (another item lies there). | Silence; the item stays where it was. | open |
| 3 | Release an item outside the grid. | It goes back with one put-down sound. | open |
| 4 | Move the pile of coins to another cell. | The coins ring. | open |
| 5 | Put an item on an empty wear slot; then another one of its kind on the now filled slot. | One put-down sound; at the swap a put-down and a pick-up sound together, the old item is on the cursor. | open |
| 6 | Release an item on a hotkey slot; drag it with the right button to another slot. | One put-down sound each time. | open |
| 7 | Drag a skill or a spell with the right button onto a hotkey slot. | Silence. | open |

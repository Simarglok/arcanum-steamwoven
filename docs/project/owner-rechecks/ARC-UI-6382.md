## ARC-UI-6382 — a dragged item stays above the bars (2026-12-27)

An item dragged from a window went behind the quick bar. Now what you drag stays above the bars and their slots until you let it go.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Open the inventory, pick up an item and move it slowly over the quick bar's slots, the message window and the top bar. | The whole item is seen above everything. | open |
| 2 | Drop a small item on a free quick slot. | It lands in the slot, as before. | open |
| 3 | Do step 1 with a trader's item in the trade window and with an item in a chest. | The whole item is seen above everything. | open |
| 4 | With the right button drag an item from one quick slot to another, over the use slots at the left. | Its picture is above the slots and the bar all the way. | open |
| 5 | Drag a spell and a skill from their panes to a quick slot. | The icon is above everything, as before. | open |
| 6 | Turn the HD interface off and repeat step 1. | The same. | open |

## ARC-WORLD-5774 — coins and ammunition dropped on one tile become one stack (2026-12-27)

Coins dropped twice on the same tile lay in the junk pile as two stacks. Now they are one, and so are arrows, bullets and the like.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Drop 10 coins from the inventory, then 15 more without moving, and open the pile. | The pile holds one stack of 25 coins. | open |
| 2 | Drop a part of an ammunition stack twice on that tile and open the pile. | One stack of that ammunition with both parts, beside the coins. | open |
| 3 | Save, load, open the pile and take everything. | The counts are the same, and you have as many coins and as much ammunition as at the start. | open |

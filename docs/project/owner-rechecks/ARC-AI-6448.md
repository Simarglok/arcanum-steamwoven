## ARC-AI-6448 — a Shift order on a door behind a window (2026-12-28)

After a jump through a window with Shift held the hero works a door two tiles away also when a table, a barrel or somebody is between him and it, as in the original. Only a wall stops him.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | The underground of Vendigroth: stand right at the window at tile 1862, 2000, hold Shift and click the door at 1862, 2003 on the other side. | The hero jumps through the window, takes one more step and the door opens or says that it is locked. Before, he jumped in and did nothing. | open |
| 2 | Any house: the same with a door farther inside than two tiles. | The hero jumps in, takes one step and stops; the door stays as it is. | open |

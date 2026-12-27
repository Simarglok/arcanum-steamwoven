## ARC-UI-6384 — asking how many of a stack no longer jerks the picture (2026-12-27)

When the game asked how many units of a stack to move, the whole item window jumped up for one frame. Now only the panel with the count appears.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Open a chest and right click your bullets, then Cancel; repeat a few times. | Only the count panel at the bottom comes and goes; the window, its round picture and the bars stand still. | open |
| 2 | In the inventory drag the gold, then the bullets, onto the drop picture at the lower right, and Cancel. | The same: nothing but the count panel moves. | open |
| 3 | With a trader right click a stack of ammunition to sell or buy it, and Cancel. | The same. | open |
| 4 | Turn the HD look off and repeat step 1. | The same; the round picture keeps showing the hero. | open |

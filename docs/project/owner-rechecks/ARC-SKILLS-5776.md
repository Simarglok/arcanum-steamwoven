## ARC-SKILLS-5776 — coins can be planted on a victim (2026-12-27)

In the pick-pocket window the hero's coins went back to their place. Now they are planted like any other item, at most 100 at a time.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | With more than 100 coins use Pick Pocket on a person in Tarant and drag your gold onto their side of the window. Repeat until it succeeds. | No window asks how many. On a success you have exactly 100 coins less and the victim's gold is 100 more; on a failure no coins move. | open |
| 2 | Do it again with fewer than 100 coins left. | All of them move and the gold pile leaves your inventory. | open |
| 3 | With an untrained hero keep trying until you are caught. | The victim reacts as to a caught theft; you keep the coins of that attempt. | open |

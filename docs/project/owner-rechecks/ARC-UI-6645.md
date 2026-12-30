## ARC-UI-6645 — the steal window closes when an attempt starts (2026-12-30)

A theft or a plant now closes the steal window at once, in both rule modes, as in the original. The hero walks up and tries in the open map. Before, the window stayed open until an attempt was noticed.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | In Shrouded Hills use Pick Pocket on a person some steps away and drag one of their things into the hero's bag. | The window closes at once. The hero walks up to the person and tries; a won thing lies in his bag. | open |
| 2 | Do the same with a right click on a thing of theirs, and with one of the hero's own things dragged to their side. | The window closes each time. For another attempt the skill is used on the person again. | open |
| 3 | Drag a thing of theirs and let it go outside of both bags. | Nothing is tried and the window stays open. | open |
| 4 | With the gamepad: open a pocket, choose a thing, press A and "Try it". | The page closes, the hero walks up and tries, and a notice in the world says what came of it. | open |

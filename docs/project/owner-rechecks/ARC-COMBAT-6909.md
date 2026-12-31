## ARC-COMBAT-6909 — a body that lay on the map from the start stands up when raised (2026-12-31)

Raised, it was still drawn lying until it moved, and it did not fall when it died again. It can be checked together with the steps of ARC-WORLD-6904, on the same bodies in the Black Mountain Clan mines (dead bandits, thieves and a gnome wizard). The raised one may attack you.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | In the mines cast Resurrect on a body that lay there when you came. | It stands at once where it lay, without a get-up animation. The other bodies stay as they are. (The blood under it stays too, that is [#6916](https://github.com/Simarglok/arcanum-steamwoven/issues/6916).) | open |
| 2 | Save and load before it walks away. | It stands. | open |
| 3 | Kill it. | It falls with its dying animation and lies with a pool of blood. | open |
| 4 | Save and load again. | It lies. | open |

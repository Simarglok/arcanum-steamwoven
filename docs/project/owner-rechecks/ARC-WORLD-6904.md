## ARC-WORLD-6904 — a body that lay on the map from the start is alive after a raise (2026-12-31)

Raised, it still counted as a body: its inventory opened as loot. The bodies at the crash site cannot be raised; the first ones that can lie in the Black Mountain Clan mines (dead bandits, thieves and a gnome wizard).
The raised one may still be drawn lying until it moves, that is [#6909](https://github.com/Simarglok/arcanum-steamwoven/issues/6909). It may attack you.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | In the mines click a body that lay there when you came. | Its inventory opens as loot. | open |
| 2 | Cast Resurrect on it (the spell or a scroll) and point at it. | It is shown as a living one with its health, and a click no longer opens it as loot. | open |
| 3 | Save, load, point at it again. | The same as in step 2. | open |
| 4 | Kill it and click it. | Its inventory opens as loot again. | open |

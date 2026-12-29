## ARC-SCRIPT-6517 — a thrown weapon with a script of its own (2026-12-29)

Some weapons do extra damage through a script of their own. Thrown, such a weapon now does that extra damage first and the damage of the blow after it; before, it was the other way round. A target that the extra damage kills is not struck again.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Take the axe Harrow, which lies in the Wheel Clan (it does extra damage by its own script), and throw it from the inventory at a strong creature. | The creature loses hit points twice at one hit: from the axe's script and from the blow. The axe lies on its tile. | open |
| 2 | Throw it at a weak creature, or one that is nearly dead. | It dies once, with one death animation. When the script's damage killed it you get no experience for the kill, as with a blow of the same axe. | open |
| 3 | Throw one of the items that turn into a creature at somebody. | The creature appears once, as before, and attacks or follows you. | open |

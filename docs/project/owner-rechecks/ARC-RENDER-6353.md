## ARC-RENDER-6353 — the corpse of a polymorphed creature (2026-12-28)

A dead or knocked-out creature now lies in the body it has at that moment. Before, one killed under Polymorph lay as the monster, and after a load the body could be the wrong one.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Cast Polymorph on a person and kill them while they are a monster. | The spell ends with the death: the person falls and lies in their own body, not as the monster. | open |
| 2 | Save with that corpse in view. Load an earlier save in which the person lives, polymorph them again, then load the save with the corpse. | The person lies in their own body from the first moment. | open |
| 3 | Polymorph a person, knock them out (fists or a stamina spell) and save. Load an earlier save and then this one. | The monster lies there, not the person, until it gets up or the spell ends. | open |

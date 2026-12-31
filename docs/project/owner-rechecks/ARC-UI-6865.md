## ARC-UI-6865 — the resistances of the character sheet count the armour (2026-12-31)

The sheet of a companion showed the resistances of a naked one, the hero's sheet told what an unidentified magickal armour does, and the sheet of an undead, an animal or a machine stopped at 95. The fight always read the right numbers; only the sheet was wrong.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Open a companion's sheet from the follower menu (Character Sheet) and note the five resistances. Take the armour off in the companion's inventory and open the sheet again. | With the armour on the numbers are higher, by what the armour's description names; off, they fall. | open |
| 2 | Put an unidentified magickal armour on the hero and open his sheet (C). Then have it identified and open the sheet again. | Unidentified, only the plain part of the armour counts. Identified, its magic part is added. | open |
| 3 | Cast Read Aura on an undead or a mechanical creature. | Its resistances may stand above 95, mostly poison at 100 or more. | open |
| 4 | With the gamepad open the hero's sheet with the same unidentified armour on. | The same numbers as in the sheet of the mouse. | open |

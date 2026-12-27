## ARC-UI-5769 — a maintained spell's slot shows on whom the spell lies (2026-12-27)

Pointing at a slot of the maintained spells at the top now also marks the spell's object on the map: a critter gets the same rings as under the pointer.
The text names only the spell, as in the original. Before, nothing on the map was marked.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Cast a maintained spell on yourself (Shield of Protection) and point at its icon at the top. | The spell's hint in the message window; white rings on your hero. | open |
| 2 | Cast a maintained spell on a companion (Agility of Fire, for example) and point at its icon. | The rings are on the companion; the text does not name them. | open |
| 3 | Summon a creature and point at the spell's icon. | The rings are on the creature. | open |
| 4 | From the icon move the pointer along the top strip, then down onto the ground. | On the strip the rings stay; on the ground they go. | open |

## ARC-WORLD-6380 — arriving while a companion casts (2026-12-27)

A journey over the world map could end on an empty screen when a companion began a spell in the moment of the arrival. The arrival
now always shows the new place; a spell that had just begun ends with the change of place, as in the original.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | With Virgil in the party take some damage, so that he heals you, and open the world map while he casts; travel to another place. Do it a few times, also with an arrival by a random encounter. | You arrive each time and see the place, yourself and Virgil. No spell effect of the old place hangs in the air. | open |
| 2 | Let Virgil heal you just before you go through a door to another map, and back. | The other map opens; Virgil is with you and can cast again. | open |

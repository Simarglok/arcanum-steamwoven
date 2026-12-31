## ARC-AI-6491 — lockpicks, a pocket and an item through a wall (2026-12-31)

The hero picked a lock, stole from a pocket and used an item on a target through a wall when he stood right beside it. He now walks round to it,
or stops beside the wall when there is no way.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | In a town stand outside a house, close to the wall, with a chest just behind it and the door open. Take lockpicks and use them on the chest. | The hero walks round into the house and tries the lock there. | open |
| 2 | The same with a locked house. | Nothing happens to the chest and the hero stays outside. | open |
| 3 | From outside use the lockpicks on the locked door itself. | He tries the lock from where he stands in front of it. | open |
| 4 | Stand outside beside a wall with a person just behind it and steal from them, or use a healing kit on a companion who stands there. | The hero walks round first. | open |
| 5 | The same as step 1 in a turn-based fight. | The walk round takes its action points; the gamepad tells them before the order. | open |

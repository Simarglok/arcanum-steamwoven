## ARC-COMBAT-6835 — a click on a wall in combat mode (2026-12-31)

A click never lands on a wall any more, as in the original: it goes to the ground or the thing on the tile under the pointer. The attack on a wall with Alt is gone in both rule modes; it could never hurt the wall.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | In combat mode hold Alt and click the picture of a wall with nothing behind the pointer. | The hero does not swing at the wall. He walks to the tile under the pointer, or stays when no way leads there. | open |
| 2 | In combat mode hold Alt and click a door, a chest or a barrel. | The hero attacks it, as before. | open |
| 3 | In combat mode take lockpicks and click a door on a part of its tile that the picture of a wall covers. | The hero picks the lock of the door; the wall is not in the way. | open |
| 4 | Shoot at an enemy who steps behind a corner. | A shot can still hit a wall on its way. | open |

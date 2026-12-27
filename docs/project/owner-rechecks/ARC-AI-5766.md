## ARC-AI-5766 — a follower attacks a door, a chest or a thing on the ground when told to (2026-12-27)

The attack order (F2 with the pointer over the target, or "Attack" in the follower's portrait menu and then a click on the target) did nothing on anything but a creature.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | With Virgil at the Crash Site point at a piece of wreckage and press F2. | He walks up and strikes it until it breaks, then follows you again. | open |
| 2 | The same on an item lying on the ground. | He strikes it; it breaks, and he comes back. | open |
| 3 | In a town order a follower with a good weapon to attack a locked door with no guard near. | The door is destroyed and he comes back. With guards near they turn against him, as they do for your own blow. | open |
| 4 | Order Virgil without a weapon to attack a wooden chest (Steamwoven rules). | He strikes ten times without damage, gives up and follows you. With the Original rules he goes on until you call him back. | open |
| 5 | Order a follower to attack a trapped chest with a melee weapon. | When the chest breaks, the trap strikes the follower, not you. | open |
| 6 | While he strikes a door, tell him to back off. | He stops at once. | open |

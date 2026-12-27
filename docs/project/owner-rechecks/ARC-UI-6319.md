## ARC-UI-6319 — a maintained spell's slot: whose turn it is, and the attack order (2026-12-27)

The pointer on a slot of the top strip that holds a maintained spell shows the spell's text and marks its object. In turn-based combat it now does so only on your own turn, and a follower's attack order (F2) takes the marked object as its target.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Hold a spell on an enemy, start turn-based combat and end your turn; while an enemy acts, move the pointer onto the spell's slot. | No text and no rings appear. | open |
| 2 | On your own turn move the pointer off the slot and onto it again. | The spell's text and the rings on the enemy appear. | open |
| 3 | With a follower near, keep the pointer on that slot and press F2. | The follower attacks the marked enemy. | open |

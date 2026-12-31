## ARC-UI-6910 — a right click closes the cursor of lockpicks, spells and items (2026-12-31)

The same in both rule settings.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | In combat mode use lockpicks from the inventory, then right-click on the ground. | The cursor goes away, no lock is picked, the hero stays in combat mode. A second right click leaves combat mode as usual. | open |
| 2 | Use lockpicks, press J or another key that opens nothing, then left-click on a locked door. | The key leaves the cursor open; the hero picks the lock. | open |
| 3 | Use lockpicks, then press R. | Combat mode switches and the cursor stays. | open |
| 4 | Choose a spell with a target, hold the right button down over the ground, then let it go. | The cursor closes when the button is let go, not before. | open |
| 5 | Turn-based fight: choose a spell with a target, end the turn and right-click on the ground on an enemy's turn. Right-click again on your own turn. | On the enemy's turn the cursor stays; on your own turn it closes. | open |
| 6 | Use lockpicks, then press the number key of a slot with a potion. | The potion is drunk and the lockpicks' cursor is gone. | open |

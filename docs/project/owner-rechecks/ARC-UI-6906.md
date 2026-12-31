## ARC-UI-6906 — a right click closes the target cursor of an order (2026-12-31)

After Walk or Attack on a follower's portrait menu a right click calls the choice off. The same in both rule settings.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Outside a fight choose Walk on a companion's portrait menu, then right-click on the ground. Then left-click on the ground. | The right click ends the choice and the companion says nothing. The left click walks the hero. | open |
| 2 | In combat mode choose Attack on the portrait menu, then right-click on the ground. | The choice ends; the hero stays in combat mode. A second right click leaves combat mode as usual. | open |
| 3 | Choose Walk, then press J or another key that opens nothing, then left-click on the ground. | The key does not end the choice; the companion gets the order. | open |
| 4 | Turn-based fight: choose Walk on an enemy's turn and right-click on the ground. Right-click again on your own turn. | On the enemy's turn nothing happens; on your own turn the choice ends. | open |
| 5 | Choose the skill Pick Pocket, then right-click on the ground. | The skill's cursor goes away; nobody is robbed. | open |

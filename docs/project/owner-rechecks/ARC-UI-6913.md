## ARC-UI-6913 — a right click on the bar closes a target cursor (2026-12-31)

The same in both rule settings.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | In combat mode choose a spell with a target, then right-click on the bottom bar (a button, the message window, an empty hotkey slot). | The cursor goes away and nothing else happens: no window opens, the hero stays in combat mode. | open |
| 2 | Use lockpicks, then right-click on the top bar. | The cursor goes away. | open |
| 3 | Choose a spell with a target, then drag a spell or a skill from one hotkey slot to another with the right button. | The slot's entry moves and the cursor stays. | open |
| 4 | Turn-based fight: choose a spell with a target, end the turn and right-click on the bar on an enemy's turn, then again on your own. | On the enemy's turn the cursor stays; on your own turn it closes. | open |
| 5 | Press F10 to hide the bars, choose a spell with a target and right-click on an empty slot of the small hotkey window. | The cursor goes away. | open |

## ARC-UI-6917 — a right click on the bar leaves combat mode (2027-01-01)

A right click on the game bar now does what one over the world does, only the hero does not turn. The same in both rule settings.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | With no enemy near, press R for combat mode, let the hero stand and right-click on the bottom bar (a button, the message window, an empty hotkey slot), then the same on the top bar. | Combat mode ends. No window opens and the hero does not turn. | open |
| 2 | Out of combat send the hero on a long walk and right-click on the bar. | The hero stops. | open |
| 3 | Hide with Prowling, stand still and right-click on the bar. | The hero and the followers are seen again. | open |
| 4 | In combat mode open the logbook (L), then right-click on the bar. | The logbook closes and combat mode ends with the same click. | open |
| 5 | Turn-based fight: right-click on the bar on an enemy's turn, then on your own with an enemy still fighting you. | On the enemy's turn nothing happens. On your own the message window says that you cannot leave combat mode when under attack. | open |
| 6 | In combat mode, with no enemy near, right-click on a follower's portrait. | The menu opens and combat mode ends. | open |
| 7 | In combat mode drag a spell or a skill from one hotkey slot to another with the right button. | The slot's entry moves and combat mode stays. | open |
| 8 | Press F10 to hide the bars, press R and right-click on an empty slot of the small hotkey window. | Combat mode ends. | open |
| 9 | In combat mode, with no enemy near, drag an item from a hotkey slot with the right button and let it go on the bar beside the slots. | The item is back on its slot and combat mode ends. | open |
| 10 | On a Mac: in combat mode Ctrl+click on the bar and on a follower's portrait. | Combat mode stays on. | open |

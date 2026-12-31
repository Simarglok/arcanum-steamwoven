## ARC-UI-6892 — orders from a follower's portrait on another's turn (2026-12-31)

In a turn-based fight the menu on a follower's portrait gives its orders also while an enemy or a companion has the turn. The same in both rule settings. Fast turn-based off makes the enemy's turn long enough to try it.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Turn-based fight with a companion. On an enemy's turn open the menu on the companion's portrait with the right button and choose Back Off. | He answers at once and leaves the fight. | open |
| 2 | On an enemy's turn choose Spread Out, then Stay Close, then Character Sheet. | He answers both orders; the sheet opens. | open |
| 3 | On an enemy's turn choose Walk and click on the ground. | The click does nothing yet. | open |
| 4 | Wait for your own turn and click on the ground again. | The companion answers the walk order. As in the original he does not go: he has no turn then. | open |
| 5 | On an enemy's turn press F4 and F5. | Nothing happens. | open |
| 6 | With the gamepad, on an enemy's turn: LT, D-pad down, choose the companion, then "Everyone". | The companion's orders can be given; those of "Everyone" are grey with "not your turn". | open |

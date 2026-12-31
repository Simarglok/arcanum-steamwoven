## ARC-COMBAT-6302 — an item used with Shift from too far away (2026-12-31)

With Shift held the hero used an item on a target at any distance. Now he uses it only where he can from his place; otherwise nothing happens and the status line says that the target is not in reach.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Mouse. Choose a potion that asks for a target (not a healing kit), hold Shift and click a companion five or more tiles away. | The hero stays where he is and the potion stays in the bag. | open |
| 2 | The same without Shift. | He walks up and gives the potion. | open |
| 3 | The same with Shift, the companion one or two tiles away. | The potion is used at once. | open |
| 4 | Shift with a scroll of a spell at a target the hero sees. | The spell is cast at once from where he stands. | open |
| 5 | Step 1 in the hero's turn of a turn-based fight. | Steamwoven rules: he keeps the turn and its points. Original rules: his turn ends, as in the original. | open |
| 6 | Gamepad: the same potion on the same companion. | He walks up and gives it; there is no order to stay. | open |

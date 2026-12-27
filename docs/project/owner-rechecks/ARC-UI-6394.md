## ARC-UI-6394 — asking how many of a stack in the first shop and with the bars hidden (2026-12-28)

In a new character's first shop the question about a stack was asked by plain test buttons that pushed the shop window down. Now the original's count panel asks it at the bottom, and the window stands still.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | New game, make a character, go on to the first shop. Right click the bullets or the arrows. | The count panel appears at the bottom between the red and the green arrow buttons; the shop window does not move. | open |
| 2 | Hold the plus, then press the green button of the panel. | That many units are bought; the panel goes and the description window is back. | open |
| 3 | Right click the stack again and cancel in the panel. | Nothing is bought, nothing moved on the screen. | open |
| 4 | In the game open the inventory, press F10 (the bars go), then drag a stack of bullets onto the drop picture. | Steamwoven rules: the bars come back with the count panel, the window stands still. Original rules: as in the original nothing shows the question; the keypad digits and Enter answer it, then the bars are back. | open |

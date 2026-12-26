## ARC-UI-5676 — the red and green component boxes of the schematic window (2026-12-26)

With HD on, the two component boxes of the schematic window show red (the component is missing) or green (it is in the pack) paper with the original picture's own specks, drawn crisp (issue #5676). The pictures are ready; the game draws them, as said above, only after the wiring issue #5950.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Open the schematics on a page whose components the hero lacks. | Both boxes are filled with red paper up to the thin double line, no pale gap and no bar; the item's picture lies on it. | open |
| 2 | Put one of the components into the pack and open the page again. | Its box is green paper with the same spots; the other one stays red. | open |
| 3 | Open a page whose component is beyond the hero's expertise. | No red and no green: the plain sheet and the shaded picture of the item. | open |

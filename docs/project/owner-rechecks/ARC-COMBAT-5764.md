## ARC-COMBAT-5764 — what reading, repairing and assembling cost in a turn-based round (2026-12-27)

The Read button of the inventory's diagnostic view now costs 4 action points in a round, as reading does in the original look. Repairing and assembling stay free, as in the original.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Debug mode on, a hero with a note or a book, a turn-based round, the hero's turn. Open the inventory (I), switch it to the diagnostic view and press "Read". | The text opens; after closing it 4 lamps fewer are lit. | open |
| 2 | The same round, the original look: right-click the note. | The text opens; again 4 points fewer. | open |
| 3 | On the hero's turn, repair a damaged item with the Repair button of the diagnostic view, or assemble a schematic (T). | It works, and the number of lit lamps stays the same. | open |
| 4 | The same as step 1 outside a round. | The text opens; nothing is charged. | open |

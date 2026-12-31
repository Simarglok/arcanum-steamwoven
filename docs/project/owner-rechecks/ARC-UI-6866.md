## ARC-UI-6866 — the age on the character sheet counts the race (2026-12-31)

Every hero showed the age 20. The sheet now adds the years of the race, as the original does. Both rule modes.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | New game, new character, race elf, Accept: look at the age in the character editor. | Age 200. | open |
| 2 | Go back, choose dwarf, half-elf, gnome and halfling in turn and open the editor for each. | 100, 35, 90 and 50. | open |
| 3 | The same with a human, a half-ogre and a half-orc. | 20 for each. | open |
| 4 | Start the game with the elf and open the sheet (C). | Age 200, as in the editor. | open |
| 5 | Save, load the save and open the sheet again. | Age 200. | open |
| 6 | Start a pre-made game with a dwarf and open the sheet. | Age 100. | open |
| 7 | Open the sheet of a companion. | Race and gender, no age. | open |

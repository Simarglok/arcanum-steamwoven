## ARC-UI-6444 — the bar's keys wait for your turn (2026-12-28)

In a turn-based fight the keys of the interface bars do nothing while another combatant acts, as in the original. Both rule modes do the same. Have a fight in turn-based mode (Space) with several enemies, so their turns last.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | During an enemy's turn press C, I, L, F, S, R, T, W, M, K and Enter. | Nothing opens or changes, no sound. On your own turn C, I, L, F, T, M and K open their windows and panes again. | open |
| 2 | Open the character sheet on your turn, end the turn with E, and press C or I during an enemy's turn. | The sheet stays open. On your next turn C closes it. | open |
| 3 | During an enemy's turn press Escape, and after closing the menu O. | The short menu opens; then the options. | open |
| 4 | During an enemy's turn press Space. | The turn-based fight goes over to real time. | open |

## ARC-UI-6368 — the bar's buttons wait for your turn (2026-12-28)

In a turn-based fight the buttons of the interface bars only sound while another combatant acts, as in the original. Both rule modes do the same. Have a fight in turn-based mode (Space) with several enemies, so their turns last.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Hold a maintained spell and click its slot on the top bar during an enemy's turn. | A click sound; the spell goes on. On your own turn the same click ends it. | open |
| 2 | During an enemy's turn click Inventory, Character, Logbook, Map, Fate Points, Sleep, Combat, Skills and Spells. | Only the sound; no window or pane opens, the combat mode stays. | open |
| 3 | During an enemy's turn move the pointer over these buttons. | No name appears in the message window. | open |
| 4 | During an enemy's turn right-click a follower's portrait. | The order menu still opens. | open |

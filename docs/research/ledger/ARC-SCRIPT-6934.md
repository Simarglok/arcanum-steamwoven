# Virgil raised in the party: his thanks and his later self (ARC-SCRIPT-6934)

Source: the installed scripts and dialogs, read as data; nothing new was read in the executable. The float of a missing line is FL4, the change script action NS4 (0x447220 case 99), both in [scripts](scripts.md); the scenes are those of
[ARC-SCRIPT-6925](ARC-SCRIPT-6925.md). Flags: 2444 the embittered Virgil, 2449 the one who came back from Caladon. Ids only.

| ID | Subject | Finding | Verdict |
| --- | --- | --- | --- |
| R6934-1 | dialog script 1849, the talk after a raise | With Virgil in the party it floats line 30 and gives him dialog 1324. Dialog 1849 has no line 30; its last line, 34, is reached by nothing and is a thanks. The twins 1847 and 1841 float their lines of thanks, 34 and 35. The reply after he takes the offer to return goes to script line 9, the same float (the twins go to line 10 and say nothing). | slip in the installed data |
| R6934-2 | his dying script 1801 | In the party it gives him 1841 with flag 2444, else 1849; flag 2449 is not asked. No installed script gives 1847, which speaks of a second return to life and gives dialog 1712 back. A second dying script, 2559, asks for flag 2449 but gives 1849 too. It belongs to a second Virgil placed under Caladon ([attachments](../virgil-script-attachments.md)), whose heartbeat 2033 destroys him on its first line; the later self in play is the first Virgil, whom 2023 sends there, with 1801. | the later self's script is unreachable |
| R6934-3 | flags 2444 and 2449 together | 2498 sets the first and 2023 the second, each with its dialog. Scripts that choose by both flags disagree: 2444 wins in 1703, 1801, 1881, 1885, 2559 and lines 0 to 2 of 1651, 2449 wins in lines 6 to 8 of 1651 and in the combat script 1997. | kept in both modes |
| R6934-4 | his script on entering combat, 1997 | It always sets the dialog: 1712 with flag 2449, 1842 with 2444, else 1324. So a fight between the raise and the first talk ends the talk of 1849 or 1841 before it was held: no thanks, and for one who stayed behind no offer. It also puts his later self's dialog right after R6934-1. | in the installed data |

**Original** keeps all four as installed. **Steamwoven** (`RaisedVirgilLosesHisWords` off, [script repairs](../../formats/data-fixes.md#scripts)):

- 1849 says line 34, after the raise and after the reply to his return.
- With flag 2449, and not 2444, the dying script gives 1847, so his later self has its own spirit's line, thanks and offer, and then dialog 1712 again. After its return by the offer it says no thanks: its offer has said them.
- The thanks come after a fight and are not lost: 1997 leaves the dialogs 1841, 1847 and 1849 where they are, because the player has heard nothing yet, and the talk itself gives him the right dialog. So does the offer.
- A scene that calls a fixed line of whatever dialog script he has (line 24, called by 1046; lines 19 and 24, called by 1912) finds no such line in 1841, 1847 and 1849, so his part of it is not heard. As installed that holds until the talk or the next fight,
  here until the talk.
- Saves: the format is the same. One made between the raise and the talk goes on as if there had been none. One made before this change, or under the Original rules, with the later self dead or just raised holds 1849: he says line 34
  of it and gets 1712 by the flag. One who has the wrong dialog 1324 already gets the right one at his next fight, as before.

Tests: `ScrRepairsTests`; opt-in `QuestScenarioCompanionsAfterDeathRealDataTests` (his rows in both modes, and `Virgils_thanks_outlast_a_fight_and_a_save_only_in_Steamwoven`).

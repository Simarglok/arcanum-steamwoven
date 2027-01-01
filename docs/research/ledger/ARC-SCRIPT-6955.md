# The words of fifteen spirits (ARC-SCRIPT-6955)

Source: the installed scripts and dialogs, read as data; nothing new was read in the executable. The gate is known: a dead NPC's dialog point runs only when the file of the script has the death speech flag 0x8 (0x4449B0, [TZ72, TZ73](scripts.md)). That the 15 say the general
line for lack of it was run in [ARC-SCRIPT-6926](ARC-SCRIPT-6926.md). Ids only. "Node" is a line of the dialog, "script line" one of the script.

| ID | Subject | Finding | Verdict |
| --- | --- | --- | --- |
| R6955-1 | 13 companions: 1839, 1855, 1858, 1874, 1886, 2265, 2275, 2277, 2835, 2871, 2872, 2887, 3095 | One pattern of 12 lines: script line 0 asks "is dead" and goes to line 7, which floats node 16 over him and skips the default. The way of the dead sets no flag, opens no window and leaves the script in its slot, so the raise that follows finds what it found before. | in the data, never heard |
| R6955-2 | Dr. Fenwick 1072 | Script line 0 opens node 178 for a dead one. Its replies end the talk or lead to 185, 189 and 192, all words of the dead that end it too; none leads to the living man's nodes. They set flag 1054 and rumors 2102 and 2103, as the living man's do: the hero can still learn from the spirit that the giant is a hoax. | in the data, never heard |
| R6955-3 | Elder Joachim 1863 | Script line 0 goes to 32; for a dead one line 36 opens node 60, whose replies lead to 64 and end the talk with local flag 29. With the flag line 38 floats node 65. That is a reply of the hero's; his own last line is node 69, as in his twin 1912, where the script floats node 59, the same words. | slip in the script |
| R6955-4 | Calls from other scripts | Installed scripts call lines of other people's dialog scripts. On a dead companion the lines 9 and 10 of a script of R6955-1 would say the thanks for a raise and give the living dialog back. The gate for a called script (0x44B170, 0x44B030) refuses it, for want of the same flag. | in the original |

**Original** keeps all as installed. **Steamwoven** (`SpiritWordsUnheard` off, [script repairs](../../formats/data-fixes.md#scripts)), by the owner's rule of 2026-12-30 on ideas of the original that never come to life:

- The 15 scripts count as having the flag in a talk with the spirit (`ScrSpirits`). For a line another script calls they do not count so, because of R6955-4.
- Joachim floats node 69 in script line 38.
- Joachim reproaches the hero whoever killed him. So does his twin 1912, whose file has the flag, in both modes; nothing is changed there.

What stays: the dying script of each of the 13 gives the script of R6955-1 only to one who follows the hero. A companion who dies outside of the party keeps his living script, which has no words for the dead, and his spirit says the general line in both modes. The spirits that spoke before, and the seance, are
untouched: the flag of a file counts as ever.

Tests: `ScrSpiritsTests`; opt-in `QuestScenarioNeverHeardRealDataTests` (the 15 in both modes) and `QuestScenarioCompanionsAfterDeathRealDataTests` (the 13: spirit, raise, thanks, offer).

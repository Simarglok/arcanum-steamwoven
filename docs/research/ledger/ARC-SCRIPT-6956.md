# Four raises that do not work: Vollinger, Jyheirad, Sogg, Bates (ARC-SCRIPT-6956)

Source: the installed scripts, dialogs and attachments, read as data; nothing new was read in the executable. What the original does with them was run in [ARC-SCRIPT-6926](ARC-SCRIPT-6926.md), with the addresses. Ids only.

| ID | Subject | Finding | Verdict |
| --- | --- | --- | --- |
| R6956-1 | Vollinger 1650 | His dying script 2274 gives one who follows the dialog script 2273, as those of the other companions do. 2273 stands at his raise point as well, and only that one refuses the raise. His script at the start of a fight, 2007, always sets dialog 1650, so a fight before the first talk takes the thanks and the offer away (the same as [R6934-4](ARC-SCRIPT-6934.md)). | slip in the attachments |
| R6956-2 | Sogg Mead Mug 1644 | No dying script. 2272, written for it, gives 2271. That script has 11 lines where the twins have 12: it lacks the question whether he follows, so one back in the party would be asked to join, its thanks (lines 8 and 9) are reached by nothing, and the reply after the join, which leads to line 10, gives no dialog back. Line 9 names 1646, the dialog of Perriman Smythe. | unfinished in the data |
| R6956-3 | Jyheirad 2715, 2717 | 2717 calls 2715 line 9 (node 230) in the raise itself, when he is still dead. The reply to the thanks sets local flag 5, and line 0 of 2715 opens the thanks at every talk while that flag is set. A second Jyheirad stands on the main map without 2717. | slip in the data |
| R6956-4 | Gilbert Bates 1051 | At a raise he says node 1 to a hero he thinks little of (reaction 49 or less), else node 2, and sets the global variable 1009 to 0. That variable counts the fights won in the Pit of the Isle of Despair: 1244, 1250, 1257 and 2532 add to it, 1243 (the pit master), 1245 and 1254 read it. The global **flag** 1009 is the mark of Bates's death: his dying script 1037 sets it, and 12 scripts and dialogs ask for it, one in a reply that says he is dead. So 1051 means the flag. As written it would undo the hero's fights in the Pit. | slip in the data, and the script stands nowhere |

**Original** keeps all as installed. **Steamwoven** (`RaiseScriptsMisplaced` off, [script repairs](../../formats/data-fixes.md#scripts)), by the owner's rule of 2026-12-30 on ideas of the original that never come to life:

- Vollinger's raise point runs nothing. The rest is the way of the other companions: words for his spirit, thanks, the offer when he stayed behind. 2007 leaves 2273 in place, so the talk outlasts a fight.
- Sogg's dying point runs 2272. 2271 goes as its twins: it asks whether he follows, says the thanks and gives 1644 back, after the join too. His spirit has its line.
- Jyheirad's raise calls for the thanks one second later, the way 2715 itself calls its own line 7. Local flag 6 marks them as due until the reply, so a talk that is cut off does not lose them; after the reply he talks as before. 2717 still runs at the first raise only.
- Bates's raise point runs 1051, at every raise, and it sets flag 1009 to 0, as the raise scripts of Magnus and others take the mark of a death off ([R6933](ARC-SCRIPT-6933.md)). People then speak of him as living, and the ending counts him so.

What stays: one who did not follow the hero keeps his living dialog and says the general line as a spirit. The quests that Bates's death changes stay changed, also those 1037 changes six hours later. The Jyheirad of the main map and the Vollinger of the map "vollingers basement" have no scripts for a raise and give no thanks.

A game may go on under the other rules. So the corrected lines of 2271 and 2715 hold in both modes: as installed 2271 would never give Sogg his dialog back, and flag 5 would open Jyheirad's thanks at every talk. In a game under the Original rules
from its start nothing gives 2271 and nothing sets the flags 5 and 6 of 2715, so there the two go as installed.

The save format is the same. In a save from before, Vollinger can be raised and then thanks; a Sogg who is dead already has no thanks at that raise; a Jyheirad or Bates who is raised already says nothing more.

Tests: `ScrPlacementsTests`, `ScrSpiritsTests`, `ScrRepairsTests`; opt-in `QuestScenarioNeverHeardRealDataTests` (the four in both modes) and `QuestScenarioCompanionsAfterDeathRealDataTests` (Vollinger and Sogg: spirit, raise, thanks, full party, offer; Vollinger's fight and save).

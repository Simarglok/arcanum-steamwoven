# The mark of Loghaire's death after his raise (ARC-SCRIPT-6933)

Source: every installed script and dialog file (the five archives, the module's patch and the loose files), read as data; nothing new was read in the executable. The scene is that of [ARC-SCRIPT-6925](ARC-SCRIPT-6925.md). Ids only.

| ID | Subject | Finding | Verdict |
| --- | --- | --- | --- |
| R6933-1 | Raise script 3054 | Its one action sets global flag 2690 to 1, as his dying script 2263 does. Its file name says it resets the flag, and the raise scripts of Magnus (3000), Arronax (3075) and The Bane of Kree (3078) set theirs to 0. | slip in the script |
| R6933-2 | Who asks the flag | Only script 2922, the ending slides of the dwarves: with flag 1050 set it queues slide 31 for 0 and slide 32 for 1. Scripts 2263, 3054 and 2922 are all that name the flag, and no dialog does, so no talk of the Wheel Clan changes with it. | - |

**Original** keeps the script as installed: flag 1 and slide 32 after a raise. **Steamwoven** (`RaisedLoghaireCountsAsDead` off, [script repairs](../../formats/data-fixes.md#scripts)): the raise sets the flag to 0, and slide 31 is queued; a second death sets it again and a second raise takes it off again.

- Why a switch of its own: `RaisedCompanionOfferSlips` is about what raised companions say; this is an outcome of the story, and one can be judged without the other.
- Saves: the format is the same. A Loghaire raised before this change, or under the Original rules, keeps the flag until he dies and is raised again: the flag alone does not tell that he lives.

Tests: `ScrRepairsTests`; opt-in `QuestScenarioCompanionsAfterDeathRealDataTests` (Loghaire in both modes: alive, after both deaths and both raises, after the offer).

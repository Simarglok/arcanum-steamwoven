# What of the hero's runs a request reads (ARC-COMBAT-6690)

Sources: the decompiled exports of the retail 1.0.7.4 executable, read 2026-12-30; one reader, no oracle (F1). An **overlay** is a run whose
goal has the no-interrupt flag (the eye candies 45 to 48 and others), as in [GT5](../../architecture/goal-table.md).

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6690-1 | the main run 0x423300 and the interrupt 0x424070 (over 0x44E2C0) | The main run is the first run whose **bottom** goal is no overlay. The interrupt walks every run and reads its **current** goal: below level 6 an overlay is left running and the walk goes on, so an effect playing on the hero, priority 5 as it is, neither counts as an action nor refuses. | Original (confirms GT5, GS17) |
| R6690-2 | a press on an object, with or without a held item (0x54ED30) | Asks for the main run. With none the goal starts at once, in a round too. In a round with one only the fidget gives way. | Original (confirms GS27) |
| R6690-3 | the right release (0x54DE50) | The level-3 interrupt meets any run; after it and the idle restart the main run is asked for again: none asks for the turn, a fidget that is the hero's **first** run takes the rotation, any other gets nothing. | Original (confirms ATB35) |
| R6690-4 | the turn (0x433440) | Refused by a main run. | Original (confirms GT100) |
| R6690-5 | the item use on a target (0x435450) and on a tile (0x4355F0), the throw at a tile (0x434F80) | None of the three asks for a main run: the start gate, then the level-3 interrupt (the item uses' own priority is 3), and the goal starts, in a round too. The throw also refuses an equal throw that is queued. | Original; [#6692](https://github.com/Simarglok/arcanum-steamwoven/issues/6692) |
| R6690-6 | what Steamwoven builds | One number, the highest priority of all the hero's runs, stood for both questions and counted overlays: in a round the click, the throw, the item use and the turn were refused while an effect played on the hero, and the right release was refused in and out of a round. Now `HeroFacts.HasMainRun` answers 0x423300 and `HeroFacts.HighestRunPriority` what 0x424070 meets, in both settings. The end of the stick's walk (Steamwoven's own) reads the second. The item uses and the tile throw still take the press's branch (R6690-5): in a round they wait for the hero's own action. | Reconstruction slip, fixed |
| R6690-7 | an overlay before the fidget | The original's fidget tests read the first run only (0x44E830), so an overlay in a lower slot hides a held fidget: in a round the press then adds nothing, out of one the right release neither leaves combat mode nor turns. The press keeps this (`HeroStartContext.FidgetMain`); a round starts by ending the fidget and neither combat mode nor the release starts one in it, so no case of it is known. The release reads the main run instead and works (deliberate). | In the original, not reached in a round |

The NPCs' and followers' readers ask `GoalRunTable.MainRunOf` or leave the eye candies out by name (`AiExecutorRules.IsOverlayRunGoal`), which misses
the other overlays ([#6693](https://github.com/Simarglok/arcanum-steamwoven/issues/6693)); no reader of a highest priority over all runs was found there. Tests: `HeroOverlayRunClickTests`, `HeroRequestsTests`; the mouse's press in the smoke stage `turn-based`.

# An NPC dull by its effects speaks the dull lines (ARC-SCRIPT-6947)

Read on 2027-01-01 from the exports of the retail 1.0.7.4 `Arcanum.exe` in `research-private/` (level F1), beside [RG6](social.md#reputation-greetings-arc-world-058), [GS1 to GS6](scripts.md) and [R6943-1](ARC-SCRIPT-6943.md). Both rule modes, no switch, no save schema change.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6947-1 | class line (0x418480), race line (0x4185F0) | Both ask the dumb test (0x45FC00) for the speaker, never for the listener. A yes takes the dumb file and leaves out the offset (social class; the listener's race). | Original. `AreaGreeting` compared the stored intelligence; fixed |
| R6947-2 | dumb test (0x45FC00), stat getter (0x4B0490) | The value is the getter's for stat 4, below 5. | Original |
| R6947-3 | the getter's order (0x4B0740, 0x4EA690, 0x4B0FC0, 0x4B0FD0) | The base of a stat 0 to 7 is the raw stored element; the effect list's changes are laid over it; only the result is clamped (1 to the race's maximum). | Original. `QueryNpcScriptStat` clamped the stored value first, so a stored 0 with +4 read 5, not 4; fixed for the intelligence |

Installed (`DullNpcCensusRealDataTests`, 3,792 placed NPCs): 55 are stored at 7 or 8 and come out at 2 to 4, 48 half-ogres (prototypes 17252, 17256, 17261, 17262) and 7 ogres (17296, 17305, 17306), 41 of them on the main map. None is stored dull and clever by its effects. The early clamp changed one value of all primary stats of all of them: the intelligence of the dwarf 17116 (stored 0, in the original 4, so dull; 5 with the clamp first). No placed NPC's effects change its gender or race, so those two stay the base stats.

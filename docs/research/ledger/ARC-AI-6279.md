# A hold the session took off (ARC-AI-6279)

2026-12-27: the decompiled exports read by the task itself, the installed data counted by `HoldFlagCensusRealDataTests`; no oracle run. Source: [#6279](https://github.com/Simarglok/arcanum-steamwoven/issues/6279). No bug of the original found, no switch.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6279-1 | can act (0x45D790), damage step (0x4B4390) | Both read the critter's fields through the getter 0x406CA0 at the moment they ask: 0x45D790 the object flags 0x3, dead, unconscious, the critter flags 0x60 and the spell flag 0x10000; 0x4B4390 the spell flag 0x10000, which leaves a blow no damage. So a flag that a spell cleared holds nobody, whatever the map file said. F1. | Steamwoven slip, fixed in both modes: `Active` and the NPC's combat values read the flags of the map data alone |
| R6279-2 | the installed data | Of 497 NPC prototypes and 3792 placed NPCs, 25 are held by their data, all stoned, none paralysed or stunned: the stone guardians of prototype 27355, 13 on the main map in Tulla and 12 in `Tulla interior`. Two scripts can clear a hold. One always does: 2729, the heartbeat of the 13. Once the global flag 2635 is set it casts spell 41 on its own guardian, which clears the stoned flag (DP2), and attacks. The death script 2728 of a citizen of Tulla sets the flag. The other is chance: 28019, the use of an item, casts a spell drawn from 0 to 79 on what the item is used on, and 41 and 42 are among them. The 12 inside have no script of their own; spells 41 and 42 of the player free them. | Reached |

**One answer.** `GameSessionOwner.WithWrittenTraits` lays the flags the session wrote over the traits of the data (stoned, paralysed, undead, invulnerable). The life facts (`WithHoldFlags`) and the combat values (`WithNpcEffects`, so attacks, throws, spell damage and the AI) both ask it, and `AreaAiHost.Active` asks the life. The other direction holds too: an NPC a spell turned to stone or paralysed is so for the fight's rolls (it does not dodge), where only its damage knew it before.

Before the change a freed guardian stood still and took no damage from a blow. `QuestScenarioStoneGuardianRealDataTests` (opt-in `DAT_ROOT`) plays the scene in Tulla.

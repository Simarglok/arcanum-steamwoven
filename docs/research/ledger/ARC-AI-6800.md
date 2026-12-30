# The decoy as the AI sees it (ARC-AI-6800)

2026-12-31, read in the exports of the retail 1.0.7.4 executable, F1, no oracle run. Source: [#6800](https://github.com/Simarglok/arcanum-steamwoven/issues/6800). Goes on from [CL10, HS2, HS3, HS6, HS10, HS13](npc-ai.md).

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6800-1 | what makes a critter the decoy (0x4AF800, 0x4AB990, 0x4AB460, 0x4AABE0, 0x4A9650) | One test at all five places, the only ones in the executable: the critter's field 22, its name number (the internal name, not the shown description), is 6719. Neither the prototype nor a flag is read. | Original, in both modes |
| R6800-2 | what each does with it | "Decoy for" 0x4AF800 (the scan's order, kill on sight, choose target): alive and the asking NPC's intelligence below 5. Validity 0x4AB990: no target for intelligence 5 or more. The scan 0x4AB460: the decoy itself looks for nobody. The setter 0x4AABE0: whatever state is asked for the decoy becomes NONE. The attack event 0x4A9650 stops at a decoy victim: nobody answers for it. The random pick from the enemy list 0x4AFA90 has no test of its own; it asks validity. | Original, in both modes |
| R6800-3 | a foe that already fights | Its focus stands while it is valid (S11), so a decoy that merely stands there does not take a dull foe off the hero. The attack of script 29017 does: choose target 0x4AB0B0 takes the decoy without a roll. A clever foe may take it there by the score, and lets go of it at its next pass, when validity refuses it. | Original, in both modes |
| R6800-4 | a follower of the player | Kill on sight skips the decoy reason for an NPC with a PC leader; the choice between two targets does not. A dull follower therefore goes for a decoy only when one attacks it, or when an ally it protects already fights one (the ally help of the scan 0x4AB460). | Original, in both modes |
| R6800-5 | installed data (opt-in check `DecoyNameCensusRealDataTests`) | The one reachable rename (action 92, script 1573) gives a garment the name 2805. No script makes or unmakes a decoy. | data |

Steamwoven: `AreaAiHost.CritterFound` sets `HostilityCritter.Decoy` from the name number held with the critter's record, and the setter's facts count it as invulnerable. Before this no critter of the game was a decoy.

Limits: a script's rename (`SessionNpcName`) is not asked, because no installed one touches the decoy (R6800-5).

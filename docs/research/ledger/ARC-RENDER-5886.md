# What a follower does at its barks, its polymorphed body and its read facing (ARC-RENDER-5886)

Read on 2026-12-27 by one Opus reader (F1) in the decompiled C of the retail 1.0.7.4 executable, over SN24, SN26, TR4, TR6, TI5 and TI5d. No function of the three has a home-map test.

| ID | Function | What it does for a follower | Verdict |
| --- | --- | --- | --- |
| R5886-1 | critter sound id 0x4F0ED0, position 0x41B930 | The id is the critter's own sound field plus the kind (3 fidget, 4 attacking, 5 alerted) for any PC or NPC, silent only without a local PC that is on; the sound plays at the critter's own tile. | in the original |
| R5886-2 | attack begin 0x432700, fidget step 0x42CF40, fidget event 0x4300D0, 0x4302D0, 0x4303D0 | The roll of 1 in 4 and the step at frame 1 have no follower test. A follower that stands near its leader holds no follow run (0x4346A0), so the timed event may pick it. | in the original |
| R5886-3 | danger setter 0x4AABE0, danger update 0x4A92D0 | The alerted sound is stored only when the NPC's own danger update turned it to FIGHT; one drawn in by its leader's fight (0x4A9C00, 0x4AA620) is silent, as any NPC that answers a hit is. | in the original |
| R5886-4 | Trait apply 0x452B00 with 0x503CD0, restore 0x452CD0 | The one gate is PC or NPC. The current art is written, the stored art stays. | in the original |
| R5886-5 | map change 0x4D3460, 0x4D3760, 0x4D39A0, 0x4D3E20 | A follower's flags, place and pixel offset are written, never its art, so the monster body and the facing travel with it. A run that is not carried ends before the objects are written, and its restore gives the own body back. | in the original |
| R5886-6 | script action 40 (0x447E89), 0x502880 | The rotation is taken from the art shown now, whoever the NPC is; a monster art holds it at the bits 11 to 13, where the builder put it. | in the original |

Open: whether an item change during a polymorph can write a human armour art over the monster body (0x4654F0, 0x465170 in the AI pass 0x4A8570) was not read.

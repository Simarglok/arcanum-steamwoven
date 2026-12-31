# The crouch of a concealed critter (ARC-RENDER-6478)

2026-12-28: read from the exports of the retail 1.0.7.4 executable for
[#6478](https://github.com/Simarglok/arcanum-steamwoven/issues/6478) by one reader; F1, nothing run. File names and frame counts were read from the installed archives. It continues
[ST1](skills.md), [R6340-1..4](ARC-RENDER-6340.md) and [MA2](data.md).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6478-1 | concealment 0x45EE90, 0x45EFA0; end nodes 0x42B090, 0x42B250, 0x42B440 | Concealing writes animation 5 at its **last** frame, the end node of a run at frame **0** while the flag is set, the player's critter (after each walk too) and an NPC alike; no transition is played into it. A turn in place (goal 53: 0x42C440, 0x42C650) and a change of weapon or armour keep it; a step of the local player's critter goes straight to the walk (0x42E9B0). | Original |
| R6478-2 | shown weapon 0x465020, setters 0x503E50, 0x504100, 0x504180, name 0x41D510 | The crouch keeps the weapon part and the shield: none out of combat mode, the wielded ones in it. Only the file name turns weapon 1 into 0. The local player's critter goes in and out of combat mode crouched; another living critter is refused (0x4B3F80, R6340-3). | Original |
| R6478-3 | missing art 0x45EFA0, 0x41CE60, 0x41DA40, 0x51AA90 | The repair table has no row for animation 5. Concealing a critter whose file is missing does nothing, flags included; an end node or a weapon change that asks for a missing file gets `art\badart.art`. | Original |
| R6478-4 | shadow builder 0x4D9B20 | A concealed critter casts no shadow (ST6, there inferred); one that was drawn before keeps its old one ([R6237-6](ARC-RENDER-6237.md)). | Original switch `ConcealedCritterKeepsShadow` |

Installed files: the bodies of the races have a crouch of one frame for each weapon and shield they have a stand for. Of the monsters `air`, `ert`, `fir`, `lm1`, `ls1`, `lz1`, `msp` and `wat` have the bare one (5 to 16 frames) and `ocm`
the whole set; 23 have none (animals, automata). 15 unique NPCs have some, 25 none.

What Steamwoven draws, in both rule modes: `ViewerBodies.CrouchArt` for a companion or an NPC (`AreaAiHost.ShownAnimation`, `ShownFrame`), `AreaHeroCrouch` and the hero body's `Crouch` ART for the hero. `badart` is not drawn: a companion or an NPC without the file of its
weapon shows its bare crouch, one without any stands, and so does a hero without the file of its own weapon. In play only a body the original does not conceal can lack every file; it is concealed under Steamwoven alone (`MissingCrouchArtPreventsConcealment`, [rule modes](../../world/rule-modes.md)). The file is asked before 0x45D790, so a critter that cannot act and has none gets no flags either (read again for [#6484](https://github.com/Simarglok/arcanum-steamwoven/issues/6484)). No installed race body needs either.

Not followed: the order of the attack event, which ends the concealment, and the hit reaction; the shadow is in [ARC-RENDER-6237](ARC-RENDER-6237.md).

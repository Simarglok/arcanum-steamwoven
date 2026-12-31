# The objects of the pointer's tile (ARC-INPUT-6271)

Source: [#6271](https://github.com/Simarglok/arcanum-steamwoven/issues/6271). It continues [R5830-1–R5830-5](ARC-INPUT-5830.md), [SU15–SU19](spell-runs.md#target-picker-arc-magic-021) and [SO2](world.md#same-tile-draw-order-arc-dev-173). Prose and addresses only. Read on 2026-12-31 in the decompiled exports of the 1.0.7.4 executable by the session that built it (F1), beside the earlier readings named in the rows.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6271-1 | pick 0x4F28A0, screen pick 0x43D9F0, roof hit 0x439890 | The screen pick answers nothing over bare ground and, before it looks at any object, over an opaque pixel of a roof (RF10). In each case, and behind a refused object, the pick goes on to the objects of the tile under the pointer. So a thing under a roof is named and pressed from the roof's pixels that lie over its tile, without its own picture being asked. | Original (built) |
| R6271-2 | tile list 0x4407C0, insert 0x4F20A0, ranks 0x4F2230 and 0x4B93F0 | The list is given as the insert made it (SO2); the pick walks it from the start. The insert, rule by rule: a flat object goes behind the flat ones and before the first upright one, a flat scenery with scenery flag 0x200 before all; an upright wall goes before the first portal it meets, a portal right behind the first wall it meets; else before the first upright object with a greater pair (second rank, first rank). The dead are taken out and put in anew when they lie down ([R6355-7](ARC-RENDER-6355.md)), so a corpse is the last flat one. | Original (built, `AreaTileList`) |
| R6271-3 | masks 0x551F80, press 0x54ED30 | Out of combat mode the mask does not exclude the hero, who is then an object of his tile like any other: what the list holds behind him is not reached, and a press on him ends at once. In combat mode, with or without Alt, he is passed over (the no-self bit). Followers and the dead are passed over in combat mode without Alt only. | Original (built; our pick names the hero nowhere, so it answers nothing there, and the press is one on the ground of his own tile) |
| R6271-4 | screen pick 0x43D9F0, target test 0x4F2D20 | A trap nobody spotted is stored don't-draw: its pixels are found and refused. The thing drawn behind them is not taken; the pointer's tile answers. The same for a summoned creature until its effect shows it. | Original (built) |
| R6271-5 | masks 0x551F80, target test 0x4F2D20, press 0x54ED30 | Every press and the hover in combat mode refuse a wall found by its picture (the not-a-wall bit, with or without Alt; [R6465-1](ARC-COMBAT-6465.md)), and the pointer's tile answers: a thing whose tile lies behind the wall is used through its picture. So the table of 0x54ED30 for a wall ([OD14](combat.md)) is not reached by the mouse. | Original (built; in combat mode with Alt held or a cursor armed since ARC-COMBAT-6835, [#6835](https://github.com/Simarglok/arcanum-steamwoven/issues/6835), which took our Alt attack on a wall away in both rule modes: a wall takes no damage ([OD1](combat.md)) and no installed wall has a script ([RH5](combat.md)), so it gave the player nothing) |

**Installed data** (`AreaUndrawnRowsCensusRealDataTests`, all maps): the only placed objects stored don't-draw that the screen pick reaches are the 2063 trap objects, on 18 maps. No critter, item, container, door or scenery is.

**What a plain press beside the picture does**, on the tile of a thing with nothing drawn under the pointer. Before, each of them was a press on the ground.

| On the tile | Out of combat mode | In combat mode |
| --- | --- | --- |
| A living creature | talk; one that attacks the hero takes him into combat mode | attack; a companion is passed over (left Alt: attack) |
| A corpse | search | passed over (Alt: search) |
| An item | pick up | pick up |
| A chest, a junk pile | open | open (Alt: attack) |
| A door, a window | use | use (Alt: attack) |
| A tree, a bush | click-through scenery (419 of the 426 on the Crash Site): the ground | the same |
| Other scenery | named; the press is what it is on its picture, for one without a use the ground | the same (Alt: attack) |
| A spotted trap | named; the hero walks to its tile | the same |
| A trap nobody spotted | the ground | the ground |
| Several of them | the first of the list that passes: an item before a corpse, both before who stands there | the same |

**Not modelled.** Two upright objects of one rank stand in the order of the map's rows, then who came there; the original has the order of their coming, and after its sector was loaded again the flat ones stand in about the reverse order ([R6244-1](ARC-MAGIC-6244.md)). A created scenery that is no trap marker is in no tile's list; the installed spells make only click-through ones. The occupant that stands for its scenery (0x4F2C60) is the press's own (`IObjectPressPort.Foe`).

**The pointer of the pad.** The pad hides it; its list of what is near ([#6784](https://github.com/Simarglok/arcanum-steamwoven/issues/6784)) looks at the bodies, not at the tile, and is unchanged. A finger takes what the pointer finds, so it finds the tile's object too.

# Order of eye candy parts among the bodies (ARC-RENDER-6433)

Source: [#6433](https://github.com/Simarglok/arcanum-steamwoven/issues/6433). It carries on [R6355-7](ARC-RENDER-6355.md) and [SO1](world.md). Prose and addresses only. Read on 2026-12-28 in the exports of the 1.0.7.4 executable (F1); no oracle run.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6433-1 | object draw 0x43B390, counters; blit queue 0x443440, 0x443560, 0x443600 | Five counters give the sort key: underlays from 0, flat bodies from 200,000,000, shadows from 400,000,000, upright bodies from 600,000,000, foreground parts from 700,000,000. The queue is sorted by the key alone, over all rectangles of the view. So an underlay (field 8) lies under every body and a foreground part (field 6) over every body, whoever its owner is. | Original |
| R6433-2 | the same, background parts (field 7) | They take the next number of the upright counter, before the owner's own body takes one: right under an upright owner, also among bodies of one tile with equal ranks. A flat owner's are over all flat bodies, itself too, and before the upright bodies of its tile, because the tile's list holds the flat ones first. | Original |
| R6433-3 | the same, inside a range | The scan of the view counts, as for the bodies: rows, tiles, the tile's list. | Original |
| R6433-4 | under ring 0x43C5C0 (99,999,999), over ring and highlight 0x43C690 (0x7FFFFFFF) | The under ring lies over the underlays and under every body; the over ring and the highlight lie over the foreground parts. | Original |
| R6433-5 | installed lists | Entries with an underlay, a background, a foreground: spells 21, 167, 341; scripts 29, 16, 46; traps 0, 2, 13; hits (blood) 0, 0, 11; weapons 0, 31, 34 (`SpellEyeCandyRealDataTests`). | Census |
| R6433-6 | the same, several parts of one owner; play 0x4CCF70 | A part takes the first free slot from 0. Underlays are queued from slot 0 to 3, foreground and background parts from slot 6 down to 0, so of two foreground parts the older lies on top. | Original; ours puts the newer on top ([#6439](https://github.com/Simarglok/arcanum-steamwoven/issues/6439)) |

**What the game draws.** `AreaPartOrder` (World) puts the parts into the view's order for the canvas; `ViewerEyeCandy` names each part's place and owner. There is no rule mode: both draw so.

**Where it shows.** The mark of See Contents (spell 6) on a creature that stands before another one lay over that one's legs; the ring of Unlocking Cantrip (spell 1) and the blood of a hit on a creature that stands behind another one were hidden by it. The runes the scripts show on the ground are underlays too.

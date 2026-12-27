# The dark red fills of the inventory window (ARC-UI-6259)

Source: [#6259](https://github.com/Simarglok/arcanum-steamwoven/issues/6259). It continues [R5763-4](ARC-UI-5763.md) and [IW43](ui-audio.md). Read on 2026-12-27 in the exports (a second reading of the fill: decompiled C and the listing; no oracle, F1). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6259-1 | redraw 0x576520, its calls of 0x51E0A0 at 0x577689, 0x577401 and 0x577D71 | There are three fills and all pass the mode 0: the remembered item's cells in the hero's grid (while the hero's doll toggle 0x68150C is clear), the hero's weapon slot (table 0x5CAC58, with the toggle 0x5CACE8) and the other party's weapon slot, the two slots by the minimum strength test 0x465E90. The colour is (64, 0, 0): entry 0x40 of the red channel's table, which 0x524830 and 0x52C070 set up in the order red, green, blue. This settles the channel order that IW43 and IS10 left at F0. | Original; built for all three |
| R6259-2 | 0x523120, mode 0 at 16, 24 and 32 bits | Each channel of the colour is **added** to the pixel's and held at the channel's top. Mode 1 subtracts in the same way. The surface is locked and the processor does the work; no path of the graphics card fills otherwise. | Original; `AreaFillLayer` |
| R6259-3 | the order in 0x576520 | The window's whole art is drawn first (0x5782D0), so the fill lies on the window's picture, and the item's picture is drawn on the fill. A redraw starts from the art again, so nothing adds up. | Original; built. Before, ours covered the picture with an opaque rectangle (a slip of ours in both rule modes) |
| R6259-4 | 0x523120 at 24 bits | The pixel's bytes are read with their sign, so a byte from 0x80 up sets all higher ones. The game asks for 16 bits at its start (0x401000). | Technical bug in the original; not copied |

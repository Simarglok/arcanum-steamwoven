# The lines after a trade in the barter window (ARC-SCRIPT-6258)

Source: [#6258](https://github.com/Simarglok/arcanum-steamwoven/issues/6258). It continues [R5756-1 to R5756-8](ARC-SCRIPT-5756.md) and [IS2, PW1](scripts.md), [ML1, ML2](ui-audio.md). Prose and addresses only. Read on
2026-12-27 in the decompiled exports of the 1.0.7.4 executable by one reader (F1); no oracle run.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6258-1 | print line 0x44B390, 0x460630, 0x550750, 0x552770; barter open 0x5727B0 | A line a script prints during the transfer 0x578EA0 (the insert, remove and wield-off runs of the moved item) takes the way of any script's line: the post callback 0x460630 to the message window 0x550750. Neither tests the interface mode, and the inventory window's own open posts to the same window (0x550750 from 0x5727B0), so the line shows under the barter window, stored or not by its entry type (ML2). Nothing of it reaches the quote's text 0x68241C. | Original; `TerrainViewerApp.PostBarterLines` |
| R6258-2 | transfer 0x578EA0, drops 0x575200 and 0x575360 | Only the branches of a bet (flags 0x8 and 0x10) and the no-money line 0x413910 write 0x68241C; an ordinary move ends without a write or a new quote. Both drops call the quote 0x578330 before their price and money tests when the item is not the last quoted one, so that quote is what a finished trade leaves. | Original; `AreaBarter.DropQuote`, `AreaBarterText` |

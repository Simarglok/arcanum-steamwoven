# What an item's use script prints (ARC-SCRIPT-6691)

Source: [#6691](https://github.com/Simarglok/arcanum-steamwoven/issues/6691). It continues [IS2, PW1 and IU2](scripts.md): no new reading of the executable. Installed data read on 2026-12-30 (`ItemUsePrintCensusRealDataTests`), numbers only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6691-1 | item use 0x462CC0 → script runner 0x441980 → print line 0x44B390 → 0x460630 → 0x550750 | The use runs the script through the common runner (IU2), and a print line posts to the message window at its own line (IS2, PW1), before the run's answer is known. So the line shows whether the script stops the use or lets it go on. | Original; `TerrainViewerApp.ItemUseScript` |
| R6691-2 | installed data | Of the 61 scripts at the use point of installed items, 3 print, all with entry type 6 (drawn, not stored): 1946 (one written item of the main map; the reading goes on), 2978 (three generic items of the main map, used on one container; its printing branches stop the use, the right gear floats a line over the container, prints nothing and lets the use go on) and 3047 (one generic item of the Panarii temple in Caladon; the use goes on). The food script 30282 prints nothing. | Installed data |

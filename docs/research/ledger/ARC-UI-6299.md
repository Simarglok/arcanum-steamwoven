# An item picture whose file is missing (ARC-UI-6299)

Source: [#6299](https://github.com/Simarglok/arcanum-steamwoven/issues/6299). It continues [MA5](data.md) and [HK18](spell-runs.md). Read on 2026-12-27 in the exports (one reader, decompiled C, no oracle: F1). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6299-1 | item art name 0x4EC290, art cache load 0x51AA90 → 0x51B170 (ARC-UI-6299) | The name function takes the file's name from the table of the art's place as it stands and does not ask whether the file exists. When the file does not load, the cache logs the failure and loads `art\badart.art` under the same art id. That file is a picture of 1 x 2 pixels, so the item has a speck in its cell and nothing a player would see; it still takes one cell. Inventory number 4064 (prototype 10131, the Elixir of Hypnotic Suggestion) is such a name: `item_inven.mes` writes `i_elixir_of_hypnotic_suggestion.ART`, the archive holds `i_elixr_of_hypnotic_suggestion.ART` (20 x 32, one cell too). | Technical slip of the game's data, fixed in both rule modes without a switch: when no content source holds the listed name, the real one is read (`AreaObjectArt.CorrectedItemFile`, this one name only). A source that has the listed name wins |

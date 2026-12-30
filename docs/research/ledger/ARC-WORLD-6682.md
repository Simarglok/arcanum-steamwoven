# One name for an item, identified or not (ARC-WORLD-6682)

2026-12-30, F1: the decompiled C read, nothing run. Source: [#6682](https://github.com/Simarglok/arcanum-steamwoven/issues/6682). It continues [R6672-1](ARC-WORLD-6672.md) and NM6 of the [social ledger](social.md).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6682-1 | name 0x441B60, identified test 0x464370 | The function reads the item at every call and keeps nothing: types 5 to 14 (a key apart) give the description (field 0x17) when the identified test passes, else the unknown description (field 0x62). The test passes with a complexity (field 0x60) below 1 or bit 0x1 of the item flags (field 0x57). So an item identified where it lies has its own name at the next call, and there is one name for the pointer, the windows and the lines. | Original (`AreaHoverIndex.Name` with the session's mark, `AreaItemNames` for an item without a row) |
| R6682-2 | name 0x441B60, type 11 | A key is named by its key number (field 0xBA) whether made or placed, never by its description. | Original (`AreaItemNames`) |

Over the installed data 147 of 798 item prototypes change their name once identified, and every one has a name in both states (`AreaItemNamesOriginalTests`).

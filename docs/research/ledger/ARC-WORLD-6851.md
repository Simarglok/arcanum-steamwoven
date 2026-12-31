# The identified mark of a new character's kit (ARC-WORLD-6851)

Source: [#6851](https://github.com/Simarglok/arcanum-steamwoven/issues/6851). It continues [OS3 and OS4](character.md#opening-shop-arc-ui-036). 2026-12-31, F1: the decompiled C of the functions named, read by the implementer; nothing run.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6851-1 | background money and items (0x4C26F0), new-character kit (0x460FF0) | Each created item of the background's list gets bit 1 of its item flags (field 0x57) before it is moved to the PC. The kit's own items (clothes, jacket, lockpicks, bandages) get no such write. | Original, both modes |
| R6851-2 | writes of that bit | Found: 0x4C26F0, the barter window's open (0x4643D0, from 0x572640), the barter transfer of a sold item (0x578EA0, [BT5](items.md)), the identify service on the item (0x467440 with its single player tail 0x4674B8, [IS4](items.md)) and the prototype fill (0x468930); a spell's item flag line sets it too (XR4). The list comes from a text search and is not proved complete. The pre-made hero's Accept (0x545B60) calls none of them for his things, so they are as their prototypes say. | Original, both modes; a pre-made kit is not marked |
| R6851-3 | item worth (0x461F20), identified test (0x464370) | The best-items choice takes the worth through the identified test of the item itself, so a marked item counts its stored worth and not 300. | Original, both modes: the choice reads the session's mark beside the stored flag |

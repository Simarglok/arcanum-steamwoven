# The objects of a tile and of an area (ARC-MAGIC-6244)

2026-12-28, F1: the decompiled C read, the assembly checked for the masks and flag writes, nothing run. Source: [#6244](https://github.com/Simarglok/arcanum-steamwoven/issues/6244). It continues [FC1 and FC2, JP1 to JP9](items.md) and [R5759-2](ARC-RENDER-5759.md).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6244-1 | tile list insert 0x4F1210 → 0x4F2020 → 0x4F20A0 (keys 0x4F2230), queries 0x4407C0 and 0x440B40 | The tile's list is sorted: flat objects (flag 0x4) first, a new one after the flat ones already there (a flat scenery with scenery flag 0x200 before them), then the upright ones by their pixel offset, equal ones in order of arrival. Both queries give the list's order. Every item prototype is flat, so loose items stand before creatures and containers, the oldest first. A drop (0x466E50) that makes no pile and an item a push moved (0x43E770) become the last flat one. A new junk pile (prototype 3043) is upright. After its sector was loaded again the flat ones come in about the reverse order (inferred) | Original; built for loose items and the session's piles |
| R6244-2 | sweep into a pile 0x4617F0 → 0x4417A0 | The item leaves the tile's list and gets the flag 0x1000, which both queries refuse in the sector's search list too. So the things in a pile are in neither query, the pile itself is, as a container | Original |
| R6244-3 | pick 0x4F28A0 | Without an accepted body under the pointer it walks the pointer's tile with the mask 0x3FFEF and takes the first object that passes, else the tile. An item is therefore tried before a creature or pile of the tile | Original |
| R6244-4 | burn 0x42A720 | The tile's objects with the mask 0x1FFE0: items, PCs and NPCs. No container, so no pile and nothing in one | Original |

# Autoscale and tint of an eye candy (ARC-MAGIC-5770)

Read on 2026-12-27 in the exports of the 1.0.7.4 executable, one reader, no oracle run (F1). Source: [#5770](https://github.com/Simarglok/arcanum-steamwoven/issues/5770). It corrects
[EC9](spell-runs.md#spell-eye-candy-arc-magic-017), which names only the body field 0x503EA0.

**Nothing is built:** no installed entry carries either flag. The six eye candy lists (Spell, Script, Anim, Weapon, Trap and Combat) hold neither `can_autoscale`, `tinting` nor
`ArtEffect:`, and no other `.mes` file of both content stacks holds `can_autoscale`, `ArtEffect:` or `overlay_f`. Our reader keeps `AutoScale` and `Tinting`, which nothing consumes.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R5770-1 | the add 0x4CCF70 (0x4CD056 to 0x4CD191) | `can_autoscale` on a PC or NPC takes the scale index from the critter's current art. Critter art: dwarf and halfling bodies (1, 2) index 1 (drawn at 63 %), human and elf (0, 4) index 3 (87 %), half-ogre (3) index 4 (100 %), bodies 5 to 7 index 3 with a log line. Monster art: kinds 0 and 1 index 1, the others 3. Unique NPC art: 4. | Original |
| R5770-2 | the same, 0x504C90 | The index replaces the entry's own `Scale:` on all three parts, for the cast overlay and for a goal run alike. A scale index in the request itself other than 4 would win; no caller found gives one. The light is not scaled. | Original |
| R5770-3 | the same | On an object that is no critter the index is 4, so the entry's own `Scale:` is lost. | Original (latent quirk) |
| R5770-4 | 0x4CD191 | An autoscaled entry on a critter with art of another class ends the process. | Technical bug (latent), not to be copied |
| R5770-5 | 0x4CD940, 0x4CD9C0, 0x4243E0, 0x431A40, 0x431B20 | The removal compares the art number only and the goal ends use slots, so a scaled part is always found. Nothing scales a running effect again when the body changes. | Original |
| R5770-6 | 0x4CCF70 (0x4CD709), 0x43EF10 | There is no tint colour. An entry without art and with `ArtEffect: Tinting` sets the object flag 0x40 (translucent), exactly as `Translucency` does. | Original (the name misleads) |
| R5770-7 | 0x4CCF70 | `tinting` on an entry with art is read by nothing. | Original (no effect) |
| R5770-8 | 0x4CD940, 0x454A10 | Removing such an entry without art only logs, so the object stays translucent until something else clears the flag. | Gameplay bug, latent |

If a module or mod ever uses the flags, the scale index belongs in the art id at the add (`AreaEyeCandyHost.Play` and the cast entry in `ViewerEyeCandy`), and
`AreaOverlayPartRules.PlacePart` then draws it. An entry without art would need the translucent object flag.
